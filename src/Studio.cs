using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Microsoft.Win32;
using System.IO;
using System.Windows.Threading;
using System.Globalization;
partial class Studio : Window
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (File.Exists(Path.Combine(Data, "language.txt")))
            fr = File.ReadAllText(Path.Combine(Data, "language.txt")).Trim() == "FR";
        if (args.Contains("--en"))
            fr = false;
        if (args.Contains("--fr"))
            fr = true;
        var app = new Application();
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/OpenDub;component/Theme.xaml", UriKind.Relative) });
        app.Run(new Studio());
    }
    static Brush B(string hex) => new BrushConverter().ConvertFromString("#" + hex) as Brush;
    static bool fr = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr";
    static string L(string a, string b) => fr ? a : b;
    string temp = Directory.CreateTempSubdirectory("OpenDub").FullName, video;
    Project p;
    MediaElement media = new() { ScrubbingEnabled = true, LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Close };
    Canvas band = new() { Width = 1920, Height = 270, Background = B("FFF9EF"), ClipToBounds = true };

    TextBlock time = new() { Margin = new(8) };
    ListBox list = new() { Width = 310, Background = B("202934"), Foreground = Brushes.White, BorderThickness = new(0) };
    TextBox edit = new() { Width = 210, Padding = new(6) };
    ComboBox roles = new() { Width = 95 };
    CheckBox delay = new() { Content = "+ 3 s", Foreground = Brushes.White, Margin = new(10) };
    Stack<Project> undo = new(), redo = new();
    Project Snapshot() => p with { words = [.. p.words], speakers = new(p.speakers), actors = new(p.actors), lineStates = new(p.lineStates), lineBreaks = new(p.lineBreaks), takes = [.. p.takes] };
    void History(Stack<Project> from, Stack<Project> to)
    {
        if (!from.TryPop(out var previous))
            return;
        to.Push(Snapshot());
        p = previous with
        {
            takes = p.takes,
            speakers = previous.speakers.Concat(p.speakers.Where(pair => !previous.speakers.ContainsKey(pair.Key) && p.takes.Any(t=>t.speaker == pair.Key))).ToDictionary()
        };
        Refresh();
    }
    bool play, opening, busy, renamed, shortView;
    Word selected => list.SelectedItem as Word;
    void Safe(Action a)
    {
        try
        {
            a();
        }
        catch (Exception e) { MessageBox.Show(e.Message, "OpenDub"); }
    }
    Studio()
    {
        Dark(this);
        Title = "OpenDub";
        MinWidth = 744;
        MinHeight = 414;
        Width = Math.Min(1390, SystemParameters.WorkArea.Width * .92);
        Height = Math.Min(890, SystemParameters.WorkArea.Height * .91);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowState = WindowState.Maximized;
        FontFamily = new FontFamily("Segoe UI");
        Background = B("11110F");
        Foreground = Brushes.White;
        FontSize = 14;
        var root = editor;
        var host = new DockPanel();
        Content = host;
        DockPanel.SetDock(workbar, Dock.Bottom);
        host.Children.Add(workbar);
        host.Children.Add(pages);
        pages.Children.Add(editor);
        SetupTransport();
        void Add(UIElement el, Dock d)
        {
            DockPanel.SetDock(el, d);
            root.Children.Add(el);
        }
        var header = Header();
        Add(header, Dock.Top);
        var side = Sidebar();
        var controls = new DockPanel { Background = B("242320"), Height = 57 };
        bool cinema = false;
        WindowState prior = WindowState.Normal;
        void Cinema()
        {
            if (busy)
                return;
            cinema = !cinema;
            foreach (var item in new FrameworkElement[] { header, side, controls, wave })
                item.Visibility = cinema ? Visibility.Collapsed : Visibility.Visible;
            if (cinema)
            {
                prior = WindowState;
                WindowState = WindowState.Normal;
                WindowStyle = WindowStyle.None;
                ResizeMode = ResizeMode.NoResize;
                WindowState = WindowState.Maximized;
                Focus();
            }
            else
            {
                WindowState = WindowState.Normal;
                WindowStyle = WindowStyle.SingleBorderWindow;
                ResizeMode = ResizeMode.CanResize;
                WindowState = prior;
            }
        }

        AllowDrop = true;
        Drop += (_, e) => { if (!busy && !studioOpen && !cinema && e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length == 1) Safe(() => Import(files[0])); };
        PreviewKeyDown += (_, e) =>
        {
            if (busy || atHome || studioOpen || !IsEnabled || OwnedWindows.Count > 0)
                return;
            if (e.Key == System.Windows.Input.Key.F11 || cinema && e.Key == System.Windows.Input.Key.Escape)
            {
                Cinema();
                e.Handled = true;
                return;
            }
            if (cinema)
            {
                if (e.Key == System.Windows.Input.Key.Space)
                    Toggle();
                if (e.Key == System.Windows.Input.Key.Left)
                    Jump(media.Position.TotalSeconds - 5);
                if (e.Key == System.Windows.Input.Key.Right)
                    Jump(media.Position.TotalSeconds + 5);
                e.Handled = true;
                return;
            }
            if (e.Key == System.Windows.Input.Key.S && System.Windows.Input.Keyboard.Modifiers == (System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Shift))
            {
                e.Handled = true;
                Output(false, false, true);
                return;
            }
            if (System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control)
            {
                if (e.Key == System.Windows.Input.Key.S)
                {
                    Output(false);
                    e.Handled = true;
                    return;
                }
                if (e.OriginalSource is not TextBox && e.Key is System.Windows.Input.Key.Z or System.Windows.Input.Key.Y)
                {
                    if (e.Key == System.Windows.Input.Key.Z)
                        History(undo, redo);
                    else
                        History(redo, undo);
                    e.Handled = true;
                    return;
                }
            }
            if (e.Key == System.Windows.Input.Key.Space && e.OriginalSource is not (TextBox or ComboBox))
            {
                Toggle();
                e.Handled = true;
            }
        };

        Add(side, Dock.Right);
        var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new(13, 0, 0, 0) };
        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 12, 0) };
        DockPanel.SetDock(right, Dock.Right);
        controls.Children.Add(right);
        controls.Children.Add(left);
        time.FontFamily = new FontFamily("Consolas");
        time.FontSize = 16;
        time.Foreground = B("E9C188");
        time.VerticalAlignment = VerticalAlignment.Center;
        left.Children.Add(time);
        Divider(left);
        ToolButton(left, "\uE76B", L("Image précédente", "Previous frame"), () => { Pause(); Jump(media.Position.TotalSeconds - 1d / Fps); });
        transport.FontFamily = new FontFamily("Segoe MDL2 Assets");
        transport.FontSize = 17;
        transport.Content = "\uE768";
        transport.Click += (_, _) => Toggle();
        transport.ToolTip = L("Lecture • Espace", "Play • Space");
        left.Children.Add(transport);
        ToolButton(left, "\uE76C", L("Image suivante", "Next frame"), () => { Pause(); Jump(media.Position.TotalSeconds + 1d / Fps); });
        left.Children.Add(loop);
        speed.Width = 78;
        ToolButton(right, "\uE771", L("Réglages de bande", "Band settings"), EditStyle);
        right.Children.Add(speed);
        right.Children.Add(reduced);
        ToolButton(right, "\uE740", L("Plein écran", "Full screen") + "   F11", Cinema);
        var expand = right.Children[right.Children.Count - 1];
        Add(controls, Dock.Bottom);
        root.SizeChanged += (_, _) =>
        {
            shortView = root.ActualHeight < 695;
            wave.Height = head.Height = shortView ? 101 : 145;
            controls.Height = shortView ? 43 : 57;
            bool tight = root.ActualWidth < 960;
            expand.Visibility = tight ? Visibility.Collapsed : Visibility.Visible;
            left.Margin = new(tight ? 2 : 13, 0, 0, 0);
            right.Margin = new(0, 0, tight ? 2 : 12, 0);
            time.FontSize = tight ? 12 : 16;
            time.Margin = new(tight ? 2 : 8);
            loop.Margin = reduced.Margin = new(tight ? 2 : 8);
            loop.FontSize = reduced.FontSize = tight ? 12 : 14;
            speed.Width = tight ? 58 : 78;
            foreach (var item in left.Children.OfType<Button>().Concat(right.Children.OfType<Button>()))
            {
                item.Padding = new(tight ? 3 : 9, 5, tight ? 3 : 9, 5);
                item.FontSize = tight ? 14 : 16;
            }
        };

        Add(wave, Dock.Bottom);
        var frame = new Canvas { Width = 1920, Height = 1080, Background = Brushes.Black };
        media.Width = 1440;
        media.Height = 810;
        media.Stretch = Stretch.Uniform;
        Canvas.SetLeft(media, 240);
        Canvas.SetTop(band, 810);
        frame.Children.Add(media);
        frame.Children.Add(band);
        var view = new Viewbox { Child = frame, Stretch = Stretch.Uniform };
        view.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) Cinema(); };
        root.Children.Add(view);
        list.ItemTemplate = (DataTemplate)System.Windows.Markup.XamlReader.Parse("""
 <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
 <Border Padding="8,7" BorderThickness="0,0,0,1" BorderBrush="#34332F">
 <Grid><Grid.ColumnDefinitions><ColumnDefinition Width="93"/><ColumnDefinition Width="56"/><ColumnDefinition Width="*"/></Grid.ColumnDefinitions><TextBlock Text="{Binding Clock}" FontSize="12" FontFamily="Consolas" VerticalAlignment="Center" Foreground="#BCB6AA"/>
 <TextBlock Text="{Binding Badge}" TextTrimming="CharacterEllipsis" Foreground="#EAC289" Grid.Column="1" VerticalAlignment="Center" FontWeight="SemiBold"/>
 <TextBlock Text="{Binding text}" FontSize="14" Grid.Column="2" TextTrimming="CharacterEllipsis" ToolTip="{Binding text}"/></Grid></Border></DataTemplate>
 """);
        list.SelectionChanged += (_, _) => { if (selected is Word w) { inspector.Text = (w.locked ? L("Verrouillé   ", "Locked   ") : "") + w.Clock + "    →    " + TimeSpan.FromTicks(w.outUs * 10).ToString(@"hh\:mm\:ss\.fff"); edit.Text = w.text; roles.SelectedValue = w.speaker; } };
        list.MouseDoubleClick += (_, _) => { if (selected is Word w) Jump(w.inUs / 1e6); };

        media.MediaOpened += (_, _) => { if (opening && !media.NaturalDuration.HasTimeSpan) return; if (opening) { p = Project.New(media.NaturalDuration.TimeSpan.Ticks / 10); opening = false; Refresh(); LoadWave(); CompletePreparation(); } media.Pause(); media.Position = TimeSpan.Zero; };
        media.MediaEnded += (_, _) => { if (play && loop.IsChecked == true && selected != null) { Pause(); Toggle(); } else { Pause(); Jump(0); } };
        media.MediaFailed += (_, e) => MessageBox.Show(e.ErrorException.Message + " / H.264 + AAC");
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(17) };
        timer.Tick += (_, _) => Tick();
        timer.Start();
        StartRecovery();
        ShowProjects();
        Loaded += (_, _) =>
        {
            if (Environment.GetCommandLineArgs().Skip(1).FirstOrDefault(File.Exists) is string file)
                Safe(() => Import(Path.GetFullPath(file)));
        };
        Closing += (_, e) => { if (busy || StudioCapturing || studioOpen || !Confirm()) e.Cancel = true; };
        Closed += (_, _) => { Revoke(); timer.Stop(); waveform?.Cancel(); monitor.Close(); media.Close(); try { Directory.Delete(temp, true); } catch { } };
    }
    bool Confirm() => (!renamed && undo.Count == 0) || MessageBox.Show(L("Ignorer les modifications ?", "Discard changes?"), "OpenDub", MessageBoxButton.YesNo) == MessageBoxResult.Yes;
    void Import(string path)
    {
        if (busy || studioOpen) return;
        if (Path.GetExtension(path).ToLowerInvariant() is ".odub" or ".bak")
            Open(path);
        else
            Job("convert", path);
    }
    void Edge(bool first)
    {
        if (selected is not Word w || w.locked)
            return;
        var t = media.Position.Ticks / 10;
        var n = first ? w with
        {
            inUs = t
        } : w with
        {
            outUs = t
        };
        if (n.outUs <= n.inUs || n.outUs > p.durationUs)
            return;
        Remember();
        p.words[p.words.IndexOf(w)] = n;
        Refresh();
        list.SelectedItem = n;
    }
    async void Open(string file, string display = null, Preparation plan = null)
    {
        try
        {
            if (studioOpen || !Confirm())
                return;
            bool pack = Path.GetExtension(file).ToLowerInvariant() is ".odub" or ".bak";
            var path = pack ? Path.Combine(temp, Guid.NewGuid() + ".mp4") : file;
            string restored = null;
            Project next = null;
            if (pack)
            {
                Begin();
                try
                {
                    var cancel = operation.Token;
                    next = await Task.Run(() => Project.Load(file, path, out restored, cancel, x => Dispatcher.InvokeAsync(() => Report(x))));
                }
                finally { Finish(); }
            }
            bool recovering = IsDraft(file);
            ForgetSnapshot();
            projectPath = pack && !recovering && !file.EndsWith(".bak", StringComparison.OrdinalIgnoreCase)
                && !new[] { "Dawn.odub", "Signal.odub" }.Any(n => string.Equals(Path.Combine(AppContext.BaseDirectory, n), file, StringComparison.OrdinalIgnoreCase)) ? file : null;
            projectWriteTime = projectPath == null ? default : File.GetLastWriteTimeUtc(projectPath);
            if (projectPath != null)
                Recent(file);
            ShowEditor();
            fileName.Text = Path.GetFileName(file) == "Dawn.odub" ? L("Aube   ·   Projet exemple", "Dawn   ·   Sample project") : Path.GetFileName(display ?? file);
            Revoke();
            edit.Text = "";
            monitor.Close();
            media.IsMuted = false;
            redo.Clear();
            bedPath = restored;
            reduced.IsEnabled = restored != null;
            reduced.IsChecked = false;
            media.Close();
            play = false;
            nextProject = plan;
            opening = !pack;
            p = next;
            video = path;
            renamed = recovering;
            if (recovering) { restoredDraft = file; fileName.Text = L("Projet récupéré", "Recovered project"); }
            undo.Clear();
            Refresh();
            LoadWave();
            media.Source = new Uri(video);
            media.Play();
            media.Pause();
            if (timeline.Count > 0)
                list.SelectedItem = timeline[0];
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { MessageBox.Show(e.Message, "OpenDub"); }
    }
    void Refresh()
    {
        review?.Invalidate();
        inspector.Text = L("Nouveau mot", "New word");
        if (p != null)
            foreach (var w in p.words)
                w.Role = p.speakers[w.speaker];
        BandReset();
        if (p != null)
            DrawWave();
        CheckOverlap();
        status.Text = p == null ? "" : p.words.Count + L(" mots", " words");
        list.ItemsSource = p?.words.OrderBy(w => w.inUs).ToList();
        roles.ItemsSource = null;
        roles.ItemsSource = p?.speakers.Select(x => new ComboBoxItem { Content = x.Value, Tag = x.Key }).ToArray();
        roles.SelectedValuePath = "Tag";
        roles.SelectedIndex = 0;
    }
    void Remember()
    {
        undo.Push(Snapshot());
        redo.Clear();
    }
    void Change(Word w, bool add)
    {
        if ((!add && w?.locked == true) || p == null || (!add && w == null) || string.IsNullOrWhiteSpace(edit.Text) || roles.SelectedItem == null)
            return;
        var t = media.Position.Ticks / 10;
        if (add && t >= p.durationUs)
            return;
        Remember();
        var n = new Word(add ? Guid.NewGuid().ToString() : w.id, add ? t : w.inUs, add ? Math.Min(t + 500000, p.durationUs) : w.outUs, roles.SelectedValue.ToString(), edit.Text.Trim());
        if (!add)
            p.words.Remove(w);
        p.words.Add(n);
        Refresh();
        list.SelectedItem = n;
    }
    void Shift(long delta)
    {
        if (selected is not Word w || w.locked || w.inUs + delta < 0 || w.outUs + delta > p.durationUs)
            return;
        Remember();
        var n = w with
        {
            inUs = w.inUs + delta,
            outUs = w.outUs + delta
        };
        p.words[p.words.IndexOf(w)] = n;
        Refresh();
        list.SelectedItem = n;
    }
    void Tick()
    {
        if (atHome) return;
        transport.Content = play ? "\uE769" : "\uE768";
        if (p == null || busy)
            return;
        var t = media.Position.Ticks / 10;
        time.Text = media.Position.ToString(@"hh\:mm\:ss\.fff");
        if (play && loop.IsChecked == true && selected is Word w && t >= w.outUs)
        {
            Jump(w.inUs / 1e6);
            t = w.inUs;
        }
        if (play && media.IsMuted && Math.Abs((monitor.Position - media.Position).TotalMilliseconds) > 100)
            monitor.Position = media.Position;
        Follow(t);
        DrawBand(t);
    }
    async void Output(bool render, bool pair = false, bool saveAs = false)
    {
        if (p == null || busy || opening || studioOpen)
            return;
        if (pair && bedPath == null)
        {
            MessageBox.Show(L("Atténuez les voix avant le double export.", "Reduce voices before dual export."));
            return;
        }
        Pause();
        var d = new SaveFileDialog { Filter = render ? "MP4|*.mp4" : "OpenDub|*.odub" };
        bool direct = !render && !saveAs && projectPath != null && File.Exists(projectPath)
            && File.GetLastWriteTimeUtc(projectPath) == projectWriteTime;
        if (direct) d.FileName = projectPath;
        else if (!render && projectPath != null) d.FileName = Path.GetFileNameWithoutExtension(projectPath) + " - " + L("copie", "copy") + ".odub";
        if ((!direct && d.ShowDialog(this) != true) || !d.FileName.EndsWith(render ? ".mp4" : ".odub", StringComparison.OrdinalIgnoreCase) || string.Equals(d.FileName, bedPath, StringComparison.OrdinalIgnoreCase) || string.Equals(d.FileName, video, StringComparison.OrdinalIgnoreCase))
            return;
        if (!render && new[] { "Dawn.odub", "Signal.odub" }.Any(name => string.Equals(d.FileName, Path.Combine(AppContext.BaseDirectory, name), StringComparison.OrdinalIgnoreCase)))
        {
            MessageBox.Show(L("Choisissez un autre nom pour conserver l’exemple.", "Use a different name to preserve the example."));
            return;
        }
        if (!render && p.schemaVersion < 5 && p.NeedsV5() && File.Exists(d.FileName) &&
            MessageBox.Show(this,L("Ce projet utilisera le format 5. Les anciennes versions ne pourront pas le lire. Une sauvegarde de la version précédente sera conservée. Continuer ?", "This project needs format 5. Older versions cannot open it. A backup of the previous file will be retained. Continue?"),"OpenDub",MessageBoxButton.YesNo, MessageBoxImage.Warning,MessageBoxResult.No) != MessageBoxResult.Yes) return;
        string second = Path.ChangeExtension(d.FileName, "reduced.mp4");
        if (pair && File.Exists(second))
        {
            MessageBox.Show(L("Choisissez un nom libre pour les deux fichiers.", "Choose an unused name for both files."));
            return;
        }
        string audio = !pair && reduced.IsChecked == true ? bedPath : null;
        bool gpu = encoder.SelectedIndex == 1;
        int sec = delay.IsChecked == true ? 3 : 0, fps = Fps, crf = new[] { 18, 23, 15 }[quality.SelectedIndex];
        Begin();
        try
        {
            if (render)
            {
                foreach (var w in p.words)
                    WidthOf(w.text);
                var measures = new Dictionary<string, double>(widths);
                var token = operation.Token;
                await Task.Run(() => p.Render(video, d.FileName, sec, audio, token, x => Dispatcher.InvokeAsync(() => Report(pair ? x * .95 : x)), text => measures[text], fps, crf, gpu));
                if (pair)
                {
                    message.Text = L("Seconde piste…", "Second track…");
                    await Task.Run(() => p.Remix(d.FileName, bedPath, second, sec, token));
                }
            }
            else
            {
                var cancel = operation.Token;
                p = await Task.Run(() => p.Save(d.FileName, video, bedPath, cancel, x => Dispatcher.InvokeAsync(() => Report(x))));
                review?.Invalidate();
                fileName.Text = Path.GetFileName(d.FileName);
                projectPath = d.FileName;
                projectWriteTime = File.GetLastWriteTimeUtc(projectPath);
                ForgetSnapshot(true);
                Recent(d.FileName);
                renamed = false;
                undo.Clear();
                redo.Clear();
            }
            if (!render) status.Text = L("Enregistré", "Saved") + "  ·  " + DateTime.Now.ToShortTimeString();
            else MessageBox.Show(pair ? d.FileName + Environment.NewLine + second : d.FileName);
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { MessageBox.Show(e.Message); }
        finally { Finish(); }
    }
}
