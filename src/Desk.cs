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
        var dialog = new Window { Owner = this, Title = title, Background = B("262622"), Foreground = B("F5F2ED"), FontSize = 14, Width = 478, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = box, ResizeMode = ResizeMode.NoResize };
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
            Command(L("Modèles IA", "AI models"), ModelCenter);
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
    void SwitchLanguage()
    {
        Directory.CreateDirectory(Data);
        File.WriteAllText(Path.Combine(Data, "language.txt"), fr ? "EN" : "FR");
        MessageBox.Show(L("English will be used next time OpenDub starts.", "Le français sera utilisé au prochain démarrage."), "OpenDub");
    }
    DockPanel Header()
    {
        var head = new DockPanel { Background = B("22221F"), Height = 62, LastChildFill = true };
        var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(right, Dock.Right);
        head.Children.Add(right);
        head.Children.Add(left);
        var home = Btn(left, L("Projets", "Projects"), ShowProjects);
        home.Content = Mark(30);
        home.ToolTip = L("Projets", "Projects");
        home.Background = Brushes.Transparent;
        System.Windows.Automation.AutomationProperties.SetName(home, home.ToolTip.ToString());
        var brand = Caption("OpenDub", 18, "FAF6EE");
        brand.FontWeight = FontWeights.SemiBold;
        left.Children.Add(brand);
        Divider(left);
        IconAction(left, "\uE8E5", L("Ouvrir", "Open"), Choose, iconOnly:true);
        Recent();
        ToolButton(left, "\uE74E", L("Enregistrer", "Save") + "   Ctrl+S", () => Output(false));
        Divider(left);
        ToolButton(left, "\uE7A7", L("Annuler", "Undo") + "   Ctrl+Z", () => History(undo, redo));
        ToolButton(left, "\uE7A6", L("Rétablir", "Redo") + "   Ctrl+Y", () => History(redo, undo));
        var participants = IconAction(right, "\uE716", L("Rôles", "Roles"), RolesPanel);
        var live = IconAction(right, "\uE704", "Live Dub", LiveDub);
        live.ToolTip = L("Séance en réseau local · expérimental", "Local network session · experimental");
        var generate = IconAction(right, "\uE945", L("Générer", "Generate"), () => Settings(false));
        var microphone = IconAction(right, "\uE720", "Studio", Takes, true);
        microphone.ToolTip = L("Studio d’enregistrement", "Recording studio");
        var export = IconAction(right, "\uE898", L("Exporter", "Export"), () => Settings(true));
        export.Background = B("3A3934");
        connect = Btn(right, "MCP", Authorize);
        connect.Visibility = Visibility.Collapsed;
#if INSTALLED
        ContentRendered += (_, _) => CheckUpdates(false);
#endif
        more = Btn(right, "•••", () =>
        {
            var body = new StackPanel { Margin = new(16) };
            var dialog = new Window { Owner = this, Title = L("Commandes du projet", "Project commands"), Background = B("252421"), Foreground = B("F5F2ED"), Content = body, Width = 352, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize };
            Dark(dialog);
            Action chosen = null;
            void Item(string label, Action action)
            {
                var item = Btn(body, label, () => { chosen = action; dialog.Close(); });
                item.HorizontalContentAlignment = HorizontalAlignment.Left;
                item.Background = Brushes.Transparent;
            }
            void Group(string text)
            {
                var label = Caption(text, 13, "E9BA7F");
                label.Margin = new(10,9,0,6);
                label.FontWeight = FontWeights.SemiBold;
                body.Children.Add(label);
            }
            Group(L("Projet", "Project"));
            Item(L("Enregistrer sous…", "Save as…") + "    Ctrl+Shift+S", () => Output(false, false, true));
            Item(L("Rôles et répliques", "Roles and lines"), RolesPanel);
            Item(L("Générer…", "Generate…"), () => Settings(false));
            Item(L("Live Dub · expérimental", "Live Dub · experimental"), LiveDub);
            Item(L("Réglages de bande", "Band settings"), EditStyle);
            Group("OpenDub");
            Item(L("Paramètres", "Settings"), Preferences);
            Item(L("Modèles IA", "AI models"), ModelCenter);
            Item(connect.Content.ToString(), Authorize);
            Item(L("Guide", "Guide"), Guide);
#if INSTALLED
            Item(L("Rechercher des mises à jour", "Check for updates"), () => CheckUpdates(true));
#endif
            Item(fr ? "EN · English" : "FR · Français", SwitchLanguage);
            if (recent.Items.Count > 2)
            {
                Group(L("Projets récents", "Recent projects"));
                foreach (var option in recent.Items.OfType<ComboBoxItem>().Where(i => i.Tag is string))
                {
                    var file = (string)option.Tag;
                    Item(option.Content.ToString(), () =>
                    {
                        if (file != "") { Open(file); return; }
                        foreach (var entry in recent.Items.OfType<ComboBoxItem>())
                            if (entry.Tag is string name && name != "") File.Delete(PreviewFile(name));
                        File.Delete(RecentFile);
                        Recent();
                    });
                }
            }
            Limit(dialog, body);
            dialog.ShowDialog();
            chosen?.Invoke();
        });
        more.ToolTip = L("Autres commandes", "More commands");
        more.Background = Brushes.Transparent;
        voices.IsEnabled = true;
        fileName.TextTrimming = TextTrimming.CharacterEllipsis;
        fileName.TextAlignment = TextAlignment.Center;
        fileName.Foreground = B("C7C2B9");
        fileName.FontSize = 13;
        head.Children.Add(fileName);
        head.SizeChanged += (_, _) =>
        {
            double width = head.ActualWidth;
            bool small = width < 1180, tiny = width < 860;
            head.Height = ActualHeight < 740 ? 49 : 62;
            more.Content = access == null ? "•••" : "MCP •";
            brand.Visibility = width < 1150 ? Visibility.Collapsed : Visibility.Visible;
            live.Visibility = width < 970 ? Visibility.Collapsed : Visibility.Visible;
            participants.Visibility = tiny ? Visibility.Collapsed : Visibility.Visible;
            fileName.Visibility = width < 818 ? Visibility.Collapsed : Visibility.Visible;
            left.Margin = new(tiny ? 2 : 12, 0, 0, 0);
            right.Margin = new(0, 0, tiny ? 3 : 12, 0);
            foreach (var b in left.Children.OfType<Button>().Concat(right.Children.OfType<Button>()))
                b.Padding = tiny ? new Thickness(6,5,6,5) : small ? new Thickness(8,6,8,6) : new Thickness(12,9,12,9);
            home.Padding = new Thickness(4);
        };
        SizeChanged += (_, _) => head.Height = ActualHeight < 740 ? 49 : 62;
        return head;
    }
    DockPanel Sidebar()
    {
        var side = new DockPanel { Width = 376, Background = B("262622") };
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
        Btn(editrow, L("Appliquer", "Apply"), () => Change(selected, false), true);
        Btn(editrow, L("Ajouter ici", "Add here"), () => Change(null, true));
        Btn(editrow, L("Retirer", "Remove"), () => { if (selected is Word w && !w.locked) { Remember(); p.words.Remove(w); Refresh(); } }).Foreground = B("EEAE9F");
        bool showTiming = false;
        var timing = Btn(editor, "", () => { showTiming = !showTiming; });
        timing.Foreground = B("E6C796");
        timing.Background = Brushes.Transparent;
        var edges = Row(2);
        Btn(edges, L("Début ici", "Set in"), () => Edge(true));
        Btn(edges, L("Fin ici", "Set out"), () => Edge(false));
        var shift = Row(4);
        Btn(shift, "−50 ms", () => Shift(-50000));
        Btn(shift, "+50 ms", () => Shift(50000));
        Btn(shift, L("Diviser", "Split"), Split);
        Btn(shift, L("Fusion", "Merge"), MergeNext);
        var extra = Row(2);
        void TimingVisibility()
        {
            bool stacked = ActualHeight < 670;
            timing.Visibility = stacked ? Visibility.Visible : Visibility.Collapsed;
            timing.Content = showTiming ? L("Masquer les réglages  ↑", "Hide timing tools  ↑") : L("Réglages et découpe  ↓", "Timing and split  ↓");
            edges.Visibility = shift.Visibility = !stacked || showTiming ? Visibility.Visible : Visibility.Collapsed;
            timing.Padding = new Thickness(4,3,4,3);
            timing.FontSize = 12;
        }
        timing.Click += (_,_) => TimingVisibility();
        Btn(extra, L("Rôles et voix", "Cast and roles"), RolesPanel);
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
        list.Background = B("191917");
        VirtualizingPanel.SetScrollUnit(list, ScrollUnit.Pixel);
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        side.Children.Add(list);
        SizeChanged += (_, _) =>
        {
            TimingVisibility();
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
        var settings = new Window { Owner = this, Title = L("Bande rythmo", "Rhythmo band"), Background = B("262622"), Foreground = B("F5F2ED"), Width = 420, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = box, ResizeMode = ResizeMode.NoResize };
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
