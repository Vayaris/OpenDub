using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
partial class Studio
{
    readonly TextBlock status = new() { Margin = new(8), Foreground = B("C6BCAC") };
    static ComboBox Choice(int width, params string[] items) => new() { Width = width, ItemsSource = items.Length == 0 ? null : items, SelectedIndex = 0, Margin = new(4), VerticalContentAlignment = VerticalAlignment.Center };
    readonly ComboBox voices = Choice(106, L("1 voix", "1 voice"), L("2 voix • test", "2 voices • test"), L("3 voix • test", "3 voices • test"), "4 • beta", "5 • beta", "6 • beta", "7 • beta", "8 • beta");
    readonly ComboBox model = Choice(85, "base", "tiny", "small", "medium"), language = Choice(80, "Auto", "FR", "EN", "ES", "DE", "IT", "JA");
    string bedPath;
    readonly CheckBox reduced = new() { Content = L("Atténué", "Reduced"), Margin = new(10), Foreground = Brushes.White, IsEnabled = false };
    readonly ProgressBar progress = new() { Width = 130, Height = 6, Maximum = 1, Margin = new(6), Foreground = B("E6B572") };
    readonly Button stop = new() { Content = L("Interrompre", "Cancel"), Padding = new(8, 3, 8, 3), Margin = new(4) };
    CancellationTokenSource operation;
    readonly Stopwatch elapsed = new();
    string FF => Project.Tool("ffmpeg");
#if INSTALLED
    static string Data => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenDub", "Data");
#else
    static string Data => Path.Combine(AppContext.BaseDirectory, "Data");
#endif
    static string Python => Path.Combine(Data, "runtime", "python.exe");
    void Begin(bool cancellable = true)
    {
        busy = true;
        Pause();
        operation = new();
        elapsed.Restart();
        ((DockPanel)Content).Children[1].IsEnabled = false;
        workbar.Visibility = Visibility.Visible;
        stop.IsEnabled = cancellable;
        progress.IsIndeterminate = true;
        progress.Value = 0;
        message.Text = L("Préparation…", "Preparing…");
    }
    void Finish()
    {
        operation.Dispose();
        operation = null;
        busy = false;
        ((DockPanel)Content).Children[1].IsEnabled = true;
        workbar.Visibility = Visibility.Collapsed;
    }
    void Report(double fraction)
    {
        progress.IsIndeterminate = false;
        progress.Value = fraction;
        message.Text = $"{fraction:P0}" + (fraction > .02 ? $"   ~ {elapsed.Elapsed.TotalSeconds * (1 - fraction) / fraction:0} s" : "");
    }
    async Task Run(string exe, params string[] args)
    {
        var token = operation.Token;
        token.ThrowIfCancellationRequested();
        var si = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var a in args)
            si.ArgumentList.Add(a);
        si.Environment["PYTHONUTF8"] = "1";
        si.Environment["OD_VOICES"] = args.Contains("clip") ? "1" : (voices.SelectedIndex + 1).ToString();
        si.Environment["OD_DEVICE"] = prefs.UseGpu ? "cuda" : "cpu";
        si.Environment["OD_FFMPEG"] = FF;
        si.Environment["OD_TEMP"] = temp;
        si.Environment["OD_LANGUAGE"] = language.SelectedIndex == 0 ? "" : language.Text.ToLowerInvariant();
        if (!File.Exists(Python))
        {
            si.Environment["OD_DATA"] = Data;
            si.Environment["HF_HOME"] = Path.Combine(Data, "hf");
            si.Environment["HF_HUB_DISABLE_XET"] = "1";
        }
        if (File.Exists(Python))
        {
            si.Environment["PYTHONPATH"] = Path.Combine(Data, "packages");
            si.Environment["PYTHONNOUSERSITE"] = "1";
            si.Environment["OD_DATA"] = Data;
            si.Environment["HF_HOME"] = Path.Combine(Data, "hf");
            si.Environment["HF_HUB_DISABLE_XET"] = "1";
            si.Environment["HF_HUB_OFFLINE"] = !args.Contains("fetch") && (model.Text is "base" or "small" || args.Contains("bed")) ? "1" : "0";
        }
        using var proc = Process.Start(si);
        using var registration = token.Register(() => { try { proc.Kill(true); } catch (InvalidOperationException) { } });
        var err = proc.StandardError.ReadToEndAsync();
        while (await proc.StandardOutput.ReadLineAsync() is string line)
        {
            if (line.EndsWith('%') && int.TryParse(line[..^1], out var percent))
                Report(percent / 100d);
            else if (line.StartsWith("out_time="))
                message.Text = line[9..];
            else if (!line.Contains('=') && line.Length > 0)
                message.Text = line[..Math.Min(70, line.Length)];
        }
        await proc.WaitForExitAsync();
        var details = await err;
        token.ThrowIfCancellationRequested();
        if (proc.ExitCode != 0)
            throw new IOException(details.Length > 1400 ? details[^1400..] : details);
    }
    async void Job(string mode, string source = null, Preparation plan = null)
    {
        if (busy || studioOpen || p == null && source == null)
            return;
        bool asr = mode is "asr" or "both";
        if (asr && p.words.Count > 0 && MessageBox.Show(L("Remplacer les mots non verrouillés ?", "Replace unlocked words?"), "OpenDub", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
            return;
        bool portable = File.Exists(Python);
        if (mode != "convert" && (!portable || asr && model.Text is not ("base" or "small")) && MessageBox.Show(L("Autoriser le téléchargement des composants ou du modèle manquant ? Le média reste local.", "Allow downloads of missing components or model? Media stays local."), "OpenDub", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
            return;
        Begin();
        try
        {
            var folder = Directory.CreateDirectory(Path.Combine(temp, Guid.NewGuid().ToString())).FullName;
            if (mode == "convert")
            {
                var trackIndex = await PickAudio(source);
                if (trackIndex == null || operation.IsCancellationRequested)
                    return;
                if (trackIndex.Value.Direct)
                {
                    Open(source, null, plan);
                    return;
                }
                var output = Path.Combine(folder, "video.mp4");
                await Run(FF, "-v", "error", "-nostdin", "-progress", "pipe:1", "-i", source, "-map", "0:v:0", "-map", $"0:a:{trackIndex.Value.Audio}?", "-vf", "scale=trunc(iw/2)*2:trunc(ih/2)*2", "-c:v", "libx264", "-pix_fmt", "yuv420p", "-preset", "veryfast", "-c:a", "aac", output);
                Open(output, source, plan);
                return;
            }
            string py = await PreparePython();
            string worker = Path.Combine(AppContext.BaseDirectory, "worker.py");
            if (asr)
            {
                var json = Path.Combine(folder, "words.json");
                message.Text = L("Transcription locale…", "Local transcription…");
                await Run(py, worker, "asr", video, json, model.Text);
                var result = JsonSerializer.Deserialize<List<Word>>(File.ReadAllText(json)).Where(w => w.inUs >= 0 && w.inUs < p.durationUs && w.outUs > w.inUs).Select(w => w with { outUs = Math.Min(p.durationUs, w.outUs) }).ToList();
                if (result.Count == 0)
                    throw new Exception(L("Aucune parole détectée.", "No speech detected."));
                if (prefs.Guided && p.words.Count > 0 && !ApproveAnalysis(p.words, result)) return;
                Remember();
                foreach (var key in result.Select(w => w.speaker).Distinct())
                    if (!p.speakers.ContainsKey(key) && p.speakers.Count < Project.MaxSpeakers)
                        p.speakers[key] = L("Voix ", "Voice ") + (p.speakers.Count + 1);
                p = p with
                {
                    words = p.Merge(result)
                };
                Refresh();
            }
            if (mode is "bed" or "both")
            {
                elapsed.Restart();
                progress.IsIndeterminate = true;
                message.Text = L("Séparation locale…", "Local separation…");
                var track = Path.Combine(folder, "bed.m4a");
                await Run(py, worker, "bed", video, track, FF);
                bedPath = track;
                renamed = true;
                reduced.IsEnabled = true;
                reduced.IsChecked = true;
                SwitchAudio();
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { MessageBox.Show(e.Message, "OpenDub"); }
        finally { Finish(); }
    }
}
