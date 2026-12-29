using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;
using System.Text.RegularExpressions;

partial class Studio
{
    bool studioOpen, StudioCapturing;
    string takeFolder;
    int captureDelayMs;
    void Takes()
    {
        if (p == null || busy || studioOpen) return;
        Pause();
        studioOpen = true;
        try { new RecordingRoom(this).Run(); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "OpenDub"); }
        finally { LiveCue = null; studioOpen = StudioCapturing = false; }
    }

    sealed class RecordingRoom
    {
        readonly Studio owner;
        readonly Project project;
        readonly List<DialogueLine> lines;
        readonly Window room;
        readonly MediaElement picture = new() { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Close, ScrubbingEnabled = true, Stretch = Stretch.Uniform };
        readonly Canvas strip = new() { Background = B("FFF8E9"), Height = 84, ClipToBounds = true };
        readonly TextBlock info = Caption("", 13, "F1C78D"), clock = Caption("00:00.000", 15), lineText = Caption("", 16, "F5F1E9");
        readonly ProgressBar meter = new() { Height = 8, Margin = new(6), Maximum = 1, Foreground = B("93BA95"), Background = B("3A3731") };
        readonly StackPanel channels = new(), right = new() { Margin = new(12) };
        readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(20) };
        readonly ComboBox devices = Choice(248), role = Choice(248), cue = Choice(248);
        readonly ComboBox profile = Choice(248, L("Brut", "Raw"), L("Voix claire", "Clear voice"), L("Pièce bruyante", "Noisy room"));
        readonly ComboBox pre = Choice(84, "0 s", "1 s", "2 s", "3 s");
        readonly CheckBox repeat = new() { Content = L("Boucle", "Loop"), Margin = new(8), VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.White };
        readonly CheckBox useBed = new() { Content = L("Fond atténué", "Reduced bed"), Margin = new(6), Foreground = Brushes.White };
        readonly TextBox delay = new() { Width = 60, Margin = new(4), Padding = new(5) };
        readonly TextBox duration = new() { Width = 60, Margin = new(4), Padding = new(5) };
        readonly ListBox clips = new() { Margin = new(4), Height = 116, Foreground = Brushes.White, Background = B("161512"), BorderThickness = new(0) };
        readonly HashSet<string> muted = [];
        readonly WrapPanel playback = new();
        readonly Button record, stopButton;
        MicSession mic;
        CancellationTokenSource action;
        bool playing, loaded, updating, preview, running, closed, suppressLoop;
        string solo, compareId, previewPath;
        long fromUs, untilUs, pendingUs, liveStart;
        long lastUs = -1;
        string Speaker => role.SelectedItem is ComboBoxItem r ? (string)r.Tag : project.speakers.Keys.First();
        DialogueLine Line => (cue.SelectedItem as ComboBoxItem)?.Tag as DialogueLine;
        Take Current => clips.SelectedItem is ListBoxItem item ? project.takes.Find(t => t.id == (string)item.Tag) : null;
        long Start => Line?.inUs ?? Math.Clamp(owner.media.Position.Ticks / 10, 0, project.durationUs - 1);
        long Position => picture.Position.Ticks / 10;
        long Duration => double.TryParse(duration.Text.Replace(',', '.'), CultureInfo.InvariantCulture, out var sec) && sec is >= .1 and <= 600
            ? (long)(sec * 1000000) : throw new InvalidDataException(L("Durée attendue : 0,1 à 600 s.", "Choose 0.1 to 600 seconds."));

        public RecordingRoom(Studio owner)
        {
            this.owner = owner;
            project = owner.p;
            lines = project.Lines();
            var root = new DockPanel { Background = B("171613") };
            var area = SystemParameters.WorkArea;
            room = new Window { Owner = owner, Title = "OpenDub    /    Studio", FontFamily = new FontFamily("Segoe UI"),
                FontSize = 14, Width = Math.Min(1370, area.Width * .95), Height = Math.Min(920, area.Height * .94),
                MinWidth = 740, MinHeight = 475, Content = root, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = B("171613"), Foreground = Brushes.White };
            Dark(room);
            var side = new ScrollViewer { Width = 310, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = right, Background = B("24231F") };
            DockPanel.SetDock(side, Dock.Right);
            root.Children.Add(side);
            var bar = new DockPanel { Margin = new(12,9,12,8) };
            DockPanel.SetDock(bar, Dock.Bottom);
            root.Children.Add(bar);
            stopButton = Btn(bar, "■  Stop", Stop);
            record = Btn(bar, L("●  Enregistrer", "●  Record"), () => Capture(false), true);
            record.IsEnabled = false;
            info.TextTrimming = TextTrimming.CharacterEllipsis;
            bar.Children.Add(info);
            var tracks = new ScrollViewer { Content = channels, Height = 128, Margin = new(12,0,12,0), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            DockPanel.SetDock(tracks, Dock.Bottom);
            root.Children.Add(tracks);
            playback.Margin = new(9,6,9,5);
            DockPanel.SetDock(playback, Dock.Bottom);
            root.Children.Add(playback);
            Btn(playback, L("▶ Répéter", "▶ Rehearse"), () => Play(Start, Duration, false));
            Btn(playback, L("Écouter le mix", "Preview mix"), () => Preview(MixSet(), false));
            playback.Children.Add(repeat);
            clock.FontFamily = new FontFamily("Consolas");
            playback.Children.Add(clock);
            DockPanel.SetDock(strip, Dock.Bottom);
            root.Children.Add(strip);
            var caption = new Border { Background = B("201F1C"), Padding = new(9,6,9,6), Child = lineText };
            lineText.TextTrimming = TextTrimming.CharacterEllipsis;
            DockPanel.SetDock(caption, Dock.Top);
            root.Children.Add(caption);
            root.Children.Add(new Border { Background = Brushes.Black, Child = picture });
            room.SizeChanged += (_, _) => { tracks.Height = room.ActualHeight < 640 ? 74 : 128; strip.Height = room.ActualHeight < 640 ? 65 : 84; lastUs = -1; };
            void Heading(string label)
            {
                var h = Caption(label, 15, "F6D8AD");
                h.FontWeight = FontWeights.SemiBold;
                h.Margin = new(5,12,5,4);
                right.Children.Add(h);
            }
            WrapPanel Controls()
            {
                var row = new WrapPanel();
                right.Children.Add(row);
                return row;
            }
            Heading(L("Personnage et réplique", "Character and line"));
            foreach (var pair in project.speakers)
                role.Items.Add(new ComboBoxItem { Content = pair.Value, Tag = pair.Key });
            right.Children.Add(role);
            right.Children.Add(cue);
            var range = Controls();
            range.Children.Add(Caption(L("Durée (s)", "Length (s)")));
            range.Children.Add(duration);
            range.Children.Add(Caption(L("Avant", "Lead")));
            range.Children.Add(pre);
            pre.SelectedIndex = 2;
            Heading(L("Entrée micro", "Microphone input"));
            right.Children.Add(devices);
            right.Children.Add(meter);
            right.Children.Add(profile);
            var calibration = Controls();
            calibration.Children.Add(Caption(L("Retard (ms)", "Latency (ms)")));
            delay.Text = owner.captureDelayMs.ToString();
            calibration.Children.Add(delay);
            Btn(calibration, L("Calibrer", "Calibrate"), () => Capture(true));
            var folder = Btn(right, L("Dossier des prises…", "Takes folder…"), () => PickFolder());
            folder.ToolTip = owner.takeFolder;
            Heading(L("Prises  ·  ★ retenue", "Takes  ·  ★ selected"));
            right.Children.Add(clips);
            var compare = Controls();
            Btn(compare, L("Écouter", "Listen"), () => { if (Current != null) Preview([Current], true); });
            Btn(compare, "A / B", Compare);
            Btn(compare, L("★ Retenir", "★ Choose"), () =>
            {
                if (Current is not Take take) return;
                project.PickTake(take.id);
                Changed(take.id);
            });
            var adjust = Controls();
            Btn(adjust, "−10 ms", () => Nudge(-10000, 0));
            Btn(adjust, "+10 ms", () => Nudge(10000, 0));
            Btn(adjust, "−1 dB", () => Nudge(0, -1));
            Btn(adjust, "+1 dB", () => Nudge(0, 1));
            var files = Controls();
            Btn(files, L("Importer WAV", "Import WAV"), Import);
            Btn(files, L("Retirer", "Detach"), Detach);
            useBed.IsEnabled = owner.bedPath != null;
            useBed.IsChecked = useBed.IsEnabled;
            right.Children.Add(useBed);
            Btn(right, L("Exporter le mix vidéo…", "Export video mix…"), Export, true);
            role.SelectedIndex = Math.Max(0, project.speakers.Keys.ToList().IndexOf(owner.selected?.speaker));
            role.SelectionChanged += (_, _) => SelectRole();
            cue.SelectionChanged += (_, _) => { if (!updating) SelectLine(); };
            SelectRole();
            picture.MediaOpened += (_, _) =>
            {
                loaded = true;
                picture.Pause();
                Seek(pendingUs);
                if (playing) picture.Play();
            };
            picture.MediaEnded += (_, _) => FinishPlayback();
            picture.MediaFailed += (_, e) => { Stop(); Status(e.ErrorException.Message); };
            room.Closing += (_, e) => { if (running) { e.Cancel = true; Stop(); } };
            room.Closed += (_, _) => { closed = true; timer.Stop(); picture.Close(); CleanupPreview(); };
            room.Loaded += async (_, _) =>
            {
                picture.Source = new Uri(owner.video);
                picture.Play(); picture.Pause();
                timer.Start();
                await Inputs();
            };
            timer.Tick += (_, _) => Tick();
            owner.LiveCue = ms => { if (!running && !closed) { Stop(); liveStart = ms; Seek(Start); Status("Live Dub"); } };
        }

        public void Run() => room.ShowDialog();
        void Status(string text) { info.Text = text; info.ToolTip = text; }
        void Seek(long us)
        {
            pendingUs = Math.Clamp(us, 0, project.durationUs - 1);
            if (loaded) picture.Position = TimeSpan.FromTicks(pendingUs * 10);
            lastUs = -1;
        }
        void SelectRole()
        {
            updating = true;
            cue.Items.Clear();
            cue.Items.Add(new ComboBoxItem { Content = L("Depuis le curseur", "From playhead") });
            int index = 0;
            foreach (var line in lines.Where(l => l.speaker == Speaker))
            {
                int n = cue.Items.Add(new ComboBoxItem { Content = $"{line.inUs / 1e6:0.0}s   {line.text}", ToolTip = line.text, Tag = line, MaxWidth = 286 });
                if (line.words.Any(w => w.id == owner.selected?.id)) index = n;
            }
            cue.SelectedIndex = index == 0 && cue.Items.Count > 1 ? 1 : index;
            updating = false;
            SelectLine();
        }
        void SelectLine()
        {
            Stop();
            lineText.Text = project.speakers[Speaker] + "   /   " + (Line?.text ?? L("Depuis le curseur", "From playhead"));
            lineText.ToolTip = lineText.Text;
            var seconds = Math.Clamp(((Line?.outUs ?? Start + 9700000) - Start) / 1e6 + .3, .1, 600);
            duration.Text = seconds.ToString("0.0", CultureInfo.InvariantCulture);
            Seek(Start);
            RefreshClips();
            DrawTracks();
        }
        void RefreshClips(string selectedId = null)
        {
            clips.Items.Clear();
            int select = -1;
            foreach (var t in project.takes.Where(t => t.speaker == Speaker).OrderByDescending(t => t.cueId == Line?.id))
            {
                int n = clips.Items.Add(new ListBoxItem { Content = $"{(t.chosen ? "★" : "·")} {t.startUs / 1e6:0.000}s   {t.gainDb:+0;-0;0} dB   {t.label}",
                    Tag = t.id, ToolTip = t.label, Foreground = B(t.chosen ? "F7CC86" : "E0DCD4") });
                if (t.id == selectedId) select = n;
            }
            clips.SelectedIndex = Math.Max(0, select);
            if (clips.SelectedItem != null) clips.ScrollIntoView(clips.SelectedItem);
        }
        void Changed(string id = null)
        {
            owner.renamed = true;
            owner.review?.Invalidate();
            RefreshClips(id);
            DrawTracks();
        }
        void Nudge(long us, int db)
        {
            if (Current is not Take t) return;
            var pos = Math.Clamp(t.startUs + us, 0, project.durationUs - 1);
            project.takes[project.takes.IndexOf(t)] = t with { startUs = pos, gainDb = Math.Clamp(t.gainDb + db, -60, 12) };
            Changed(t.id);
            Seek(pos);
        }
        void DrawTracks()
        {
            channels.Children.Clear();
            foreach (var pair in project.speakers.Where(k => k.Key == Speaker || project.takes.Any(t => t.speaker == k.Key)))
            {
                var id = pair.Key;
                var row = new DockPanel { Margin = new(0,1,0,1), Background = B("252420") };
                channels.Children.Add(row);
                var name = Caption(pair.Value, 13, id == Speaker ? "FFCA83" : "D5D0C6");
                name.Width = room.ActualWidth is > 0 and < 840 ? 45 : 76;
                name.TextTrimming = TextTrimming.CharacterEllipsis;
                name.ToolTip = pair.Value;
                row.Children.Add(name);
                var mute = Btn(row, "M", () => { if (!muted.Add(id)) muted.Remove(id); DrawTracks(); });
                mute.Background = B(muted.Contains(id) ? "A23F32" : "393733");
                mute.Padding = new(7,3,7,3);
                mute.ToolTip = L("Couper la piste", "Mute track");
                var only = Btn(row, "S", () => { solo = solo == id ? null : id; DrawTracks(); });
                only.Background = B(solo == id ? "82602F" : "393733");
                only.Padding = mute.Padding;
                only.ToolTip = "Solo";
                var rail = new Canvas { ClipToBounds = true, Margin = new(5,2,5,2), Height = 28, Background = B("131311") };
                row.Children.Add(rail);
                var cursor = new Border { Background = B("FFF1C9"), IsHitTestVisible = false, Width = 2, Height = 28, Tag = "cursor" };
                void Layout()
                {
                    rail.Children.Clear();
                    double scale = rail.ActualWidth / project.durationUs;
                    foreach (var clip in project.takes.Where(t => t.speaker == id).OrderBy(t => t.chosen))
                    {
                        var block = new Border { Background = B(clip.chosen ? "DDA75F" : "67645B"),
                            Width = Math.Max(4, (clip.durationUs > 0 ? clip.durationUs : 500000) * scale), Height = clip.chosen ? 18 : 6,
                            CornerRadius = new(2), ToolTip = $"{clip.label} · {clip.startUs / 1e6:0.000}s", Cursor = System.Windows.Input.Cursors.SizeWE };
                        Canvas.SetTop(block, clip.chosen ? 1 : 21);
                        Canvas.SetLeft(block, clip.startUs * scale);
                        double origin = 0;
                        block.MouseLeftButtonDown += (_, e) =>
                        {
                            if (running) return;
                            origin = e.GetPosition(rail).X;
                            block.CaptureMouse();
                            e.Handled = true;
                        };
                        block.MouseMove += (_, e) =>
                        {
                            if (block.IsMouseCaptured) Canvas.SetLeft(block, Math.Clamp(clip.startUs * scale + e.GetPosition(rail).X - origin, 0, rail.ActualWidth));
                        };
                        block.MouseLeftButtonUp += (_, e) =>
                        {
                            if (!block.IsMouseCaptured || scale <= 0) return;
                            block.ReleaseMouseCapture();
                            double delta = e.GetPosition(rail).X - origin;
                            var pos = Math.Clamp(clip.startUs + (long)(delta / scale), 0, project.durationUs - 1);
                            role.SelectedIndex = project.speakers.Keys.ToList().IndexOf(id);
                            if (Math.Abs(delta) >= 2 && project.takes.IndexOf(clip) is >= 0 and var idx)
                            {
                                project.takes[idx] = clip with { startUs = pos };
                                Changed(clip.id);
                            }
                            else { RefreshClips(clip.id); DrawTracks(); }
                            Seek(pos);
                            e.Handled = true;
                        };
                        rail.Children.Add(block);
                    }
                    rail.Children.Add(cursor);
                }
                rail.SizeChanged += (_, _) => Layout();
                rail.MouseLeftButtonDown += (_, e) => { if (!running && rail.ActualWidth > 0) { Stop(); Seek((long)(e.GetPosition(rail).X * project.durationUs / rail.ActualWidth)); } };
            }
        }
        void Tick()
        {
            meter.Value = mic?.Peak ?? 0;
            meter.Foreground = B(meter.Value > .93 ? "E16A51" : "96C598");
            if (liveStart > 0 && Environment.TickCount64 >= liveStart)
            {
                liveStart = 0;
                if (!running) Play(Start, Line == null ? 10000000 : Line.outUs - Start + 300000, false, false);
            }
            if (!loaded) return;
            long us = Position;
            if (playing && us >= untilUs) { FinishPlayback(); return; }
            if (lastUs == us) return;
            lastUs = us;
            clock.Text = TimeSpan.FromTicks(us * 10).ToString(@"hh\:mm\:ss\.fff");
            foreach (var row in channels.Children.OfType<DockPanel>())
                if (row.Children[row.Children.Count - 1] is Canvas c && c.Children.Count > 0)
                    Canvas.SetLeft(c.Children[c.Children.Count - 1], us * c.ActualWidth / project.durationUs);
            strip.Children.Clear();
            double rate = Math.Max(110, strip.ActualWidth / 4.5), anchor = strip.ActualWidth * .22;
            double top = strip.Height / 3;
            var mark = new Border { Width = 3, Height = strip.Height, Background = B("C33933") };
            Canvas.SetLeft(mark, anchor);
            strip.Children.Add(mark);
            foreach (var word in owner.timeline.Where(w => w.outUs >= us - 1200000 && w.inUs <= us + 4000000))
            {
                var label = new TextBlock { Text = word.text, FontWeight = FontWeights.SemiBold, FontSize = top * .75,
                    Foreground = B(word.speaker == Speaker ? "652E18" : "79726A") };
                label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                var width = Math.Max(4, (word.outUs - word.inUs) / 1e6 * rate - 3);
                label.RenderTransform = new ScaleTransform(Math.Min(1.7, width / Math.Max(1, label.DesiredSize.Width)), 1);
                Canvas.SetLeft(label, anchor + (word.inUs - us) / 1e6 * rate);
                Canvas.SetTop(label, project.Row(word) * top);
                strip.Children.Add(label);
            }
        }
        void Stop()
        {
            action?.Cancel();
            playing = false;
            liveStart = 0;
            picture.Pause();
        }
        void FinishPlayback()
        {
            if (!playing) return;
            if (!suppressLoop && repeat.IsChecked == true && !running) { Seek(fromUs); picture.Play(); }
            else { playing = false; picture.Pause(); }
        }
        void CleanupPreview()
        {
            if (previewPath == null) return;
            try { File.Delete(previewPath); } catch { }
            previewPath = null;
        }
        void Play(long start, long length, bool mix, bool preroll = true)
        {
            fromUs = Math.Max(0, start - (preroll ? pre.SelectedIndex * 1000000L : 0));
            untilUs = Math.Min(project.durationUs, start + length);
            pendingUs = fromUs;
            suppressLoop = false;
            if (mix || preview)
            {
                loaded = false;
                picture.Close();
                if (!mix) CleanupPreview();
                picture.Source = new Uri(mix ? previewPath : owner.video);
            }
            preview = mix;
            playing = true;
            Seek(fromUs);
            picture.Play();
        }
        void SetBusy(bool value)
        {
            running = value;
            right.IsEnabled = channels.IsEnabled = playback.IsEnabled = !value;
            record.IsEnabled = !value && devices.Items.Count > 0;
            if (value) action = new CancellationTokenSource();
            else { action.Dispose(); action = null; }
        }

        async Task Inputs()
        {
            Status(L("Recherche des micros…", "Looking for microphones…"));
            try
            {
                var si = new ProcessStartInfo(owner.FF) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
                foreach (var a in new[] { "-hide_banner", "-list_devices", "true", "-f", "dshow", "-i", "dummy" })
                    si.ArgumentList.Add(a);
                using var proc = Process.Start(si);
                var data = await proc.StandardError.ReadToEndAsync();
                await proc.WaitForExitAsync();
                if (closed) return;
                devices.ItemsSource = Regex.Matches(data, "\"([^\"]+)\" \\(audio\\)").Select(m => m.Groups[1].Value).ToArray();
                devices.SelectedIndex = 0;
                record.IsEnabled = devices.Items.Count > 0 && !running;
                Status(devices.Items.Count > 0 ? L("Prêt · Casque conseillé", "Ready · Headphones recommended") : L("Aucun micro détecté · Import WAV disponible", "No microphone · WAV import available"));
            }
            catch (Exception ex) { Status(ex.Message); }
        }
        bool PickFolder()
        {
            var pick = new OpenFolderDialog();
            if (pick.ShowDialog(room) != true) return false;
            owner.takeFolder = pick.FolderName;
            Status(owner.takeFolder);
            return true;
        }
        async void Capture(bool calibration)
        {
            if (running || devices.SelectedItem == null) return;
            if (calibration && MessageBox.Show(room, L("Trois bips vont être joués. À volume modéré, placez le micro près du haut-parleur dans une pièce calme. Utiliser cette estimation du retard aller-retour ?",
                "Three beeps will play. Use moderate volume and put the mic near a speaker in a quiet room. Estimate round-trip latency?"),
                "OpenDub", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            if (!calibration && !Directory.Exists(owner.takeFolder) && !PickFolder()) return;
            if (!int.TryParse(delay.Text, out int ms) || ms is < -500 or > 1000)
            {
                Status(L("Retard entre −500 et 1000 ms.", "Latency must be −500 to 1000 ms."));
                return;
            }
            owner.captureDelayMs = ms;
            Stop();
            SetBusy(true);
            owner.StudioCapturing = true;
            var token = action.Token;
            string folder = calibration ? owner.temp : owner.takeFolder;
            string stem = Path.Combine(folder, "Take-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..8]);
            string raw = stem + "-raw.wav";
            try
            {
                long start = Start, length = Math.Min(project.durationUs - start, Duration);
                if (length < 10000) throw new InvalidDataException(L("Sélection trop courte.", "Selection too short."));
                if (!calibration && project.takes.Count >= Project.MaxTakes) throw new InvalidOperationException(L("Limite de prises atteinte.", "Take limit reached."));
                picture.Volume = 0;
                Status(L("Ouverture du micro…", "Opening microphone…"));
                mic = new MicSession(owner.FF, devices.Text, raw);
                await mic.Warmup().WaitAsync(token);
                if (calibration)
                {
                    Status(L("Mesure du retard…", "Estimating latency…"));
                    int? offset = await mic.Calibrate(token);
                    await mic.Stop();
                    if (offset.HasValue)
                    {
                        owner.captureDelayMs = offset.Value;
                        delay.Text = offset.ToString();
                        Status(L("Estimation aller-retour · ", "Round-trip estimate · ") + offset + " ms");
                    }
                    else Status(L("Mesure non concluante. Réglez le retard manuellement.", "No reliable result. Set latency manually."));
                    return;
                }
                int lead = pre.SelectedIndex;
                long begin = Math.Max(0, start - lead * 1000000L);
                if (preview)
                {
                    picture.Close(); CleanupPreview(); preview = false; loaded = false;
                    picture.Source = new Uri(owner.video);
                    picture.Play(); picture.Pause();
                }
                Seek(begin);
                for (int i = 0; i < 150 && !loaded; i++) await Task.Delay(20, token);
                if (!loaded) throw new IOException(L("Vidéo non chargée.", "Video unavailable."));
                await Task.Delay(140, token);
                long silentLead = lead * 1000000L - (start - begin);
                var wait = Stopwatch.StartNew();
                while (wait.Elapsed.TotalMilliseconds < silentLead / 1000d)
                {
                    Status(L("Départ dans ", "Starting in ") + Math.Ceiling(silentLead / 1e6 - wait.Elapsed.TotalSeconds));
                    await Task.Delay(50, token);
                }
                token.ThrowIfCancellationRequested();
                suppressLoop = true;
                untilUs = start + length;
                fromUs = begin;
                playing = true;
                picture.Play();
                long first = -1;
                wait.Restart();
                while (playing && !token.IsCancellationRequested)
                {
                    if (mic.Ended) { await mic.Stop(); throw new IOException(L("Micro déconnecté", "Microphone disconnected")); }
                    long now = Position;
                    if (now > begin && first < 0) first = mic.PositionUs - (now - begin);
                    if (first < 0 && wait.ElapsedMilliseconds > 3000 || wait.ElapsedMilliseconds > (untilUs - begin) / 1000 + 3000)
                        throw new IOException(L("Lecture interrompue · Le brut reste dans votre dossier.", "Playback stalled · The raw take remains in your folder."));
                    Status(now < start ? L("Départ dans ", "Starting in ") + Math.Ceiling((start - now) / 1e6) :
                        L("● Enregistrement  ", "● Recording  ") + $"{(now - start) / 1e6:0.0}s");
                    await Task.Delay(20);
                }
                picture.Pause();
                if (first < 0) throw new OperationCanceledException();
                await Task.Delay(Math.Max(100, ms + 100));
                await mic.Stop();
                long skip = first + start - begin + ms * 1000L;
                string file = stem + ".wav";
                if (token.IsCancellationRequested) length = Math.Min(length, Position - start);
                if (length < 10000) throw new OperationCanceledException();
                await Task.Run(() => MicSession.Trim(raw, file, skip, length));
                var item = project.Attach(file, start, Speaker, Line?.id);
                bool firstTake = !project.takes.Any(t => t.chosen && t.cueId == item.cueId && t.speaker == item.speaker &&
                                                   (item.cueId != null || t.startUs == start));
                if (firstTake) project.PickTake(item.id);
                Changed(item.id);
                File.WriteAllText(stem + ".json", JsonSerializer.Serialize(new
                {
                    project.projectId, project.revision, startUs = start, word = Line?.id,
                    speaker = Speaker, takeId = item.id, originalLine = Line?.text, inputLatencyMs = ms
                }));
                if (profile.SelectedIndex > 0 && !token.IsCancellationRequested)
                {
                    var path = stem + "-mix.wav";
                    var fx = new ProcessStartInfo(owner.FF) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
                    var filter = profile.SelectedIndex == 1 ? "highpass=f=75,equalizer=f=3200:t=q:w=1:g=2,alimiter=limit=0.92:level=0:latency=1" :
                        "highpass=f=85,afftdn=nf=-28:tn=1,agate=threshold=0.012:ratio=2,acompressor=threshold=0.13:ratio=3,alimiter=limit=0.92:level=0:latency=1";
                    foreach (var arg in new[] { "-v", "error", "-n", "-i", file, "-af", filter, "-c:a", "pcm_s24le", path }) fx.ArgumentList.Add(arg);
                    using var proc = Process.Start(fx);
                    using var cancel = token.Register(() => { try { proc.Kill(true); } catch { } });
                    var err = await proc.StandardError.ReadToEndAsync();
                    await proc.WaitForExitAsync();
                    if (proc.ExitCode != 0) throw new IOException(err);
                    var processed = project.Attach(path, start, Speaker, Line?.id);
                    if (firstTake) project.PickTake(processed.id);
                    Changed(processed.id);
                }
                Status(L("Prise ajoutée · Brut conservé.", "Take added · Raw recording retained."));
            }
            catch (OperationCanceledException) { Status(L("Prise interrompue", "Recording interrupted")); }
            catch (Exception e) { Status(e.Message); }
            finally
            {
                picture.Pause(); picture.Volume = 1; playing = false;
                mic?.Dispose(); mic = null; SetBusy(false);
                owner.StudioCapturing = false;
                if (calibration) try { File.Delete(raw); } catch { }
            }
        }

        void Import()
        {
            var pick = new OpenFileDialog { Filter = "WAV|*.wav" };
            if (pick.ShowDialog(room) != true) return;
            var sidecar = Path.ChangeExtension(pick.FileName, "json");
            long us = Start;
            var speaker = Speaker;
            var id = Line?.id;
            if (File.Exists(sidecar))
            {
                if (new FileInfo(sidecar).Length > 64000) throw new InvalidDataException();
                using var doc = JsonDocument.Parse(File.ReadAllText(sidecar));
                var data = doc.RootElement;
                if (data.GetProperty("projectId").GetString() != project.projectId)
                    throw new InvalidDataException(L("Autre projet.", "Different project."));
                us = data.GetProperty("startUs").GetInt64();
                speaker = data.GetProperty("speaker").GetString() ?? speaker;
                id = data.GetProperty("word").GetString();
                if (data.GetProperty("revision").GetInt32() != project.revision)
                {
                    var line = lines.FirstOrDefault(l => l.speaker == speaker && l.words.Any(w => w.id == id));
                    if (line == null) throw new InvalidDataException(L("Réplique non retrouvée.", "Unmatched line."));
                    if (line.inUs != us && MessageBox.Show(room, $"{line.text}\n{us / 1e6:0.000}s → {line.inUs / 1e6:0.000}s\n" +
                        L("Recaler cette prise ?", "Retiming this take. Continue?"), "OpenDub", MessageBoxButton.YesNo, MessageBoxImage.Question,
                        MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    id = line.id;
                    us = line.inUs;
                }
            }
            var take = project.Attach(pick.FileName, us, speaker, id);
            if (!project.takes.Any(t => t.chosen && t.speaker == speaker && t.cueId == id && (id != null || t.startUs == us)))
                project.PickTake(take.id);
            role.SelectedIndex = project.speakers.Keys.ToList().IndexOf(speaker);
            Changed(take.id);
            Status(L("Prise ajoutée.", "Take added."));
        }
        void Detach()
        {
            if (Current is not Take item || MessageBox.Show(room, L("Retirer cette prise ? Le WAV externe sera conservé.", "Detach take? The external WAV is kept."),
                "OpenDub", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            project.takes.Remove(item);
            Changed();
        }

        List<Take> MixSet()
        {
            var result = project.takes.Where(t => t.chosen && !muted.Contains(t.speaker) && (solo == null || t.speaker == solo)).ToList();
            if (result.Count == 0) throw new InvalidOperationException(L("Retenez une prise avec ★ et vérifiez les pistes muettes.", "Choose a take with ★ and check muted tracks."));
            return result;
        }
        void Compare()
        {
            if (Current is not Take item) return;
            var versions = project.takes.Where(t => t.speaker == item.speaker && t.cueId == item.cueId &&
                (t.cueId != null || Math.Abs(t.startUs - item.startUs) < 500000)).ToList();
            if (versions.Count < 2) { Status(L("Deux prises de la même réplique sont nécessaires.", "Record a second take for this line.")); return; }
            var next = compareId == item.id ? versions.First(t => t.id != item.id) : item;
            compareId = next.id;
            Preview([next], true);
        }
        string Bed => useBed.IsChecked == true ? owner.bedPath : null;
        async void Preview(List<Take> items, bool single)
        {
            if (running) return;
            Stop();
            SetBusy(true);
            try
            {
                if (preview) { picture.Close(); CleanupPreview(); preview = loaded = false; }
                previewPath = Path.Combine(owner.temp, $"mix-{Guid.NewGuid():N}.mp4");
                var token = action.Token;
                string bed = Bed;
                Status(L("Préparation du mix…", "Preparing mix…"));
                await Task.Run(() => project.Mix(owner.video, bed, items, previewPath, token,
                    x => room.Dispatcher.InvokeAsync(() => Status($"{x:P0}"))));
                token.ThrowIfCancellationRequested();
                var first = items.Min(t => t.startUs);
                var end = items.Max(t => t.startUs + (t.durationUs > 0 ? t.durationUs : 5000000L));
                Status(single ? items[0].label : L("Mix · prises retenues", "Mix · selected takes"));
                Play(first, end - first + 300000, true);
            }
            catch (Exception e) { Status(e.Message); Play(Start, 1000000, false); Stop(); }
            finally { SetBusy(false); }
        }
        void Export()
        {
            var selected = MixSet();
            var dialog = new SaveFileDialog { Filter = "MP4|*.mp4" };
            if (dialog.ShowDialog(room) != true) return;
            if (File.Exists(dialog.FileName)) throw new IOException(L("Choisissez un nouveau nom.", "Choose a new file."));
            var bed = Bed;
            room.Close();
            owner.Dub(selected, dialog.FileName, bed);
        }
    }

    async void Dub(List<Take> takes, string dest, string backing)
    {
        Begin();
        try
        {
            var token = operation.Token;
            await Task.Run(() => p.Mix(video, backing, takes, dest, token, x => Dispatcher.InvokeAsync(() => Report(x))));
            MessageBox.Show(dest, "OpenDub");
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { MessageBox.Show(e.Message, "OpenDub"); }
        finally { Finish(); }
    }
}
