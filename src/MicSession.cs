using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.Media;
using System.Text;

// A capture belongs only to the local recorder. No room message can create one.
internal sealed class MicSession : IDisposable
{
    const int Rate = 48000;
    readonly Process process;
    readonly Task<string> errors;
    readonly Task pump;
    readonly TaskCompletionSource active = new(TaskCreationOptions.RunContinuationsAsynchronously);
    long samples, peakSample = -1;
    volatile int peak;
    volatile bool stopping;
    int trigger;
    public double Peak => peak / 32768d;
    public long PositionUs => Interlocked.Read(ref samples) * 1000000 / Rate;
    public bool Ended => pump.IsCompleted;
    public string Raw { get; }

    public MicSession(string ffmpeg, string device, string path)
    {
        Raw = path;
        var si = new ProcessStartInfo(ffmpeg) { UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardError = true, RedirectStandardOutput = true, RedirectStandardInput = true };
        foreach (var arg in new[] { "-v", "error", "-f", "dshow", "-audio_buffer_size", "40", "-i", "audio=" + device,
            "-t", "615", "-ar", "48000", "-ac", "1", "-f", "s16le", "-flush_packets", "1", "pipe:1" })
            si.ArgumentList.Add(arg);
        process = Process.Start(si);
        errors = process.StandardError.ReadToEndAsync();
        pump = Task.Run(Read);
    }

    async Task Read()
    {
        try
        {
            using var output = new FileStream(Raw, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read);
            output.Position = 44;
            try
            {
                var chunk = new byte[1920];
                int carry = 0;
                for (;;)
                {
                    var n = await process.StandardOutput.BaseStream.ReadAsync(chunk.AsMemory(carry));
                    if (n == 0) break;
                    n += carry;
                    int count = n & ~1;
                    output.Write(chunk, 0, count);
                    int level = 0;
                    for (int i = 0; i < count; i += 2)
                    {
                        int value = Math.Abs((int)BinaryPrimitives.ReadInt16LittleEndian(chunk.AsSpan(i, 2)));
                        level = Math.Max(level, value);
                        if (Volatile.Read(ref trigger) is > 0 and var threshold && value > threshold)
                            Interlocked.CompareExchange(ref peakSample, samples + i / 2, -1);
                    }
                    peak = Math.Max(level, peak * 4 / 5);
                    Interlocked.Add(ref samples, count / 2);
                    if (samples >= Rate / 10) active.TrySetResult();
                    carry = n - count;
                    if (carry != 0) chunk[0] = chunk[count];
                }
            }
            finally
            {
                output.Position = 0;
                Header(output, checked((int)(samples * 2)));
            }
            await process.WaitForExitAsync();
            if (process.ExitCode != 0 || !stopping) throw new IOException("Microphone / FFmpeg • " + await errors);
        }
        catch (Exception ex) { active.TrySetException(ex); throw; }
        finally { active.TrySetCanceled(); }
    }

    public Task Warmup() => active.Task.WaitAsync(TimeSpan.FromSeconds(10));

    public async Task Stop()
    {
        stopping = true;
        try { if (!process.HasExited) await process.StandardInput.WriteLineAsync("q"); }
        catch (IOException) { }
        try { await pump.WaitAsync(TimeSpan.FromSeconds(3)); }
        catch (TimeoutException) { Kill(); await pump; }
    }

    static void Header(Stream stream, int bytes)
    {
        using var w = new BinaryWriter(stream, Encoding.ASCII, true);
        w.Write("RIFF"u8); w.Write(bytes + 36); w.Write("WAVEfmt "u8); w.Write(16);
        w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2);
        w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(bytes);
    }

    // Trim only a new copy. The external raw recording is always retained.
    public static void Trim(string raw, string target, long skipUs, long durationUs)
    {
        using var file = File.OpenRead(raw);
        long first = 44 + 2 * (Math.Max(0, skipUs) * Rate / 1000000);
        long bytes = Math.Min(file.Length - first, 2 * (durationUs * Rate / 1000000));
        if (bytes < 960) throw new InvalidDataException("WAV < 10 ms");
        file.Position = first;
        using var copy = new FileStream(target, FileMode.CreateNew, FileAccess.Write);
        Header(copy, checked((int)bytes));
        var buffer = new byte[65536];
        while (bytes > 0)
        {
            int read = file.Read(buffer, 0, (int)Math.Min(bytes, buffer.Length));
            if (read == 0) throw new EndOfStreamException();
            copy.Write(buffer, 0, read);
            bytes -= read;
        }
    }

    // Speaker-to-mic loopback estimate. Never start automatically or enable sidetone.
    public async Task<int?> Calibrate(CancellationToken token)
    {
        using var wave = new MemoryStream();
        Header(wave, 4800);
        using (var writer = new BinaryWriter(wave, Encoding.ASCII, true))
            for (int i = 0; i < 2400; i++) writer.Write((short)(8000 * Math.Sin(i * Math.PI / 24) * Math.Sin(i * Math.PI / 2400)));
        wave.Position = 0;
        using var player = new SoundPlayer(wave);
        player.Load();
        var values = new List<int>();
        for (int trial = 0; trial < 3; trial++)
        {
            await Task.Delay(350, token);
            int floor = Math.Max(200, peak * 4);
            long start = Interlocked.Read(ref samples);
            Interlocked.Exchange(ref peakSample, -1);
            Volatile.Write(ref trigger, floor);
            player.Play();
            await Task.Delay(550, token);
            Volatile.Write(ref trigger, 0);
            long delta = Interlocked.Read(ref peakSample) - start;
            if (delta > 0 && delta < Rate / 2) values.Add((int)(delta * 1000 / Rate));
        }
        values.Sort();
        return values.Count == 3 && values.Last() - values.First() <= 60 ? values[1] : null;
    }

    void Kill() { try { if (!process.HasExited) process.Kill(true); } catch (InvalidOperationException) { } }
    public void Dispose()
    {
        Kill();
        if (pump.IsCompleted) process.Dispose();
        else _ = pump.ContinueWith(t => { _ = t.Exception; process.Dispose(); }, TaskScheduler.Default);
    }
}
