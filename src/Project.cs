using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Diagnostics;
using System.Globalization;
public readonly record struct BandStyle(int Speed, int Bar, int Height, bool Printed, bool Warm)
{
    public static BandStyle Read(JsonElement data)
    {
        double Field(string name, double fallback) => data.ValueKind == JsonValueKind.Object && data.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out double n) && double.IsFinite(n) ? n : fallback;
        return new(Field("pxPerSecondAt1920", 600) switch
        {
            450 => 450,
            750 => 750,
            _ => 600
        },
                   Field("bar", .2) switch
                   {
                       .15 => 288,
                       .3 => 576,
                       _ => 384
                   },
                   Field("height", .25) switch
                   {
                       .2 => 216,
                       .3 => 324,
                       _ => 270
                   },
                   Field("printed", 0) == 1, Field("warm", 0) == 1);
    }
    public JsonElement Save() => JsonSerializer.SerializeToElement(new { bar = Bar / 1920d, height = Height / 1080d, lanes = 3, pxPerSecondAt1920 = Speed, printed = Printed ? 1 : 0, warm = Warm ? 1 : 0 });
    public int Top => 1080 - Height;
    public int RowHeight => Height / 3;
    public int FontSize => Height * 53 / 270;
    public int VideoWidth => Top * 16 / 9;
    public int LabelSize => Height * 40 / 270;
    public int Center(int row) => Top + RowHeight * row + RowHeight / 2;
    public double X(long start, long now) => Bar + (start - now) * Speed / 1e6;
    public int Scale(Word word, double natural) => (int)Math.Clamp(Math.Round(((word.outUs - word.inUs) * Speed / 1e6 - 18) * 100 / Math.Max(1, natural)), 5, 300);
    public long Past => (long)((Bar - 190) * 1e6 / Speed);
    public long Future => (long)((1920 - Bar) * 1e6 / Speed);
    public string[] Colors => Warm ? ["944B2C", "694775", "33624D"] : ["A55223", "19549B", "106B49"];
}

public record DialogueLine(string id, string speaker, long inUs, long outUs, string text, List<Word> words);
public record Word(string id, long inUs, long outUs, string speaker, string text, bool locked = false)
{
    public double? confidence { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string Role
    {
        get; set;
    }
    [System.Text.Json.Serialization.JsonIgnore] public string Badge => (locked ? "● " : "") + (Role ?? speaker); [System.Text.Json.Serialization.JsonIgnore] public string Clock => TimeSpan.FromTicks(inUs * 10).ToString(@"hh\:mm\:ss\.fff");
}
public record Take(string id, string label, long startUs, string speaker, string cueId)
{
    public double gainDb { get; init; }
    public bool chosen { get; init; }
    public long durationUs { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string LocalFile
    {
        get; set;
    }
    [System.Text.Json.Serialization.JsonIgnore] public string Asset => "takes/" + id + ".wav";
}
public record Project(string formatId, int schemaVersion, string projectId, int revision, long durationUs, Dictionary<string, string> speakers, List<Word> words, Dictionary<string, string> assets, JsonElement layout)
{
    public const int MaxSpeakers = 24, MaxTakes = 512;
    public Dictionary<string, string> actors { get; init; } = new();
    public Dictionary<string, string> lineStates { get; init; } = new();
    public List<string> lineBreaks { get; init; } = [];
    public bool NeedsV5() => schemaVersion >= 5 || speakers.Count > 3 || actors.Count > 0 ||
        lineStates.Count > 0 || lineBreaks.Count > 0 || takes.Count > 60 || takes.Any(t => t.chosen || t.gainDb != 0);

