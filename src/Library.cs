using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Automation;

partial class Studio
{
    static string FavoritesFile => Path.Combine(Data, "favorites.json");
    static string PreviewFile(string path) => Path.Combine(Data, "Previews",
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path.ToUpperInvariant()))) + ".jpg");

    static HashSet<string> LoadFavorites()
    {
        try
        {
            if (File.Exists(FavoritesFile))
                return new(JsonSerializer.Deserialize<string[]>(File.ReadAllText(FavoritesFile))
                    .Where(x => !string.IsNullOrWhiteSpace(x) && Path.IsPathFullyQualified(x)), StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex) { Debug.WriteLine(ex.Message); }
        return new(StringComparer.OrdinalIgnoreCase);
    }

    // Only decode a frame for media the user already opened. Do not extract each
    // archive in the project list or leave an extra full-sized video on disk.
    async void CacheProjectFrame(string path)
    {
        try
        {
            await Task.Delay(750);
            if (projectPath != path || !File.Exists(video)) return;
            var target = PreviewFile(path);
            if (File.Exists(target) && File.GetLastWriteTimeUtc(target) >= File.GetLastWriteTimeUtc(path)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            var scratch = Path.Combine(temp, Guid.NewGuid().ToString("N") + ".jpg");
            var start = new ProcessStartInfo(Project.Tool("ffmpeg")) { UseShellExecute = false, CreateNoWindow = true };
            foreach (var arg in new[] { "-nostdin", "-loglevel", "error", "-protocol_whitelist", "file", "-f", "mov", "-i", video,
                "-frames:v", "1", "-vf", "scale=256:144:force_original_aspect_ratio=increase,crop=256:144", "-q:v", "4", scratch })
                start.ArgumentList.Add(arg);
            using var child = Process.Start(start);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            try { await child.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) { if (!child.HasExited) child.Kill(true); return; }
            if (child.ExitCode == 0 && File.Exists(scratch) && recent.Items.OfType<ComboBoxItem>().Any(item => item.Tag as string == path))
                File.Move(scratch, target, true);
        }
        catch (Exception ex) { Debug.WriteLine(ex.Message); }
    }

    // Use bounded manifest reads. No archive member gets extracted here.
    static (string details, BitmapImage frame, bool missing) ProjectSummary(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists) return (L("Fichier indisponible", "File unavailable"), null, true);
        string details = info.LastWriteTime.ToString(fr ? "dd/MM/yyyy   HH:mm" : "MMM d, yyyy   HH:mm");
        BitmapImage frame = null;
        try
        {
            using var source = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var archive = new ZipArchive(source);
            var entry = archive.GetEntry("manifest.json");
            if (entry?.Length is > 0 and <= 4194304)
            {
                using var input = entry.Open();
                using var data = JsonDocument.Parse(input);
                var value = data.RootElement;
                long length = value.GetProperty("durationUs").GetInt64();
                var duration = TimeSpan.FromTicks(checked(length * 10));
                int takes = value.TryGetProperty("takes", out var clips) ? clips.GetArrayLength() : 0;
                int approved = value.TryGetProperty("lineStates", out var states) && states.ValueKind == JsonValueKind.Object
                    ? states.EnumerateObject().Count(x => x.Value.ValueKind == JsonValueKind.String && x.Value.GetString() == "approved") : 0;
                details = duration.ToString(@"hh\:mm\:ss") + "    ·    " + details + (takes == 0 ? "" : $"    ·    {takes} " + L(takes == 1 ? "prise" : "prises", takes == 1 ? "take" : "takes"))
                    + (approved == 0 ? "" : $"    ·    ✓ {approved} " + L("validées", "approved"));
            }
            var preview = PreviewFile(path);
            if (File.Exists(preview))
            {
                using var stream = File.OpenRead(preview);
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.DecodePixelWidth = 192;
                bitmap.StreamSource = stream;
                bitmap.EndInit();
                bitmap.Freeze();
                frame = bitmap;
            }
        }
        catch (Exception ex) { Debug.WriteLine(ex.Message); }
        return (details, frame, false);
    }

    void DrawProjects(DockPanel rows, HashSet<string> favorites, string query, bool liked, Action reload)
    {
        rows.Children.Clear();
        var paths = recent.Items.OfType<ComboBoxItem>().Select(item => item.Tag as string).Where(file => !string.IsNullOrWhiteSpace(file)).ToList();
        var items = paths.Concat(favorites).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(file => (!liked || favorites.Contains(file)) && Path.GetFileName(file).Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(file => favorites.Contains(file));
        void SaveFavorites()
        {
            Directory.CreateDirectory(Data);
            File.WriteAllText(FavoritesFile, JsonSerializer.Serialize(favorites));
        }
        foreach (var file in items)
        {
            bool pinned = favorites.Contains(file);
            var row = new DockPanel { Margin = new(0,0,3,7), Background = B("222220") };
            DockPanel.SetDock(row, Dock.Top);
            rows.Children.Add(row);
            var tools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new(0,0,7,0) };
            DockPanel.SetDock(tools, Dock.Right);
            row.Children.Add(tools);
            IconAction(tools, pinned ? "\uE735" : "\uE734", pinned ? L("Retirer des favoris", "Remove favorite") : L("Ajouter aux favoris", "Favorite"),
                () => { if (!favorites.Remove(file)) favorites.Add(file); SaveFavorites(); reload(); }, iconOnly:true).Foreground = B(pinned ? "E9B36F" : "ABA79D");
            IconAction(tools, "\uE711", L("Retirer de la liste sans supprimer le fichier", "Remove from list and keep the file"), () =>
            {
                paths.RemoveAll(path => string.Equals(path, file, StringComparison.OrdinalIgnoreCase));
                Directory.CreateDirectory(Data);
                File.WriteAllText(RecentFile, JsonSerializer.Serialize(paths));
                if (favorites.Remove(file)) SaveFavorites();
                Recent();
                reload();
                if (File.Exists(PreviewFile(file))) File.Delete(PreviewFile(file));
            }, iconOnly:true).Foreground = B("ABA79D");
            var open = Btn(row, Path.GetFileName(file), () => Open(file));
            var menu = new ContextMenu();
            void Manage(string caption, bool rename)
            {
                var action = new MenuItem { Header = caption, IsEnabled = File.Exists(file) };
                menu.Items.Add(action);
                action.Click += (_, _) => Safe(() =>
                {
                    if (rename && string.Equals(projectPath, file, StringComparison.OrdinalIgnoreCase))
                    {
                        MessageBox.Show(this, L("Fermez le projet actif avant de le renommer.", "Close the active project before renaming it."));
                        return;
                    }
                    var save = new Microsoft.Win32.SaveFileDialog {
                        Filter = "OpenDub|*.odub", Title = caption, InitialDirectory = Path.GetDirectoryName(file),
                        FileName = Path.GetFileNameWithoutExtension(file) + (rename ? "" : L(" - copie"," - copy")) + ".odub"
                    };
                    if (save.ShowDialog(this) != true) return;
                    var dest = save.FileName;
                    if (!dest.EndsWith(".odub", StringComparison.OrdinalIgnoreCase) || File.Exists(dest))
                        throw new IOException(L("Choisissez un nouveau nom .odub.", "Choose a new .odub name."));
                    if (rename)
                    {
                        File.Move(file, dest);
                        paths.RemoveAll(f => string.Equals(f,file,StringComparison.OrdinalIgnoreCase));
                        File.WriteAllText(RecentFile,JsonSerializer.Serialize(paths));
                        if (favorites.Remove(file)) { favorites.Add(dest); SaveFavorites(); }
                        Recent();
                    }
                    else File.Copy(file, dest, false);
                    Recent(dest);
                    reload();
                });
            }
            Manage(L("Dupliquer…","Duplicate…"),false);
            Manage(L("Renommer…","Rename…"),true);
            open.ContextMenu = menu;
            open.ToolTip = file + Environment.NewLine + L("Clic droit · Renommer ou dupliquer", "Right-click · Rename or duplicate");
            AutomationProperties.SetName(open, Path.GetFileName(file));
            open.Background = Brushes.Transparent;
            open.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            open.Padding = new Thickness(8);
            var body = new DockPanel();
            var preview = new Border { Width = 96, Height = 54, Background = B("332B23"), CornerRadius = new(3), Margin = new(0,0,9,0) };
            var glyph = Caption("\uE8B2",20,"E6B572");
            glyph.FontFamily = new FontFamily("Segoe MDL2 Assets");
            glyph.HorizontalAlignment = HorizontalAlignment.Center;
            preview.Child = glyph;
            body.Children.Add(preview);
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var name = Caption(Path.GetFileNameWithoutExtension(file),16,"F8F3EA");
            name.FontWeight = FontWeights.SemiBold;
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            texts.Children.Add(name);
            var metadata = Caption("…",12,"BDB7AC");
            metadata.TextTrimming = TextTrimming.CharacterEllipsis;
            texts.Children.Add(metadata);
            body.Children.Add(texts);
            open.Content = body;
            row.Loaded += async (_,_) =>
            {
                try
                {
                    var item = await Task.Run(() => ProjectSummary(file));
                    metadata.Text = item.details;
                    metadata.ToolTip = item.details;
                    if (item.missing) { open.IsEnabled = false; metadata.Foreground = B("FAB6A1"); }
                    if (item.frame != null) { preview.Child = null; preview.Background = new ImageBrush(item.frame) { Stretch = Stretch.UniformToFill }; }
                }
                catch (Exception ex) { metadata.Text = ex.Message; }
            };
        }
        if (rows.Children.Count > 0)
        {
            rows.Children.Add(new Border());
            return;
        }
        var empty = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new(24,22,24,22) };
        rows.Children.Add(new Border { Background = B("20201D"), CornerRadius = new(6), MinHeight = 210, Child = empty });
        var track = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0,0,0,12) };
        empty.Children.Add(track);
        foreach (var h in new[] { 4, 8, 6, 14, 27, 16, 7, 17, 26, 42, 31, 15, 8, 21, 12, 6, 4 })
            track.Children.Add(new Border { Width = 3, Height = h, CornerRadius = new(2), Background = B(h > 14 ? "E7B671" : "98754A"), Margin = new(2,0,2,0) });
        var title = Caption(query.Length > 0 ? L("Aucun résultat", "No matches") : liked ? L("Aucun favori", "No favorites") :
            L("Déposez une vidéo ou un projet ici", "Drop a video or project here"),18,"FAF4E9");
        title.TextWrapping = TextWrapping.Wrap;
        title.TextAlignment = TextAlignment.Center;
        title.FontWeight = FontWeights.SemiBold;
        empty.Children.Add(title);
        var hint = Caption(query.Length > 0 ? L("Essayez un autre nom.", "Try another name.") : liked ?
            L("Cliquez sur l’étoile d’un projet pour l’ajouter.", "Click a project’s star to add it here.") : "MP4    MKV    AVI    MOV    WEBM    ·    .odub");
        hint.TextWrapping = TextWrapping.Wrap;
        hint.TextAlignment = TextAlignment.Center;
        empty.Children.Add(hint);
    }
}
