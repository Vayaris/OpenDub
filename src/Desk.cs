using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Controls.Primitives;
using Microsoft.Win32;
using System.IO;
using System.Windows.Interop;
using System.Runtime.InteropServices;
partial class Studio
{
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    static void Dark(Window window)
    {
        window.SourceInitialized += (_, _) => { int value = 1; DwmSetWindowAttribute(new WindowInteropHelper(window).Handle, 20, ref value, 4); };
    }
    static TextBlock Caption(string value, int size = 13, string color = "C5BFB4") => new() { Text = value, FontSize = size, Foreground = B(color), VerticalAlignment = VerticalAlignment.Center, Margin = new(6, 4, 6, 4) };
    readonly TextBlock fileName = Caption("", 14, "F4EFE7");
    readonly TextBlock inspector = Caption("", 12);
    readonly Button transport = new();
    static Button Btn(Panel parent, string title, Action click, bool primary = false)
    {
        var b = new Button { Content = title };
        if (primary)
        {
            b.Background = B("E6B572");
            b.Foreground = B("211C15");
            b.FontWeight = FontWeights.SemiBold;
        }
        b.Click += (_, _) => { try { click(); } catch (Exception e) { MessageBox.Show(e.Message, "OpenDub"); } };
        parent.Children.Add(b);
        return b;
    }
    static void ToolButton(Panel panel, string icon, string text, Action click)
    {
        var b = Btn(panel, icon, click);
        b.Background = Brushes.Transparent;
        b.FontFamily = new FontFamily("Segoe MDL2 Assets");
        b.FontSize = 16;
        b.ToolTip = text;
        System.Windows.Automation.AutomationProperties.SetName(b, text);
    }
    static void Divider(Panel panel) => panel.Children.Add(new Border { Background = B("494742"), Width = 1, Height = 19, Margin = new(9, 0, 9, 0) });
    void Choose()
    {
        var d = new OpenFileDialog { Filter = "Video / OpenDub|*.mp4;*.odub;*.odub.*.bak;*.avi;*.mkv;*.mov;*.webm" };
        if (d.ShowDialog() == true)
            Import(d.FileName);
    }
    readonly ComboBox encoder = Choice(188, "CPU · x264", "NVIDIA · NVENC");
    void Settings(bool export)
    {
        if (p == null)
            return;
        Pause();
        var box = new StackPanel { Margin = new(23) };
        var title = export ? L("Exporter la vidéo", "Export video") : L("Génération locale", "Local generation");
        var dialog = new Window { Owner = this, Title = title, Background = B("242320"), Foreground = B("F5F2ED"), FontSize = 14, Width = 478, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = box, ResizeMode = ResizeMode.NoResize };
        Dark(dialog);
        var heading = Caption(title, 23, "F7F1E6");
        heading.FontWeight = FontWeights.SemiBold;
        box.Children.Add(heading);
        var desc = Caption(export ? L("MP4    ·    H.264 / AAC    ·    1920 × 1080", "MP4    ·    H.264 / AAC    ·    1920 × 1080") : L("Calcul sur ce PC. Python 3.12 requis. Les composants et modèles sont téléchargés avec votre accord.", "Runs on this PC. Requires Python 3.12. Components and models download with your permission."));
        desc.TextWrapping = TextWrapping.Wrap;
        desc.Margin = new(6, 4, 6, 20);
        box.Children.Add(desc);
        var rows = new StackPanel();
        box.Children.Add(rows);
        void Row(string text, FrameworkElement field)
        {
            var row = new DockPanel { Margin = new(0, 2, 0, 2) };
            field.Width = 188;
            DockPanel.SetDock(field, Dock.Right);
            row.Children.Add(field);
            row.Children.Add(Caption(text, 14, "EEEAE2"));
            rows.Children.Add(row);
        }
        Action after = null;
        void Command(string name, Action run, bool primary = false) => Btn(box, name, () => { after = run; dialog.Close(); }, primary).Margin = new(4, 5, 4, 1);
        if (export)
        {
            Row(L("Encodeur", "Encoder"), encoder);
            Row(L("Cadence", "Frame rate"), rate);
            Row(L("Qualité • 15 = haute", "Quality • 15 = high"), quality);
            Row(L("Décompte", "Countdown"), delay);
            box.Children.Add(Caption(reduced.IsChecked == true ? L("Audio sélectionné · voix atténuées", "Selected audio · reduced voices") : L("Audio sélectionné · original", "Selected audio · original")));
            Command(L("Exporter la vidéo…", "Export video…"), () => Output(true), true);
            if (bedPath != null)
                Command(L("Original et voix atténuées…", "Original and reduced voices…"), () => Output(true, true));
            Command(L("Dossiers de texte par rôle…", "Script folders by role…"), RoleFolder);
        }
        else
        {
            Row(L("Langue parlée", "Spoken language"), language);
            Row(L("Modèle de transcription", "Transcription model"), model);
            Row(L("Intervenants", "Speakers"), voices);
            box.Children.Add(Caption(L("Les mots verrouillés seront conservés.", "Locked words will be preserved.")));
            Command(L("Transcrire et atténuer les voix", "Transcribe and reduce voices"), () => Job("both"), true);
            Command(L("Transcrire seulement", "Transcribe only"), () => Job("asr"));
            Command(L("Atténuer les voix seulement", "Reduce voices only"), () => Job("bed"));
            Command(L("Vérifier les modèles et le matériel", "Check models and hardware"), InspectModels);
        }
        Limit(dialog, box);
        try
        {
            dialog.ShowDialog();
        }
        finally { foreach (DockPanel row in rows.Children) row.Children.Clear(); }
        after?.Invoke();
    }
    DockPanel Header()
    {
        var head = new DockPanel { Background = B("252421"), Height = 60, LastChildFill = true };
        var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new(15, 0, 0, 0) };
        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 15, 0) };
        DockPanel.SetDock(right, Dock.Right);
        head.Children.Add(right);
        head.Children.Add(left);
        var logo = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var h in new[] { 10, 20, 28, 16, 8 })
            logo.Children.Add(new Border { Width = 3, Height = h, CornerRadius = new(1), Margin = new(1.5, 0, 1.5, 0), Background = B("E6B572") });
        left.Children.Add(logo);
        var brand = Caption("OpenDub", 20, "FAF6EE");
        brand.FontWeight = FontWeights.SemiBold;
        left.Children.Add(brand);
        Divider(left);
        Btn(left, L("Ouvrir", "Open"), Choose).Background = Brushes.Transparent;
        recent.Width = 142;
        left.Children.Add(recent);
        Recent();
        recent.DropDownClosed += (_, _) => Safe(() =>
        {
            if (recent.SelectedItem is not ComboBoxItem item || item.Tag is not string path)
                return;
            recent.SelectedIndex = 0;
            if (path == "")
            {
                File.Delete(RecentFile);
                Recent();
            }
            else
                Open(path);
        });
        ToolButton(left, "\uE74E", L("Enregistrer", "Save") + "   Ctrl+S", () => Output(false));
        Divider(left);
        ToolButton(left, "\uE7A7", L("Annuler", "Undo") + "   Ctrl+Z", () => History(undo, redo));
        ToolButton(left, "\uE7A6", L("Rétablir", "Redo") + "   Ctrl+Y", () => History(redo, undo));
        void SwitchLanguage()
        {
            Directory.CreateDirectory(Data);
            File.WriteAllText(Path.Combine(Data, "language.txt"), fr ? "EN" : "FR");
            MessageBox.Show(L("English will be used next time OpenDub starts.", "Le français sera utilisé au prochain démarrage."), "OpenDub");
        }
        var lang = Btn(right, fr ? "FR" : "EN", SwitchLanguage);
        lang.Background = Brushes.Transparent;
        connect = Btn(right, "MCP", Authorize);
        connect.Background = Brushes.Transparent;
        connect.ToolTip = L("Assistant local facultatif", "Optional local assistant");
        ToolButton(right, "\uE897", L("Guide", "Guide"), Guide);
        var help = right.Children[right.Children.Count - 1];
        #if INSTALLED
        var updates = new ContextMenu();
        var check = new MenuItem { Header = L("Rechercher des mises à jour", "Check for updates") };
        check.Click += (_, _) => CheckUpdates(true);
        updates.Items.Add(check);
        ((FrameworkElement)help).ContextMenu = updates;
        ((FrameworkElement)help).ToolTip = L("Guide · clic droit pour les mises à jour", "Guide · right-click for updates");
        ContentRendered += (_, _) => CheckUpdates(false);
        #endif
        var microphone = Btn(right, L("Prises micro", "Mic takes"), Takes);
        more = Btn(right, "•••", () =>
        {
            var body = new StackPanel { Margin = new(16) };
            var dialog = new Window { Owner = this, Title = "OpenDub", Background = B("252421"), Foreground = B("F5F2ED"), Content = body, Width = 320, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize };
            Dark(dialog);
            Action chosen = null;
            void Item(string label, Action action) => Btn(body, label, () => { chosen = action; dialog.Close(); });
            Item(L("Prises micro", "Mic takes"), Takes);
            Item(L("Guide", "Guide"), Guide);
            #if INSTALLED
            Item(L("Rechercher des mises à jour", "Check for updates"), () => CheckUpdates(true));
            #endif
            Item(fr ? "EN · English" : "FR · Français", SwitchLanguage);
            Item(connect.Content.ToString(), Authorize);
            body.Children.Add(Caption(L("Projets récents", "Recent projects")));
            foreach (var option in recent.Items.OfType<ComboBoxItem>().Where(i => i.Tag is string))
            {
                var file = (string)option.Tag;
                Item(option.Content.ToString(), () => { if (file == "") { File.Delete(RecentFile); Recent(); } else Open(file); });
            }
            Limit(dialog, body);
            dialog.ShowDialog();
            chosen?.Invoke();
        });
        more.ToolTip = L("Autres commandes", "More commands");
        voices.IsEnabled = true;
        Btn(right, L("Générer…", "Generate…"), () => Settings(false));
        Btn(right, L("Exporter…", "Export…"), () => Settings(true), true).Padding = new(20, 7, 20, 7);
        fileName.TextTrimming = TextTrimming.CharacterEllipsis;
        fileName.TextAlignment = TextAlignment.Center;
        head.Children.Add(fileName);
        head.SizeChanged += (_, _) =>
        {
            double width = head.ActualWidth;
            bool small = width < 1150, tiny = width < 870;
            head.Height = ActualHeight < 740 ? 47 : 60;
            foreach (var item in new UIElement[] { lang, connect, help, recent, microphone })
                item.Visibility = small ? Visibility.Collapsed : Visibility.Visible;
            more.Visibility = small ? Visibility.Visible : Visibility.Collapsed;
            more.Content = access == null ? "•••" : "MCP •";
            fileName.Visibility = width < 820 || width is >= 1150 and < 1240 ? Visibility.Collapsed : Visibility.Visible;
            brand.Visibility = tiny ? Visibility.Collapsed : Visibility.Visible;
            left.Margin = new(tiny ? 5 : 15, 0, 0, 0);
            right.Margin = new(0, 0, tiny ? 5 : 15, 0);
            foreach (var b in left.Children.OfType<Button>().Concat(right.Children.OfType<Button>()))
                b.Padding = small ? new Thickness(7, 5, 7, 5) : new Thickness(11, 7, 11, 7);
        };
        SizeChanged += (_, _) => head.Height = ActualHeight < 740 ? 47 : 60;
        return head;
    }
    DockPanel Sidebar()
    {
        var side = new DockPanel { Width = 376, Background = B("242320") };
        void Docked(UIElement item, Dock dock)
        {
            DockPanel.SetDock(item, dock);
            side.Children.Add(item);
        }
        var header = new DockPanel { Margin = new(13, 12, 12, 12) };
        var name = Caption(L("Dialogues", "Dialogue"), 18, "F6F1E9");
        name.FontWeight = FontWeights.SemiBold;
        DockPanel.SetDock(status, Dock.Right);
        header.Children.Add(status);
        header.Children.Add(name);
        Docked(header, Dock.Top);
        Docked(warnings, Dock.Top);
        var editor = new StackPanel { Margin = new(14, 12, 14, 14) };
        Docked(editor, Dock.Bottom);
        inspector.FontWeight = FontWeights.SemiBold;
        inspector.Foreground = B("E4BB84");
        editor.Children.Add(inspector);
        var fields = new DockPanel { Margin = new(0, 4, 0, 6) };
        roles.Width = 112;
        edit.Width = double.NaN;
        edit.FontSize = 16;
        DockPanel.SetDock(roles, Dock.Right);
        fields.Children.Add(roles);
        fields.Children.Add(edit);
        editor.Children.Add(fields);
        UniformGrid Row(int columns)
        {
            var row = new UniformGrid { Columns = columns, Margin = new(0, 2, 0, 2) };
            editor.Children.Add(row);
            return row;
        }
        var editrow = Row(3);
        Btn(editrow, L("Appliquer", "Apply"), () => Change(selected, false)).Foreground = B("FFD595");
        Btn(editrow, L("Ajouter ici", "Add here"), () => Change(null, true));
        Btn(editrow, L("Retirer", "Remove"), () => { if (selected is Word w && !w.locked) { Remember(); p.words.Remove(w); Refresh(); } }).Foreground = B("EEAE9F");
        var edges = Row(2);
        Btn(edges, L("Début ici", "Set in"), () => Edge(true));
        Btn(edges, L("Fin ici", "Set out"), () => Edge(false));
        var shift = Row(4);
        Btn(shift, "−50 ms", () => Shift(-50000));
        Btn(shift, "+50 ms", () => Shift(50000));
        Btn(shift, L("Diviser", "Split"), Split);
        Btn(shift, L("Fusion", "Merge"), MergeNext);
        var extra = Row(2);
        Btn(extra, L("Renommer le rôle", "Rename role"), () =>
        {
            if (p == null || roles.SelectedValue is not string key)
                return;
            var role = Microsoft.VisualBasic.Interaction.InputBox(L("Nom du rôle", "Role name"), "OpenDub", p.speakers[key]).Trim();
            if (role.Length is > 0 and <= 12)
            {
                Remember();
                p.speakers[key] = role;
                Refresh();
                roles.SelectedValue = key;
            }
        });
        Btn(extra, L("Verrouiller / libérer", "Lock / unlock"), () =>
        {
            if (selected is Word w)
            {
                Remember();
                var n = w with
                {
                    locked = !w.locked
                };
                p.words[p.words.IndexOf(w)] = n;
                Refresh();
                list.SelectedItem = n;
            }
        });
        list.Width = double.NaN;
        list.Background = B("1D1C1A");
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        side.Children.Add(list);
        SizeChanged += (_, _) =>
        {
            bool compact = ActualWidth < 1190 || ActualHeight < 740;
            side.Width = ActualWidth < 960 ? 272 : compact ? 306 : 376;
            editor.Margin = compact ? new Thickness(6, 4, 6, 6) : new Thickness(14, 12, 14, 14);
            header.Margin = compact ? new Thickness(6, 1, 6, 1) : new Thickness(13, 12, 12, 12);
            name.FontSize = compact ? 15 : 18;
            roles.Width = compact ? 89 : 112;
            inspector.FontSize = compact ? 11 : 12;
            fields.Margin = compact ? new Thickness(0) : new Thickness(0, 4, 0, 6);
            foreach (var row in editor.Children.OfType<UniformGrid>())
            {
                row.Margin = compact ? new Thickness(0) : new Thickness(0, 2, 0, 2);
                foreach (var button in row.Children.OfType<Button>())
                {
                    button.FontSize = compact ? 12 : 14;
                    button.Padding = compact ? new Thickness(2, 5, 2, 5) : new Thickness(8, 7, 8, 7);
                }
            }
        };
        return side;
    }
    void Limit(Window window, Panel content)
    {
        window.MaxHeight = Math.Max(300, Math.Min(ActualHeight - 12, SystemParameters.WorkArea.Height - 20));
        window.Content = null;
        window.Content = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    }
    void EditStyle()
    {
        if (p == null)
            return;
        Pause();
        var box = new StackPanel { Margin = new(22) };
        var settings = new Window { Owner = this, Title = L("Bande rythmo", "Rhythmo band"), Background = B("242320"), Foreground = B("F5F2ED"), Width = 420, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = box, ResizeMode = ResizeMode.NoResize };
        Dark(settings);
        ComboBox Row(string title, int index, params string[] values)
        {
            var field = Choice(174, values);
            field.SelectedIndex = index;
            var row = new DockPanel { Margin = new(0, 3, 0, 3) };
            DockPanel.SetDock(field, Dock.Right);
            row.Children.Add(field);
            row.Children.Add(Caption(title, 14, "EEEAE2"));
            box.Children.Add(row);
            return field;
        }
        int[] rates = [450, 600, 750], bars = [288, 384, 576], heights = [216, 270, 324];
        var velocity = Row(L("Défilement", "Scroll rate"), Array.IndexOf(rates, style.Speed), "450 px/s", "600 px/s", "750 px/s");
        var marker = Row(L("Barre de lecture", "Reading bar"), Array.IndexOf(bars, style.Bar), "15 %", "20 %", "30 %");
        var height = Row(L("Hauteur", "Height"), Array.IndexOf(heights, style.Height), "20 %", "25 %", "30 %");
        var font = Row(L("Écriture", "Typeface"), style.Printed ? 1 : 0, "Caveat", "Segoe UI");
        var colors = Row(L("Couleurs", "Colors"), style.Warm ? 1 : 0, L("Classiques", "Classic"), L("Terre", "Earth"));
        Btn(box, L("Appliquer", "Apply"), () => settings.DialogResult = true, true).Margin = new(4, 14, 4, 0);
        Limit(settings, box);
        if (settings.ShowDialog() != true)
            return;
        var updated = new BandStyle(rates[velocity.SelectedIndex], bars[marker.SelectedIndex], heights[height.SelectedIndex], font.SelectedIndex == 1, colors.SelectedIndex == 1);
        if (updated == style)
            return;
        var word = selected;
        Remember();
        p = p with
        {
            layout = updated.Save()
        };
        Refresh();
        list.SelectedItem = word;
    }


}