    public List<DialogueLine> Lines()
    {
        var breaks = lineBreaks.ToHashSet(StringComparer.Ordinal);
        var result = new List<DialogueLine>();
        foreach (var group in words.GroupBy(w => w.speaker))
        {
            var line = new List<Word>();
            long end = 0;
            void Emit()
            {
                if (line.Count == 0) return;
                result.Add(new(line[0].id, group.Key, line[0].inUs, end, string.Join(" ", line.Select(w => w.text)), line));
                line = [];
                end = 0;
            }
            foreach (var word in group.OrderBy(w => w.inUs))
            {
                if (breaks.Contains(word.id) || word.inUs - end >= 750000) Emit();
                line.Add(word);
                end = Math.Max(end, word.outUs);
            }
            Emit();
        }
        return result.OrderBy(x => x.inUs).ToList();
    }

    public void PickTake(string id)
    {
        var selected = takes.Single(t => t.id == id);
        for (int i = 0; i < takes.Count; i++)
        {
            var t = takes[i];
            if (t.id == id || (t.speaker == selected.speaker && t.cueId == selected.cueId &&
                                (t.cueId != null || t.startUs == selected.startUs)))
                takes[i] = t with { chosen = t.id == id };
        }
    }

    // Unknown WAV duration is left unset. FFmpeg verifies the stream at playback/export.
    static long WaveDuration(Stream file)
    {
        file.Position = 12;
        using var r = new BinaryReader(file, System.Text.Encoding.ASCII, true);
        uint bytesPerSecond = 0;
        for (int n = 0; n < 128 && file.Position + 8 <= file.Length; n++)
        {
            uint tag = r.ReadUInt32(), size = r.ReadUInt32();
            long next = file.Position + size + (size & 1);
            if (file.Position + size > file.Length) return 0;
            if (tag == 0x20746d66 && size >= 16)
            {
                file.Position += 8;
                bytesPerSecond = r.ReadUInt32();
            }
            if (tag == 0x61746164 && bytesPerSecond > 0)
                return Math.Min(86400000000L, 1000000L * size / bytesPerSecond);
            file.Position = next;
        }
        return 0;
    }
    public List<Take> takes { get; init; } = [];
    public Take Attach(string file, long start, string role, string cue)
    {
        if (takes.Count >= MaxTakes || start < 0 || start >= durationUs || !speakers.ContainsKey(role))
            throw new InvalidDataException();
        using var src = File.OpenRead(file);
        if (src.Length is < 44 or > 268435456)
            throw new InvalidDataException();
        Span<byte> header = stackalloc byte[12];
        src.ReadExactly(header);
        if (!header[..4].SequenceEqual("RIFF"u8) || !header[8..].SequenceEqual("WAVE"u8))
            throw new InvalidDataException("WAV");
        src.Position = 0;
        var key = Convert.ToHexString(SHA256.HashData(src)).ToLowerInvariant();
        if (takes.Any(t => t.id == key))
            throw new InvalidDataException("Duplicate WAV");
        var item = new Take(key, Path.GetFileName(file), start, role, cue) { LocalFile = file, durationUs = WaveDuration(src) };
        takes.Add(item);
        return item;
    }
    const string Id = "7ec4a886-9af7-47a8-b1e9-b7e7af1b61d5";
    public static Project New(long us) => new(Id, 1, Guid.NewGuid().ToString(), 0, us, new() { { "a", "A" }, { "b", "B" }, { "c", "C" } }, [], new(), JsonSerializer.SerializeToElement(new { bar = .2, height = .25, lanes = 3, pxPerSecondAt1920 = 600 }));
    public static double X(long start, long now) => new BandStyle(600, 384, 270, false, false).X(start, now);
    public int Row(Word w) => Math.Max(0, speakers.Keys.ToList().IndexOf(w.speaker)) % 3;
    public IEnumerable<string> LaneNames()
    {
        var used = words.Select(w => w.speaker).ToHashSet();
        for (int i = 0; i < 3; i++)
            yield return string.Join(" / ", speakers.Where((s, j) => j % 3 == i && used.Contains(s.Key)).Select(s => s.Value));
    }
    public List<Word> Merge(IEnumerable<Word> analysis)
    {
        var anchors = takes.Select(t => t.cueId).OfType<string>().ToHashSet();
        var keep = words.Where(w => w.locked || anchors.Contains(w.id)).ToList();
        var spans = keep.OrderBy(w => w.inUs).ToArray();
        int index = 0;
        foreach (var w in analysis.OrderBy(w => w.inUs))
        {
            while (index < spans.Length && spans[index].outUs <= w.inUs)
                index++;
            if (index < spans.Length && spans[index].inUs < w.outUs)
                continue;
            keep.Add(w with
            {
                id = Guid.NewGuid().ToString(),
                speaker = speakers.ContainsKey(w.speaker) ? w.speaker : speakers.Keys.First()
            });
        }
        return keep.OrderBy(w => w.inUs).ToList();
    }
    const string Audio = "media/reduced.m4a";
    const string Master = "media/master.mp4", Reduced = "media/reduced.mp4";
    const long MaxMedia = 8589934592L;
    public static Project Load(string file, string target) => Load(file, target, out _);
    public static Project Load(string file, string target, out string bed, CancellationToken cancel = default, Action<double> progress = null)
    {
        cancel.ThrowIfCancellationRequested();
        bed = null;
        using var z = ZipFile.OpenRead(file);
        var e = z.GetEntry("manifest.json");
        if (z.Entries.Count is < 2 or > MaxTakes + 3 || e == null || e.Length > 8000000)
            throw new InvalidDataException();
        using var stream = e.Open();
        var p = JsonSerializer.Deserialize<Project>(stream);
        if (p?.formatId != Id || p.schemaVersion is not (1 or 2 or 3 or 4 or 5) || p.takes == null || p.assets == null || p.actors == null || p.lineStates == null || p.lineBreaks == null ||
           (p.schemaVersion < 4 && (p.takes.Count != 0 || p.assets.Count != Math.Min(2, p.schemaVersion))) ||
           z.Entries.Count != 1 + p.assets.Count || p.speakers == null || p.words == null || p.speakers.Count is < 1 or > MaxSpeakers || (p.schemaVersion < 5 && p.speakers.Count > 3) || p.durationUs <= 0 || p.durationUs > 86400000000L || p.words.Any(w => w == null || string.IsNullOrEmpty(w.id) || w.speaker == null || w.inUs < 0 || w.outUs <= w.inUs || w.outUs > p.durationUs || !p.speakers.ContainsKey(w.speaker) || string.IsNullOrEmpty(w.text)) || p.words.Select(w => w.id).Distinct().Count() != p.words.Count)
            throw new InvalidDataException();
        bool audio = p.assets.ContainsKey(Audio);
        bool reduced = p.assets.ContainsKey(Reduced);
        if (p.schemaVersion >= 4)
        {
            if (p.takes.Count > MaxTakes || (p.schemaVersion == 4 && p.takes.Count is < 1 or > 60) || (audio && reduced) || p.assets.Count != 1 + (audio || reduced ? 1 : 0) + p.takes.Count ||
               p.takes.Any(t => t == null || t.id == null || !System.Text.RegularExpressions.Regex.IsMatch(t.id, @"^[a-f0-9]{64}\z") ||
               t.durationUs is < 0 or > 86400000000L || !double.IsFinite(t.gainDb) || t.gainDb is < -60 or > 12 || t.startUs < 0 || t.startUs >= p.durationUs || t.speaker == null || !p.speakers.ContainsKey(t.speaker) ||
               !p.assets.TryGetValue(t.Asset, out var digest) || digest != t.id || z.GetEntry(t.Asset)?.Length > 268435456) ||
               p.takes.Select(t => t.id).Distinct().Count() != p.takes.Count)
                throw new InvalidDataException();
        }
        var master = p.schemaVersion == 1 ? p.assets.Keys.Single() : Master;
        if (!System.Text.RegularExpressions.Regex.IsMatch(master, @"^media/[A-Za-z0-9_-]+[.]mp4\z"))
            throw new InvalidDataException();
        var total = z.Entries.Sum(item => (double)item.Length);
        long done = 0;
        double last = 0;
        var buffer = new byte[1024 * 1024];
        void Extract(string key, string path)
        {
            var entry = z.GetEntry(key);
            if (entry == null || entry.Length is <= 0 or > MaxMedia || !p.assets.TryGetValue(key, out var hash))
                throw new InvalidDataException();
            using var input = entry.Open();
            var output = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite);
            try
            {
                using (output)
                {
                    using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    int bytes;
                    while ((bytes = input.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        cancel.ThrowIfCancellationRequested();
                        if (output.Position + bytes > entry.Length)
                            throw new InvalidDataException();
                        digest.AppendData(buffer, 0, bytes);
                        output.Write(buffer, 0, bytes);
                        done += bytes;
                        if (done / total - last >= .005)
                        {
                            last = done / total;
                            progress?.Invoke(last);
                        }
                    }
                    cancel.ThrowIfCancellationRequested();
                    if (output.Length != entry.Length || !Convert.ToHexString(digest.GetHashAndReset()).Equals(hash, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("SHA-256");
                }
            }
            catch { File.Delete(path); throw; }
        }
        var extracted = new List<string>();
        try
        {
            Extract(master, target);
            extracted.Add(target);
            if (p.schemaVersion is 2 or 3 || p.schemaVersion >= 4 && (audio || reduced))
            {
                bool m4a = p.schemaVersion == 3 || p.schemaVersion >= 4 && audio;
                var second = Path.ChangeExtension(target, m4a ? "reduced.m4a" : "reduced.mp4");
                Extract(m4a ? Audio : Reduced, second);
                extracted.Add(second);
                bed = second;
            }
            foreach (var item in p.takes)
            {
                var dest = Path.ChangeExtension(target, "take-" + extracted.Count + ".wav");
                Extract(item.Asset, dest);
                extracted.Add(dest);
                item.LocalFile = dest;
            }
        }
        catch { foreach (var path in extracted) File.Delete(path); throw; }
        return p;
    }
    public Project Save(string path, string video, string bed = null, CancellationToken cancel = default, Action<double> progress = null)
    {
        cancel.ThrowIfCancellationRequested();
        if ((schemaVersion is 2 or 3 || schemaVersion >= 4 && (assets.ContainsKey(Audio) || assets.ContainsKey(Reduced))) && bed == null)
            throw new InvalidOperationException("Missing reduced track");
        var tmp = path + "." + Guid.NewGuid() + ".partial";
        try
        {
            var p = this with
            {
                revision = revision + 1,
                schemaVersion = NeedsV5() ? 5 : takes.Count > 0 ? 4 : bed == null ? 1 : Path.GetExtension(bed) == ".m4a" ? 3 : 2,
                assets = new()
            };
            long total = new FileInfo(video).Length + (bed == null ? 0 : new FileInfo(bed).Length) + takes.Sum(t => new FileInfo(t.LocalFile).Length);
            long done = 0;
            double last = 0;
            var buffer = new byte[1024 * 1024];
            using (var z = ZipFile.Open(tmp, ZipArchiveMode.Create))
            {
                void Add(string key, string source)
                {
                    if (string.Equals(Path.GetFullPath(source), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
                        throw new IOException("Source = destination");
                    using var src = File.OpenRead(source);
                    if (src.Length is <= 0 or > MaxMedia)
                        throw new InvalidDataException();
                    using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    using var dest = z.CreateEntry(key, CompressionLevel.NoCompression).Open();
                    int length;
                    while ((length = src.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        cancel.ThrowIfCancellationRequested();
                        hash.AppendData(buffer, 0, length);
                        dest.Write(buffer, 0, length);
                        done += length;
                        if (done / (double)total - last >= .005)
                        {
                            last = done / (double)total;
                            progress?.Invoke(last);
                        }
                    }
                    p.assets[key] = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
                }
                Add(Master, video);
                if (bed != null)
                    Add(Path.GetExtension(bed) == ".m4a" ? Audio : Reduced, bed);
                foreach (var take in takes)
                {
                    Add(take.Asset, take.LocalFile);
                    if (p.assets[take.Asset] != take.id)
                        throw new InvalidDataException("Modified WAV");
                }
                var manifest = JsonSerializer.SerializeToUtf8Bytes(p);
                if (manifest.Length > 8000000)
                    throw new InvalidDataException();
                using var json = z.CreateEntry("manifest.json").Open();
                json.Write(manifest);
            }
            cancel.ThrowIfCancellationRequested();
            if (File.Exists(path))
                File.Replace(tmp, path, path + "." + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff") + ".bak");
            else
                File.Move(tmp, path);
            return p;
        }
        finally { File.Delete(tmp); }
    }
    public static string Tool(string name)
    {
        var local = Path.Combine(AppContext.BaseDirectory, name + ".exe");
        return File.Exists(local) ? local : name;
    }
    public void Render(string video, string dest, int delay, string bed = null, CancellationToken cancel = default, Action<double> progress = null, Func<string, double> measure = null, int fps = 60, int crf = 18, bool gpu = false)
    {
        cancel.ThrowIfCancellationRequested();
        dest = Path.GetFullPath(dest);
        if (new[] { video, bed }.Any(file => file != null && string.Equals(Path.GetFullPath(file), dest, StringComparison.OrdinalIgnoreCase)))
            throw new IOException("Source = destination");

        string dir = Directory.CreateTempSubdirectory().FullName, tmp = dest + "." + Guid.NewGuid() + ".mp4";
        try
        {
            var lines = new List<string> { "[Script Info]", "ScriptType: v4.00+", "PlayResX: 1920", "PlayResY: 1080", "WrapStyle: 2", "[V4+ Styles]", "Format: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, OutlineColour, BackColour, Bold, Italic, Underline, StrikeOut, ScaleX, ScaleY, Spacing, Angle, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, Encoding", "Style: Default,Segoe UI,53,&H00332A21,&H0,&H0,&H0,-1,0,0,0,100,100,0,0,1,0,0,4,0,0,0,1", "[Events]", "Format: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text" };
            string stamp(double t) => ((int)(t / 3600)).ToString(CultureInfo.InvariantCulture) + TimeSpan.FromSeconds(t).ToString(@"\:mm\:ss\.ff", CultureInfo.InvariantCulture);
            var style = BandStyle.Read(layout);
            lines[7] = lines[7].Replace("Segoe UI,53", "Segoe UI," + style.FontSize);
            var colors = style.Colors.Select(c => c[4..] + c[2..4] + c[..2]).ToArray();
            var font = Path.Combine(AppContext.BaseDirectory, "Caveat.ttf");
            if (!style.Printed && File.Exists(font))
            {
                Directory.CreateDirectory(Path.Combine(dir, "fonts"));
                File.Copy(font, Path.Combine(dir, "fonts", "Caveat.ttf"));
                lines[7] = lines[7].Replace("Segoe UI", "Caveat");
            }

            string Clean(string t) => t.Replace("\\", "").Replace("{", "").Replace("}", "").ReplaceLineEndings(" ");
            for (int i = 0; i < delay; i++)
                lines.Add($"Dialogue: 1,{stamp(i)},{stamp(i + 1)},Default,,0,0,0,,{{\\an5\\pos(960,{style.Top / 2})\\fs120\\c&HFFFFFF&\\bord3}}{delay - i}");
            var laneNames = LaneNames().ToArray();
            for (int i = 0; i < 3; i++)
                if (words.Any(w => Row(w) == i))
                    lines.Add($"Dialogue: 2,0:00:00.00,{stamp(durationUs / 1e6 + delay)},Default,,0,0,0,,{{\\pos(15,{style.Center(i)})\\c&H{colors[i]}&\\fs{style.LabelSize}}}{Clean(laneNames[i])}");
            foreach (var w in words)
            {
                double t = w.inUs / 1e6 + delay, a = Math.Max(0, t - style.Future / 1e6), b = w.outUs / 1e6 + delay + style.Bar / (double)style.Speed;
                int y = style.Center(Row(w));
                var txt = w.text.Replace("\\", "").Replace("{", "").Replace("}", "").ReplaceLineEndings(" ");
                int scale = style.Scale(w, measure?.Invoke(w.text) ?? txt.Length * 25);
                var move = FormattableString.Invariant($"\\move({style.Bar + style.Speed * (t - a):0},{y},{style.Bar + style.Speed * (t - b):0},{y})");
                lines.Add($"Dialogue: 0,{stamp(a)},{stamp(b)},Default,,0,0,0,,{{{move}\\clip(195,{style.Top},1920,1080)\\c&H{colors[Row(w)]}&\\fscx{scale}}}{txt}");
            }
            File.WriteAllLines(Path.Combine(dir, "band.ass"), lines);

            var pi = new ProcessStartInfo(Tool("ffmpeg")) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = dir, RedirectStandardError = true };
            string vf = $"scale={style.VideoWidth}:{style.Top}:force_original_aspect_ratio=decrease,pad=1920:1080:(ow-iw)/2:({style.Top}-ih)/2,setsar=1,fps={fps},tpad=start={delay * fps}:start_mode=clone,drawbox=0:{style.Top}:iw:{style.Height}:0xfff9ef:t=fill,ass=band.ass:fontsdir=fonts,drawbox={style.Bar - 2}:{style.Top}:5:{style.Height}:0xdf2536:t=fill";
            void Args(params string[] values)
            {
                foreach (var value in values)
                    pi.ArgumentList.Add(value);
            }
            pi.RedirectStandardOutput = true;
            Args("-v", "error", "-nostdin", "-progress", "pipe:1", "-i", Path.GetFullPath(video));
            if (bed != null)
                Args("-i", Path.GetFullPath(bed));
            Args("-map", "0:v:0", "-map", bed == null ? "0:a:0?" : "1:a:0", "-vf", vf, "-af", $"adelay={delay * 1000}:all=1,apad", "-shortest", "-c:v", gpu ? "h264_nvenc" : "libx264", gpu ? "-cq" : "-crf", crf.ToString(), "-pix_fmt", "yuv420p", "-preset", gpu ? "p5" : "veryfast", "-c:a", "aac", "-movflags", "+faststart", tmp);
            using var proc = Process.Start(pi);
            using var registration = cancel.Register(() => { try { proc.Kill(true); } catch (InvalidOperationException) { } });
            var errors = proc.StandardError.ReadToEndAsync();
            while (proc.StandardOutput.ReadLine() is string line)
                if (line.StartsWith("out_time_us=") && long.TryParse(line[12..], out var us))
                    progress?.Invoke(Math.Clamp(us / (durationUs + delay * 1e6), 0, 1));
            proc.WaitForExit();
            cancel.ThrowIfCancellationRequested();
            if (proc.ExitCode != 0)
            {
                if (gpu)
                {
                    Render(video, dest, delay, bed, cancel, progress, measure, fps, crf, false);
                    return;
                }
                throw new IOException(errors.Result);
            }
            Verify(tmp, delay);
            cancel.ThrowIfCancellationRequested();
            File.Move(tmp, dest, true);
        }
        finally { Directory.Delete(dir, true); File.Delete(tmp); }
    }
    void Verify(string tmp, int delay)
    {
        var probe = new ProcessStartInfo(Tool("ffprobe")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        foreach (var a in new[] { "-v", "error", "-select_streams", "v:0", "-show_entries", "stream=duration", "-of", "csv=p=0", tmp })
            probe.ArgumentList.Add(a);
        using var check = Process.Start(probe);
        var result = check.StandardOutput.ReadToEnd().Trim();
        check.WaitForExit();
        if (check.ExitCode != 0 || !double.TryParse(result, NumberStyles.Float, CultureInfo.InvariantCulture, out var length) || Math.Abs(length - durationUs / 1e6 - delay) > .25)
            throw new InvalidDataException("FFprobe: " + result);
    }
    public void Remix(string reference, string bed, string dest, int delay, CancellationToken cancel)
    {
        var tmp = dest + "." + Guid.NewGuid() + ".mp4";
        try
        {
            var si = new ProcessStartInfo(Tool("ffmpeg")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
            foreach (var arg in new[] { "-v", "error", "-nostdin", "-i", reference, "-i", bed, "-map", "0:v:0", "-map", "1:a:0", "-c:v", "copy", "-af", $"adelay={delay * 1000}:all=1,apad", "-shortest", "-c:a", "aac", "-movflags", "+faststart", tmp })
                si.ArgumentList.Add(arg);
            cancel.ThrowIfCancellationRequested();
            using var proc = Process.Start(si);
            using var registration = cancel.Register(() => { try { proc.Kill(true); } catch (InvalidOperationException) { } });
            var error = proc.StandardError.ReadToEnd();
            proc.WaitForExit();
            cancel.ThrowIfCancellationRequested();
            if (proc.ExitCode != 0)
                throw new IOException(error);
            Verify(tmp, delay);
            cancel.ThrowIfCancellationRequested();
            File.Move(tmp, dest);
        }
        finally { File.Delete(tmp); }
    }
    public void Mix(string source, string bed, IReadOnlyList<Take> clips, string dest, CancellationToken cancel, Action<double> progress)
    {
        if (clips.Count is 0 or > 60)
            throw new ArgumentOutOfRangeException(nameof(clips));
        dest = Path.GetFullPath(dest);
        if (File.Exists(dest) || string.Equals(dest, Path.GetFullPath(source), StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose a new file");
        var tmp = dest + "." + Guid.NewGuid() + ".mp4";
        try
        {
            var si = new ProcessStartInfo(Tool("ffmpeg")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
            void Args(params string[] values)
            {
                foreach (var value in values)
                    si.ArgumentList.Add(value);
            }
            Args("-v", "error", "-nostdin", "-progress", "pipe:1", "-i", source);
            var filters = new List<string>();
            string mix = "";
            int input = 1;
            if (bed != null)
            {
                Args("-i", bed);
                filters.Add("[1:a:0]aresample=48000,volume=0.8,apad[bg]");
                mix = "[bg]";
                input++;
            }
            foreach (var clip in clips)
            {
                cancel.ThrowIfCancellationRequested();
                if (!takes.Contains(clip))
                    throw new InvalidDataException();
                using (var src = File.OpenRead(clip.LocalFile))
                    if (!string.Equals(Convert.ToHexString(SHA256.HashData(src)), clip.id, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("WAV");
                Args("-i", clip.LocalFile);
                var offset = (clip.startUs * 48 + 500) / 1000;
                filters.Add($"[{input}:a:0]aresample=48000,volume={clip.gainDb.ToString(CultureInfo.InvariantCulture)}dB,adelay={offset}S:all=1,apad[t{input}]");
                mix += $"[t{input}]";
                input++;
            }
            filters.Add($"{mix}amix=inputs={input - 1}:normalize=0,alimiter=limit=0.94:level=0:latency=1[mix]");
            Args("-filter_complex", string.Join(";", filters), "-map", "0:v:0", "-map", "[mix]", "-t", (durationUs / 1e6).ToString(CultureInfo.InvariantCulture), "-c:v", "copy", "-c:a", "aac", "-b:a", "192k", "-movflags", "+faststart", tmp);
            using var proc = Process.Start(si);
            using var registration = cancel.Register(() => { try { proc.Kill(true); } catch (InvalidOperationException) { } });
            var error = proc.StandardError.ReadToEndAsync();
            while (proc.StandardOutput.ReadLine() is string line)
                if (line.StartsWith("out_time_us=") && long.TryParse(line[12..], out var us))
                    progress(Math.Clamp(us / (double)durationUs, 0, 1));
            proc.WaitForExit();
            cancel.ThrowIfCancellationRequested();
            if (proc.ExitCode != 0)
                throw new IOException(error.Result);
            Verify(tmp, 0);
            cancel.ThrowIfCancellationRequested();
            File.Move(tmp, dest);
        }
        finally { File.Delete(tmp); }
    }


}
