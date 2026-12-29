using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
partial class Studio
{
    long origin, span;
    Word dragging;
    bool leading;
    Border handle;
    long edge;
    long At(double x) => Math.Clamp(origin + (long)(span * x / Math.Max(1, wave.ActualWidth)), 0, p.durationUs);
    double Pixel(long us) => (us - origin) * wave.ActualWidth / Math.Max(1, span);
    void SetupTimeline()
    {
        head.IsHitTestVisible = false;
        Panel.SetZIndex(head, 10);
        wave.MouseLeftButtonDown += (_, e) =>
        {
            if (p == null)
                return;
            var point = e.GetPosition(wave);
            if (e.OriginalSource is Border b && b.Tag is Word w)
            {
                Pause();
                list.SelectedItem = w;
                list.ScrollIntoView(w);
                var x = e.GetPosition(b).X;
                if (!w.locked && (x <= 6 || x >= b.ActualWidth - 6))
                {
                    dragging = w;
                    handle = b;
                    leading = x < b.ActualWidth / 2;
                    edge = leading ? w.inUs : w.outUs;
                    wave.CaptureMouse();
                    return;
                }
                Jump(w.inUs / 1e6);
                return;
            }
            Jump(At(point.X) / 1e6);
        };
        wave.MouseMove += (_, e) =>
        {
            if (dragging == null)
            {
                var border = e.OriginalSource as Border;
                if (border?.Tag is Word w && !w.locked)
                {
                    var x = e.GetPosition(border).X;
                    border.Cursor = x < 6 || x > border.ActualWidth - 6 ? Cursors.SizeWE : Cursors.Hand;
                }
                return;
            }
            long us = At(e.GetPosition(wave).X);
            edge = leading ? Math.Min(us, dragging.outUs - 1) : Math.Max(us, dragging.inUs + 1);
            var left = Pixel(leading ? edge : dragging.inUs);
            Canvas.SetLeft(handle, left);
            handle.Width = Math.Max(1, Pixel(leading ? dragging.outUs : edge) - left);
            Jump(edge / 1e6);
        };
        wave.MouseLeftButtonUp += (_, _) =>
        {
            if (dragging is not Word w)
                return;
            dragging = null;
            wave.ReleaseMouseCapture();
            var next = leading ? w with
            {
                inUs = edge
            } : w with
            {
                outUs = edge
            };
            if (next != w)
            {
                Remember();
                p.words[p.words.IndexOf(w)] = next;
                Refresh();
                list.SelectedItem = next;
            }
            DrawWave();
        };
        wave.LostMouseCapture += (_, _) => { if (dragging != null) { dragging = null; DrawWave(); } };
        wave.MouseWheel += (_, e) =>
        {
            if (p == null || dragging != null)
                return;
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            {
                origin = Math.Clamp(origin - Math.Sign(e.Delta) * span / 5, 0, p.durationUs - span);
                DrawWave();
                return;
            }
            double ratio = e.GetPosition(wave).X / wave.ActualWidth;
            var center = origin + span * ratio;
            span = Math.Clamp((long)(span * (e.Delta > 0 ? .65 : 1 / .65)), Math.Min(500000, p.durationUs), p.durationUs);
            origin = Math.Clamp((long)(center - span * ratio), 0, p.durationUs - span);
            DrawWave();
        };
    }
    void PaintWords()
    {
        if (p == null || wave.ActualWidth < 1)
            return;
        string[] fill = ["61422F", "4F435C", "334F45"];
        foreach (var w in timeline)
        {
            if (w.inUs > origin + span)
                break;
            if (w.outUs < origin)
                continue;
            double start = Pixel(w.inUs), width = Pixel(w.outUs) - start;
            if (width < 3)
                continue;
            var cue = new Border { Width = Math.Max(2, width - 2), Height = shortView ? 17 : 23, Background = B(w.confidence is < .65 ? "8F512B" : fill[p.Row(w)]), CornerRadius = new(2), Tag = w, ToolTip = p.speakers[w.speaker] + "   ·   " + w.text + (w.confidence is double score ? $"   ·   {score:P0}" : ""), ClipToBounds = true };
            if (width > 18)
                cue.Child = new TextBlock { Text = (w.locked ? "• " : "") + w.text, FontSize = shortView ? 11 : 13, Margin = new(4, 0, 2, 0), VerticalAlignment = VerticalAlignment.Center, Foreground = B("F7F1E6"), IsHitTestVisible = false, TextTrimming = TextTrimming.CharacterEllipsis };
            Canvas.SetLeft(cue, start);
            Canvas.SetTop(cue, (shortView ? 45 : 67) + (shortView ? 18 : 25) * p.Row(w));
            wave.Children.Add(cue);
        }
    }
    void Follow(long us)
    {
        if (play && dragging == null && span > 0 && (us < origin || us > origin + span))
        {
            origin = Math.Clamp(us - span / 4, 0, p.durationUs - span);
            DrawWave();
        }
        Canvas.SetLeft(head, Pixel(us));
    }
}
