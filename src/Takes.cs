using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;
using System.Text.RegularExpressions;
partial class Studio
{
    void Takes()
    {
        if (p == null || busy)
            return;
        Pause();
        try
        {
            var panel = new StackPanel { Margin = new(20) };
            var window = new Window { Owner = this, Title = L("Prises locales", "Local takes"), Width = 560, SizeToContent = SizeToContent.Height, Content = panel, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = B("201F1D"), Foreground = Brushes.White };
            var devices = Choice(490);
            var profile = Choice(490, L("Brut", "Raw"), L("Voix claire • filtre et limiteur", "Clear voice • filter and limiter"), L("Pièce bruyante • réduction et compression", "Noisy room • reduction and compression"));
            var info = new TextBlock { Text = L("Recherche des entrées…", "Looking for inputs…"), TextWrapping = TextWrapping.Wrap, Margin = new(6) };
            panel.Children.Add(info);
            panel.Children.Add(devices);
            panel.Children.Add(profile);
            var source = selected;
            var start = Math.Min(p.durationUs - 1, source?.inUs ?? media.Position.Ticks / 10);
            var duration = new TextBox { Text = Math.Clamp((int)Math.Ceiling(((source?.outUs ?? start + 10000000) - start) / 1e6), 1, 600).ToString(), Width = 64, Padding = new(4) };
            var row = new WrapPanel { Margin = new(4) };
            row.Children.Add(new TextBlock { Text = L("Durée en secondes   ", "Seconds   "), VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(duration);
            var lead = new CheckBox { Content = L("Décompte de 3 s", "3 s countdown"), IsChecked = true, Margin = new(12, 4, 0, 4) };
            row.Children.Add(lead);
            panel.Children.Add(row);
            var position = Caption(L("Départ", "Start") + $"   {start / 1e6:0.000} s      " + source?.text, 14, "ECC489");
            position.TextTrimming = TextTrimming.CharacterEllipsis;
            panel.Children.Add(position);
            var clips = new ListBox { Background = B("181715"), BorderBrush = B("514F48"), Foreground = B("F6F1EA"), SelectionMode = SelectionMode.Extended, Height = 135, Margin = new(4) };
            panel.Children.Add(clips);
            var note = Caption(L("Ctrl + clic pour mixer plusieurs prises. Choisir le brut ou sa variante. Le mix utilise la piste atténuée si disponible, sinon les prises seules.", "Ctrl + click for multiple takes. Choose raw or processed. Mix uses reduced audio if available, otherwise takes only."));
            note.TextWrapping = TextWrapping.Wrap;
            panel.Children.Add(note);
            void ShowClip(Take clip)
            {
                clips.SelectedIndex = clips.Items.Add(new ListBoxItem { Content = $"{clip.startUs / 1e6:0.000} s   {p.speakers[clip.speaker]}   {clip.label}", Tag = clip.LocalFile, ToolTip = clip.LocalFile });
            }
            foreach (var clip in p.takes)
                ShowClip(clip);
            void Attach(string file, long us, string role, string word)
            {
                var item = p.Attach(file, us, role, word);
                renamed = true;
                review?.Invalidate();
                ShowClip(item);
            }
            var commands = new WrapPanel();
            panel.Children.Add(commands);
            Dark(window);
            var player = new MediaPlayer();
            Process capture = null;
            bool recording = false;
            CancellationTokenSource countdown = null;
            void End()
            {
                countdown?.Cancel();
                if (capture != null && !capture.HasExited)
                {
                    capture.StandardInput.WriteLine("q");
                    capture.StandardInput.Flush();
                }
            }
            var take = new Button { Content = L("● Enregistrer…", "● Record…"), Padding = new(14, 7, 14, 7), Margin = new(3), IsEnabled = false };
            commands.Children.Add(take);
            Btn(commands, "■ Stop", () => { End(); player.Close(); });
            Btn(commands, L("Écouter", "Listen"), () => { if (!recording && clips.SelectedItem is ListBoxItem item) { player.Open(new Uri((string)item.Tag)); player.Play(); } });
            Btn(commands, L("Importer WAV", "Import WAV"), () =>
            {
                if (recording)
                    return;
                var pick = new OpenFileDialog { Filter = "WAV|*.wav" };
                if (pick.ShowDialog(window) != true)
                    return;
                var metadata = Path.ChangeExtension(pick.FileName, "json");
                var us = start;
                var role = source?.speaker ?? p.speakers.Keys.First();
                var id = source?.id;
                if (File.Exists(metadata))
                {
                    if (new FileInfo(metadata).Length > 64000)
                        throw new InvalidDataException();
                    using var doc = JsonDocument.Parse(File.ReadAllText(metadata));
                    var root = doc.RootElement;
                    if (root.GetProperty("projectId").GetString() != p.projectId || root.GetProperty("revision").GetInt32() != p.revision)
                        throw new InvalidDataException(L("Projet ou révision incompatible.", "Project or revision mismatch."));
                    us = root.GetProperty("startUs").GetInt64();
                    role = root.GetProperty("speaker").GetString() ?? role;
                    id = root.GetProperty("word").GetString();
                }
                Attach(pick.FileName, us, role, id);
                info.Text = L("Prise ajoutée au projet.", "Take added to project.");
            });
            void Offset(long delta)
            {
                if (recording || clips.SelectedItem is not ListBoxItem item)
                    return;
                var index = p.takes.FindIndex(t => t.LocalFile == (string)item.Tag);
                if (index < 0)
                    return;
                var old = p.takes[index];
                var next = old with
                {
                    startUs = Math.Clamp(old.startUs + delta, 0, p.durationUs - 1)
                };
                p.takes[index] = next;
                item.Content = $"{next.startUs / 1e6:0.000} s   {p.speakers[next.speaker]}   {next.label}";
                renamed = true;
                review?.Invalidate();
            }
            var moves = new WrapPanel();
            moves.Children.Add(Caption(L("Décaler la prise", "Shift take")));
            Btn(moves, "− 10 ms", () => Offset(-10000));
            Btn(moves, "+ 10 ms", () => Offset(10000));
            Btn(moves, L("Retirer du projet", "Detach"), () =>
            {
                if (recording || clips.SelectedItem is not ListBoxItem item)
                    return;
                if (MessageBox.Show(window, L("Retirer cette prise du projet ? Le WAV externe sera conservé.", "Detach this take from the project? External WAV files are kept."), "OpenDub", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                    return;
                player.Close();
                p.takes.RemoveAll(t => t.LocalFile == (string)item.Tag);
                clips.Items.Remove(item);
                renamed = true;
                review?.Invalidate();
            });
            panel.Children.Add(moves);
            Btn(panel, L("Exporter la vidéo doublée…", "Export dubbed video…"), () =>
            {
                if (recording || clips.SelectedItems.Count == 0)
                    return;
                var selectedTakes = clips.SelectedItems.Cast<ListBoxItem>().Select(item => p.takes.Single(t => t.LocalFile == (string)item.Tag)).ToList();
                var dialog = new SaveFileDialog { Filter = "MP4|*.mp4" };
                if (dialog.ShowDialog(window) != true)
                    return;
                if (File.Exists(dialog.FileName))
                {
                    info.Text = L("Choisissez un nouveau nom.", "Choose a new name.");
                    return;
                }
                player.Close();
                window.Close();
                Dub(selectedTakes, dialog.FileName);
            }, true);
            window.Closing += (_, e) => { if (recording) { e.Cancel = true; End(); } else player.Close(); };
            window.Loaded += async (_, _) =>
            {
                try
                {
                    var si = new ProcessStartInfo(FF) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
                    foreach (var a in new[] { "-hide_banner", "-list_devices", "true", "-f", "dshow", "-i", "dummy" })
                        si.ArgumentList.Add(a);
                    using var proc = Process.Start(si);
                    var data = await proc.StandardError.ReadToEndAsync();
                    await proc.WaitForExitAsync();
                    devices.ItemsSource = Regex.Matches(data, "\"([^\"]+)\" \\(audio\\)").Select(m => m.Groups[1].Value).ToArray();
                    devices.SelectedIndex = 0;
                    take.IsEnabled = devices.Items.Count > 0;
                    info.Text = take.IsEnabled ? L("Choisissez le micro, puis le dossier des WAV. Chaque prise conserve le brut.", "Choose a microphone and WAV folder. Each take keeps the raw file.") : L("Aucun micro DirectShow disponible.", "No DirectShow microphone available.");
                }
                catch (Exception e) { info.Text = e.Message; }
            };
            take.Click += async (_, _) =>
            {
                if (!int.TryParse(duration.Text, out int seconds) || seconds is < 1 or > 600)
                {
                    info.Text = L("Durée de 1 à 600 secondes.", "Use 1 to 600 seconds.");
                    return;
                }
                var picker = new OpenFolderDialog();
                if (picker.ShowDialog(window) != true)
                    return;
                var name = Path.Combine(picker.FolderName, "Take-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..6]);
                string raw = name + ".wav";
                int preset = profile.SelectedIndex;
                void Add(string file) => Attach(file, start, source?.speaker ?? p.speakers.Keys.First(), source?.id);
                try
                {
                    player.Close();
                    recording = true;
                    take.IsEnabled = false;
                    devices.IsEnabled = profile.IsEnabled = lead.IsEnabled = duration.IsEnabled = false;
                    countdown = new();
                    if (lead.IsChecked == true)
                    {
                        for (int i = 3; i > 0; i--)
                        {
                            info.Text = L("Départ dans ", "Starting in ") + i;
                            await Task.Delay(1000, countdown.Token);
                        }
                    }
                    countdown.Token.ThrowIfCancellationRequested();
                    info.Text = L("● Enregistrement en cours…", "● Recording…");
                    var si = new ProcessStartInfo(FF) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardInput = true };
                    foreach (var a in new[] { "-v", "error", "-n", "-f", "dshow", "-i", "audio=" + devices.Text, "-t", seconds.ToString(CultureInfo.InvariantCulture), "-ar", "48000", "-ac", "1", "-c:a", "pcm_s24le", raw })
                        si.ArgumentList.Add(a);
                    capture = Process.Start(si);
                    var error = await capture.StandardError.ReadToEndAsync();
                    await capture.WaitForExitAsync();
                    if (capture.ExitCode != 0 || new FileInfo(raw).Length < 100)
                        throw new IOException(error);
                    Add(raw);
                    File.WriteAllText(name + ".json", JsonSerializer.Serialize(new
                    {
                        p.projectId,
                        p.revision,
                        startUs = start,
                        word = source?.id,
                        speaker = source?.speaker,
                        preset
                    }));
                    if (preset > 0)
                    {
                        string clean = name + "-mix.wav";
                        si.ArgumentList.Clear();
                        var filter = preset == 1 ? "highpass=f=75,equalizer=f=3200:t=q:w=1:g=2,alimiter=limit=0.92:level=0" : "highpass=f=85,afftdn=nf=-28,agate=threshold=0.012:ratio=2,acompressor=threshold=0.13:ratio=3,alimiter=limit=0.92:level=0";
                        foreach (var a in new[] { "-v", "error", "-n", "-i", raw, "-af", filter, "-c:a", "pcm_s24le", clean })
                            si.ArgumentList.Add(a);
                        using var fx = Process.Start(si);
                        error = await fx.StandardError.ReadToEndAsync();
                        await fx.WaitForExitAsync();
                        if (fx.ExitCode != 0)
                            throw new IOException(error);
                        Add(clean);
                    }
                    info.Text = raw;
                }
                catch (OperationCanceledException) { info.Text = L("Prise annulée.", "Cancelled."); }
                catch (Exception e) { info.Text = e.Message; }
                finally { devices.IsEnabled = profile.IsEnabled = lead.IsEnabled = duration.IsEnabled = true; countdown?.Dispose(); countdown = null; capture?.Dispose(); capture = null; recording = false; take.IsEnabled = true; }
            };
            Limit(window, panel);
            window.ShowDialog();
        }
        catch (Exception e) { MessageBox.Show(e.Message); }
    }
    async void Dub(List<Take> takes, string dest)
    {
        Begin();
        try
        {
            var token = operation.Token;
            await Task.Run(() => p.Mix(video, bedPath, takes, dest, token, x => Dispatcher.InvokeAsync(() => Report(x))));
            MessageBox.Show(dest, "OpenDub");
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { MessageBox.Show(e.Message, "OpenDub"); }
        finally { Finish(); }
    }
}
