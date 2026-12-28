using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Globalization;
using System.IO;
using System.Diagnostics;
partial class Studio
{
    readonly MediaPlayer monitor = new();
    readonly StackPanel workbar = new() { Orientation = Orientation.Horizontal, Visibility = Visibility.Collapsed, Background = B("302E29") };
    readonly TextBlock message = new() { Margin = new(12) };
    readonly CheckBox loop = new() { Content = L("Boucle", "Loop"), Foreground = Brushes.White, Margin = new(8) };
    readonly ComboBox speed = Choice(75, "1×", "0.5×", "0.75×", "1.25×", "1.5×");
    readonly ComboBox rate = Choice(90, "60 fps", "30 fps", "25 fps", "24 fps"), quality = Choice(100, "CRF 18", "CRF 23", "CRF 15");
    int Fps => new[] { 60, 30, 25, 24 }[rate.SelectedIndex];
    readonly Canvas wave = new() { Height = 46, Background = B("201F1D"), ClipToBounds = true, Cursor = System.Windows.Input.Cursors.Cross };
    readonly Border head = new() { Background = B("E6B572"), Width = 2, Height = 46 };
    CancellationTokenSource waveform;
    void Pause()
    {
        play = false;
        media.Pause();
        monitor.Pause();
    }
    void Jump(double seconds)
    {
        if (p == null)
            return;
        var at = TimeSpan.FromSeconds(Math.Clamp(seconds, 0, p.durationUs / 1e6));
        media.Position = at;
        var us = at.Ticks / 10;
        if (dragging == null && (us < origin || us > origin + span))
        {
            origin = Math.Clamp(us - span / 4, 0, p.durationUs - span);
            DrawWave();
        }
        if (media.IsMuted)
            monitor.Position = at;
    }
    void Toggle()
    {
        if (p == null || busy)
            return;
        if (play)
        {
            Pause();
            return;
        }
        if (loop.IsChecked == true && selected is Word w)
            Jump(w.inUs / 1e6);
        media.Play();
        play = true;
        if (media.IsMuted)
        {
            monitor.Position = media.Position;
            monitor.Play();
        }
    }
    void SwitchAudio()
    {
        monitor.Close();
        media.IsMuted = false;
        if (bedPath == null || reduced.IsChecked != true)
            return;
        media.IsMuted = true;
        monitor.Open(new Uri(bedPath));
    }
    void SetupTransport()
    {
        monitor.MediaOpened += (_, _) => { monitor.SpeedRatio = media.SpeedRatio; monitor.Position = media.Position; if (play) monitor.Play(); };
        monitor.MediaFailed += (_, e) => { reduced.IsChecked = false; SwitchAudio(); MessageBox.Show(e.ErrorException.Message); };
        reduced.Click += (_, _) => SwitchAudio();
        speed.SelectionChanged += (_, _) => monitor.SpeedRatio = media.SpeedRatio = new[] { 1d, .5, .75, 1.25, 1.5 }[speed.SelectedIndex];
        stop.Click += (_, _) => { stop.IsEnabled = false; operation?.Cancel(); };
        workbar.Children.Add(message);
        workbar.Children.Add(progress);
        workbar.Children.Add(stop);
        SetupTimeline();
        wave.SizeChanged += (_, _) => DrawWave();
    }
    double[] peaks = [];
    async void LoadWave()
    {
        waveform?.Cancel();
        waveform?.Dispose();
        waveform = new();
        var token = waveform.Token;
        origin = 0;
        span = p?.durationUs ?? 1;
        peaks = [];
        DrawWave();
        if (p == null)
            return;
        var duration = p.durationUs;
        var si = new ProcessStartInfo(FF) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in new[] { "-v", "error", "-nostdin", "-i", video, "-vn", "-ac", "1", "-ar", "8000", "-f", "s16le", "-" })
            si.ArgumentList.Add(a);
        try
        {
            using var proc = Process.Start(si);
            using var registration = token.Register(() => { try { proc.Kill(true); } catch (InvalidOperationException) { } });
            var errors = proc.StandardError.ReadToEndAsync();
            var data = await Task.Run(() =>
            {
                var bars = new double[1800];
                using var reader = new BinaryReader(proc.StandardOutput.BaseStream);
                long i = 0;
                try
                {
                    while (true)
                    {
                        int index = (int)Math.Min(1799, i++ * 225000 / duration);
                        bars[index] = Math.Max(bars[index], Math.Abs((int)reader.ReadInt16()) / 32768d);
                    }
                }
                catch (EndOfStreamException) { }
                return bars;
            });
            await proc.WaitForExitAsync();
            await errors;
            if (!token.IsCancellationRequested && proc.ExitCode == 0)
            {
                peaks = data;
                DrawWave();
            }
        }
        catch (Exception e) { if (!token.IsCancellationRequested) wave.ToolTip = e.Message; }
    }
    void DrawWave()
    {
        wave.Children.Clear();
        if (p != null && wave.ActualWidth > 0)
        {
            int n = Math.Max(1, (int)(wave.ActualWidth / 120));
            for (int i = 0; i < n; i++)
            {
                var stamp = Caption(TimeSpan.FromTicks((origin + span * i / n) * 10).ToString(span < 60000000 ? @"mm\:ss\.fff" : @"hh\:mm\:ss"), 11, "B5AFA3");
                stamp.FontFamily = new FontFamily("Consolas");
                Canvas.SetLeft(stamp, i * wave.ActualWidth / n);
                wave.Children.Add(stamp);
            }
        }
        var shape = new StreamGeometry();
        using (var g = shape.Open())
        {
            for (int i = 0; p != null && i < peaks.Length; i++)
            {
                double x = Pixel((long)i * p.durationUs / peaks.Length), h = Math.Max(.5, Math.Sqrt(peaks[i]) * (shortView ? 12 : 22));
                if (x < 0 || x > wave.ActualWidth)
                    continue;
                g.BeginFigure(new Point(x, (shortView ? 32 : 42) - h), false, false);
                g.LineTo(new Point(x, (shortView ? 32 : 42) + h), true, false);
            }
        }
        shape.Freeze();
        wave.Children.Add(new System.Windows.Shapes.Path { Data = shape, Stroke = B("AD9E85"), StrokeThickness = 1 });
        PaintWords();
        wave.Children.Add(head);
    }
    BandStyle style;
    FontFamily script => style.Printed ? FontFamily : caveat;
    readonly FontFamily caveat = new(new Uri(AppContext.BaseDirectory), "./#Caveat");
    readonly Dictionary<string, double> widths = new();
    double WidthOf(string text)
    {
        if (!widths.TryGetValue(text, out double result))
            widths[text] = result = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(script, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), style.FontSize, Brushes.Black, 1).WidthIncludingTrailingWhitespace;
        return result;
    }
    readonly Dictionary<string, TextBlock> labels = new();
    List<Word> timeline = [];
    long[] ends = [];
    void BandReset()
    {
        band.Children.Clear();
        labels.Clear();
        widths.Clear();
        timeline = p?.words.OrderBy(w => w.inUs).ToList() ?? [];
        ends = new long[timeline.Count];
        for (int i = 0; i < ends.Length; i++)
            ends[i] = Math.Max(timeline[i].outUs, i == 0 ? 0 : ends[i - 1]);
        if (p == null)
            return;
        style = BandStyle.Read(p.layout);
        media.Width = style.VideoWidth;
        media.Height = style.Top;
        Canvas.SetLeft(media, (1920 - style.VideoWidth) / 2d);
        Canvas.SetTop(band, style.Top);
        band.Height = style.Height;
        var panel = new StackPanel { Width = 195, Height = style.Height, Background = B("FFF9EF"), ClipToBounds = true };
        int row = 0;
        foreach (var name in p.speakers.Values)
            panel.Children.Add(new Viewbox { Height = style.RowHeight, Width = 175, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left, Child = new TextBlock { Text = timeline.Any(w => p.Row(w) == row) ? name : "", FontFamily = script, FontWeight = FontWeights.Bold, Padding = new(15, 0, 0, 0), FontSize = style.LabelSize, Foreground = B(style.Colors[row++]) } });
        Panel.SetZIndex(panel, 1);
        band.Children.Add(panel);
        var line = new Border { Width = 5, Height = style.Height, Background = B("DF2536") };
        Canvas.SetLeft(line, style.Bar - 2);
        Panel.SetZIndex(line, 2);
        band.Children.Add(line);
    }
    void DrawBand(long t)
    {
        int lo = 0, hi = ends.Length;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            if (ends[mid] < t - style.Past)
                lo = mid + 1;
            else
                hi = mid;
        }
        foreach (var item in labels.Values)
            item.Visibility = Visibility.Hidden;
        for (int i = lo; i < timeline.Count && timeline[i].inUs <= t + style.Future; i++)
        {
            var w = timeline[i];
            if (w.outUs < t - style.Past)
                continue;
            if (!labels.TryGetValue(w.id, out var label))
            {
                label = new TextBlock { Text = w.text, FontFamily = script, FontSize = style.FontSize, FontWeight = FontWeights.Bold, Foreground = B(style.Colors[p.Row(w)]), RenderTransform = new ScaleTransform(style.Scale(w, WidthOf(w.text)) / 100d, 1) };
                labels[w.id] = label;
                band.Children.Add(label);
                Canvas.SetTop(label, style.RowHeight * p.Row(w) + style.RowHeight * .13);
            }
            label.Visibility = Visibility.Visible;
            Canvas.SetLeft(label, style.X(w.inUs, t));
        }
        foreach (var pair in labels.Where(x => x.Value.Visibility == Visibility.Hidden).ToArray())
        {
            band.Children.Remove(pair.Value);
            labels.Remove(pair.Key);
        }
    }
}
