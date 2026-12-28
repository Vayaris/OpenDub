using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

partial class Studio
{
    readonly Grid pages = new();
    readonly DockPanel editor = new();
    bool atHome;
    static Image Mark(int size) => new() { Width = size, Height = size,
        Source = BitmapDecoder.Create(new Uri("pack://application:,,,/OpenDub.ico"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.MaxBy(f => f.PixelWidth) };

    void ShowProjects()
    {
        if (busy) return;
        Pause();
        atHome = true;
        editor.Visibility = Visibility.Collapsed;
        Title = L("Projets", "Projects") + "  ·  OpenDub 1.0.1";
        if (pages.Children.Count > 1) pages.Children.RemoveAt(1);
        var shell = new Grid { Margin = new(32, 18, 32, 18), MaxWidth = 1000, MaxHeight = 464 };
        pages.Children.Add(shell);
        shell.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        shell.RowDefinitions.Add(new RowDefinition());
        shell.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var top = new DockPanel { Margin = new(0, 0, 0, 16) };
        shell.Children.Add(top);
        top.Children.Add(Mark(46));
        var title = Caption("OpenDub", 25, "FAF4E9");
        title.FontWeight = FontWeights.SemiBold;
        top.Children.Add(title);
        top.Children.Add(Caption("1.0.1", 13, "ADA69A"));
        var tools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        top.Children.Add(tools);
#if INSTALLED
        updateButton = Btn(tools, L("Mises à jour", "Check for updates"), () => CheckUpdates(true));
        updateButton.Background = Brushes.Transparent;
        if (ready) updateButton.Content = L("Prête à installer", "Update ready");
#endif
        Btn(tools, fr ? "FR" : "EN", SwitchLanguage);
        var body = new Grid();
        Grid.SetRow(body, 1);
        shell.Children.Add(body);
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new(40, GridUnitType.Star) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new(60, GridUnitType.Star) });
        var actions = new StackPanel { Margin = new(0,0,24,0) };
        body.Children.Add(actions);
        actions.Children.Add(Caption(L("Projets", "Projects"), 29, "F8F3EA"));
        void Pick(bool create)
        {
            var dialog = new OpenFileDialog {
                Title = create ? L("Choisir la vidéo du projet", "Choose a video for the project") : L("Ouvrir un projet", "Open a project"),
                Filter = create ? L("Vidéos", "Videos") + "|*.mp4;*.avi;*.mkv;*.mov;*.webm" : "OpenDub|*.odub;*.odub.*.bak"
            };
            if (dialog.ShowDialog(this) == true) Import(dialog.FileName);
        }
        void ActionRow(string text, Action run, bool main = false)
        {
            var button = Btn(actions, text, run, main);
            button.Height = 44;
            button.Margin = new(3,8,3,0);
        }
        ActionRow(L("Nouveau projet", "New project"), () => Pick(true), true);
        ActionRow(L("Ouvrir un projet", "Open project"), () => Pick(false));
        if (video != null) ActionRow(L("Retour au montage", "Back to editor"), ShowEditor);
        var library = new DockPanel { Background = B("201F1C") };
        Grid.SetColumn(library, 1);
        body.Children.Add(library);
        var heading = Caption(L("Projets récents", "Recent projects"), 17, "F8F3EA");
        heading.Margin = new(20,16,16,12);
        DockPanel.SetDock(heading, Dock.Top);
        library.Children.Add(heading);
        var rows = new StackPanel { Margin = new(12,0,12,10) };
        library.Children.Add(new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        foreach (var item in recent.Items.OfType<ComboBoxItem>())
        {
            if (item.Tag is not string path || path.Length == 0) continue;
            var button = Btn(rows, Path.GetFileName(path), () => Open(path));
            button.ToolTip = path;
            button.Background = B("302E29");
            button.Content = new TextBlock { Text = Path.GetFileName(path), TextTrimming = TextTrimming.CharacterEllipsis };
        }
        if (rows.Children.Count == 0)
        {
            var hint = Caption(L("Vos projets enregistrés apparaîtront ici. Pour commencer, choisissez une vidéo ou déposez-la dans la fenêtre.",
                "Saved projects will appear here. To start, choose a video or drop it into this window."), 15);
            hint.TextWrapping = TextWrapping.Wrap;
            hint.LineHeight = 23;
            rows.Children.Add(hint);
        }
        var footer = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0,12,0,0) };
        Grid.SetRow(footer, 2);
        shell.Children.Add(footer);
        Btn(footer, L("Ouvrir l’exemple · Aube", "Open sample · Dawn"), () => Open(Path.Combine(AppContext.BaseDirectory, "Dawn.odub"))).Foreground = B("E6B572");
        Btn(footer, L("Guide", "Guide"), Guide).Background = Brushes.Transparent;
    }

    void ShowEditor()
    {
        atHome = false;
        Title = "OpenDub  ·  1.0.1";
        if (pages.Children.Count > 1) pages.Children.RemoveAt(1);
        editor.Visibility = Visibility.Visible;
        Focus();
    }
}
