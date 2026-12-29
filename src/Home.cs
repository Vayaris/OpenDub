using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Automation;

partial class Studio
{
    readonly Grid pages = new();
    readonly DockPanel editor = new();
    bool atHome;
    static readonly string BuildNumber = typeof(Studio).Assembly.GetName().Version.ToString(3);
    static Image Mark(int size) => new() { Width = size, Height = size,
        Source = BitmapDecoder.Create(new Uri("pack://application:,,,/OpenDub.ico"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.MaxBy(f => f.PixelWidth) };
    static Button IconAction(Panel container, string glyph, string title, Action run, bool main = false, bool iconOnly = false)
    {
        var b = Btn(container, title, run, main);
        var label = new StackPanel { Orientation = Orientation.Horizontal };
        label.Children.Add(new TextBlock { FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 15, Text = glyph, VerticalAlignment = VerticalAlignment.Center });
        if (!iconOnly)
            label.Children.Add(new TextBlock { Text = title, Margin = new(9,0,0,0), VerticalAlignment = VerticalAlignment.Center });
        b.Content = label;
        b.ToolTip = title;
        AutomationProperties.SetName(b, title);
        if (!main) b.Background = Brushes.Transparent;
        return b;
    }

    void PickProject(bool create)
    {
        var dialog = new OpenFileDialog {
            Title = create ? L("Choisir la vidéo du projet", "Choose a video for the project") : L("Ouvrir un projet", "Open a project"),
            Filter = create ? L("Vidéos", "Videos") + "|*.mp4;*.avi;*.mkv;*.mov;*.webm" : "OpenDub|*.odub;*.odub.*.bak"
        };
        if (dialog.ShowDialog(this) != true) return;
        if (create) PrepareNewProject(dialog.FileName);
        else Import(dialog.FileName);
    }

    void ShowProjects()
    {
        if (busy) return;
        Pause();
        atHome = true;
        editor.Visibility = Visibility.Collapsed;
        Title = L("Projets", "Projects") + "  ·  OpenDub " + BuildNumber;
        if (pages.Children.Count > 1) pages.Children.RemoveAt(1);
        var host = new DockPanel { Background = B("171715") };
        pages.Children.Add(host);
        var top = new DockPanel { Background = B("21211F"), Height = 66 };
        DockPanel.SetDock(top, Dock.Top);
        host.Children.Add(top);
        var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(23,0,0,0) };
        top.Children.Add(brand);
        brand.Children.Add(Mark(39));
        var title = Caption("OpenDub", 21, "FAF4E9");
        title.FontWeight = FontWeights.SemiBold;
        brand.Children.Add(title);
        brand.Children.Add(Caption(BuildNumber, 12, "ADA69A"));
        var tools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new(0,0,16,0) };
        top.Children.Add(tools);
#if INSTALLED
        updateButton = Btn(tools, L("Mises à jour", "Check for updates"), () => CheckUpdates(true));
        updateButton.Background = Brushes.Transparent;
        if (ready) updateButton.Content = L("Prête à installer", "Update ready");
#endif
        IconAction(tools, "\uE897", L("Guide", "Guide"), Guide, iconOnly:true);
        IconAction(tools, "\uE713", L("Paramètres", "Settings"), Preferences, iconOnly:true);
        Divider(tools);
        Btn(tools, fr ? "FR" : "EN", SwitchLanguage).ToolTip = fr ? "English" : "Français";
        var content = new Grid { MaxWidth = 1360, Margin = new(40,38,40,28) };
        host.Children.Add(content);
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new(300) });
        content.ColumnDefinitions.Add(new ColumnDefinition());
        var rail = new StackPanel { Margin = new(0,0,32,0) };
        var nav = new ScrollViewer { Content = rail, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        content.Children.Add(nav);
        var heading = Caption(L("Projets", "Projects"), 32, "FAF6EF");
        heading.FontWeight = FontWeights.SemiBold;
        heading.Margin = new(2,0,0,18);
        rail.Children.Add(heading);
        Button MainAction(string icon, string label, Action run, bool primary = false)
        {
            var b = IconAction(rail, icon, label, run, primary);
            b.Margin = new(1,0,2,8);
            b.Height = 45;
            b.HorizontalContentAlignment = HorizontalAlignment.Left;
            b.Padding = new Thickness(15,4,8,4);
            if (!primary) b.Background = B("302F2B");
            return b;
        }
        if (video != null) MainAction("\uE72B", L("Retour au montage", "Back to editor"), ShowEditor, true);
        if (HasDraft) MainAction("\uE81C", L("Récupérer le projet", "Recover project"), RestoreDraft).Foreground = B("F6C180");
        MainAction("\uE710", L("Nouveau projet", "New project"), () => PickProject(true), video == null);
        MainAction("\uE8E5", L("Ouvrir un projet", "Open project"), () => PickProject(false));
        rail.Children.Add(new Border { Height = 1, Margin = new(0,14,0,14), Background = B("373631") });
        var models = IconAction(rail, "\uE9D9", L("Modèles IA", "AI models"), ModelCenter);
        models.HorizontalContentAlignment = HorizontalAlignment.Left;
        var sample = DemoTile();
        rail.Children.Add(sample);

        var library = new DockPanel();
        Grid.SetColumn(library, 1);
        content.Children.Add(library);
        var bar = new DockPanel { Margin = new(0,0,0,14), Height = 45 };
        DockPanel.SetDock(bar, Dock.Top);
        library.Children.Add(bar);
        var railTitle = Caption(L("Récents", "Recent"), 20, "F8F3EA");
        railTitle.FontWeight = FontWeights.SemiBold;
        bar.Children.Add(railTitle);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        bar.Children.Add(actions);
        var search = new TextBox { Width = 205, Padding = new(29,6,6,6), MaxLength = 100 };
        var field = new Grid();
        actions.Children.Add(field);
        field.Children.Add(search);
        var finder = Caption("\uE721",14);
        finder.IsHitTestVisible = false;
        finder.FontFamily = new FontFamily("Segoe MDL2 Assets");
        finder.Margin = new(12,0,0,0);
        field.Children.Add(finder);
        var placeholder = Caption(L("Rechercher", "Search"),13,"B4ADA2");
        placeholder.Margin = new(32,0,0,0);
        placeholder.IsHitTestVisible = false;
        field.Children.Add(placeholder);
        AutomationProperties.SetName(search, placeholder.Text);
        bool liked = false;
        var favorites = LoadFavorites();
        var rows = new DockPanel { LastChildFill = true };
        var scroll = new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        library.Children.Add(scroll);
        scroll.SizeChanged += (_,_) => rows.MinHeight = Math.Max(0, Math.Min(385, scroll.ActualHeight - 3));
        void Reload()
        {
            placeholder.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            DrawProjects(rows, favorites, search.Text.Trim(), liked, Reload);
        }
        var filter = Btn(actions, "\uE734", () => { liked = !liked; Reload(); });
        filter.Click += (_, _) => { filter.Content = liked ? "\uE735" : "\uE734"; filter.Foreground = liked ? B("FFBD6D") : B("F3EEE3"); };
        filter.FontFamily = new FontFamily("Segoe MDL2 Assets");
        filter.FontSize = 15;
        filter.ToolTip = L("Favoris uniquement", "Favorites only");
        AutomationProperties.SetName(filter, filter.ToolTip.ToString());
        search.TextChanged += (_,_) => Reload();
        Reload();
        host.SizeChanged += (_, _) =>
        {
            bool small = host.ActualWidth < 990, shortView = host.ActualHeight < 500;
            top.Height = shortView ? 48 : 66;
            double gap = small || shortView ? 15 : 34;
            content.Margin = new(gap,shortView ? 12 : gap,gap,shortView ? 8 : gap);
            content.ColumnDefinitions[0].Width = new(small ? 229 : 306);
            rail.Margin = new(0,0,gap,0);
            search.Width = small ? 146 : 218;
            heading.FontSize = shortView ? 23 : 32;
            heading.Margin = new(2,0,0,shortView ? 9 : 18);
            sample.Height = shortView ? 92 : small ? 148 : 174;
            sample.Margin = new(0,shortView ? 6 : 22,2,0);
            foreach (var b in rail.Children.OfType<Button>().Where(b => b != sample)) b.Height = shortView ? 34 : 45;
        };
    }

    Button DemoTile()
    {
        var tile = new Button { Height = 188, Padding = new(0), Background = B("392F2B"), VerticalContentAlignment = VerticalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        var layout = new Grid { ClipToBounds = true };
        var scene = new DrawingGroup();
        using (var dc = scene.Open())
        {
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(128,74,57), Color.FromRgb(255,182,98), 90), null, new Rect(0,0,300,190));
            dc.DrawEllipse(B("FFE0A0"),null,new Point(220,59),29,29);
            dc.DrawGeometry(B("B46945"),null,Geometry.Parse("M0,70 L33,47 74,78 102,60 150,100 211,74 238,96 300,45 300,190 0,190 Z"));
            dc.DrawGeometry(B("713F32"),null,Geometry.Parse("M0,45 L25,49 50,87 79,76 112,104 134,92 155,116 201,96 235,81 258,91 300,76 300,190 0,190 Z"));
            dc.DrawGeometry(B("482D29"),null,Geometry.Parse("M0,71 L23,95 50,91 83,119 121,110 140,124 170,101 188,113 212,109 248,82 269,93 300,66 300,190 0,190 Z"));
            dc.DrawGeometry(B("291F1B"),null,Geometry.Parse("M0,92 L40,106 56,102 86,118 144,140 181,131 210,121 228,129 254,124 300,98 300,190 0,190 Z"));
            dc.DrawGeometry(null,new Pen(B("502F22"),1.3), Geometry.Parse("M76,36 Q80,34 85,39 Q88,34 94,35 M99,27 Q102,26 104,28 Q106,25 111,26"));
        }
        scene.Freeze();
        layout.Background = new DrawingBrush(scene) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Center };
        layout.Children.Add(new Border { Background = new LinearGradientBrush(Color.FromArgb(0,20,16,14), Color.FromArgb(150,20,16,14),90) });
        var row = new StackPanel { Margin = new(15,0,10,12), VerticalAlignment = VerticalAlignment.Bottom };
        var title = Caption(L("Aube", "Dawn"),20,"FFF7E9");
        title.FontWeight = FontWeights.SemiBold;
        row.Children.Add(title);
        row.Children.Add(Caption(L("Ouvrir l’exemple", "Open sample") + "    →",13,"FFE1B7"));
        layout.Children.Add(row);
        tile.Content = layout;
        AutomationProperties.SetName(tile, L("Ouvrir l’exemple · Aube", "Open sample · Dawn"));
        tile.Click += (_,_) => Safe(() => Open(Path.Combine(AppContext.BaseDirectory, "Dawn.odub")));
        return tile;
    }

    void ShowEditor()
    {
        atHome = false;
        Title = "OpenDub  ·  " + BuildNumber;
        if (pages.Children.Count > 1) pages.Children.RemoveAt(1);
        editor.Visibility = Visibility.Visible;
        Focus();
    }
}
