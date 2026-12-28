using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using System.IO;
using System.Text.Json;
using System.Diagnostics;
partial class Studio
{
    readonly ComboBox recent = Choice(170, L("Projets récents", "Recent projects"));
    readonly TextBlock warnings = new() { Foreground = B("FFCC82"), Margin = new(8), TextWrapping = TextWrapping.Wrap };
    static string RecentFile => Path.Combine(Data, "recent.json");
    void Recent(string add = null)
    {
        try
        {
            List<string> files = File.Exists(RecentFile) ? JsonSerializer.Deserialize<List<string>>(File.ReadAllText(RecentFile)) : new();
            if (add != null)
            {
                files.RemoveAll(f => string.Equals(f, add, StringComparison.OrdinalIgnoreCase));
                files.Insert(0, add);
                files = files.Take(8).ToList();
                Directory.CreateDirectory(Data);
                File.WriteAllText(RecentFile, JsonSerializer.Serialize(files));
            }
            recent.ItemsSource = null;
            recent.Items.Clear();
            recent.Items.Add(new ComboBoxItem { Content = L("Projets récents", "Recent projects") });
            foreach (var file in files)
                recent.Items.Add(new ComboBoxItem { Content = Path.GetFileName(file), Tag = file, ToolTip = file });
            recent.Items.Add(new ComboBoxItem { Content = L("Effacer la liste", "Clear list"), Tag = "" });
            recent.SelectedIndex = 0;
        }
        catch (Exception e) { recent.ToolTip = e.Message; }
    }
    void Guide()
    {
        MessageBox.Show(L("""
    1   Ouvrez une vidéo ou déposez-la sur la fenêtre.
    2   Choisissez la langue parlée et le modèle base. Générez les deux pistes pour transcrire et atténuer les voix, ou ajoutez vos mots manuellement.
    3   Double-cliquez sur un mot pour vous y rendre. Espace lance la lecture. F11 ou double-clic vidéo ouvre le plein écran, Échap le ferme. Réglez les bords sur la piste et zoomez à la molette. Sélectionnez un rôle et appliquez la correction. Un point marque les mots protégés contre une nouvelle analyse.
    4   Pour diviser un mot, placez le curseur de lecture dans le mot et le curseur de texte à la coupure. Fusion réunit le mot et le suivant du même rôle.
    5   Écoutez le mode Atténué avant d’exporter. Sauvegardez le projet .odub pour garder les corrections et les deux pistes.
    """, """
    1   Open or drop a video.
    2   Choose the spoken language and base model. Generate both tracks to transcribe and reduce voices, or add words manually.
    3   Double-click a word to seek. Space toggles playback. F11 or video double-click opens full screen, Esc exits. Drag cue edges and zoom with the mouse wheel. Assign a role and apply changes. A dot marks words protected from a new analysis.
    4   Split at the playhead and text caret. Merge joins the next word on the same role.
    5   Listen with Reduced before exporting. Save an .odub project to retain edits and both tracks.
    """), "OpenDub");
    }
    void Split()
    {
        if (selected is not Word w || w.locked)
            return;
        var at = media.Position.Ticks / 10;
        int pos = edit.CaretIndex;
        string a = edit.Text[..pos].Trim(), b = edit.Text[pos..].Trim();
        if (at <= w.inUs || at >= w.outUs || a.Length == 0 || b.Length == 0 || char.IsHighSurrogate(a[^1]))
        {
            MessageBox.Show(L("Place les deux curseurs à l’intérieur du mot (temps et texte).", "Place the playhead and text caret inside the word."));
            return;
        }
        Remember();
        var left = w with
        {
            text = a,
            outUs = at
        };
        p.words[p.words.IndexOf(w)] = left;
        p.words.Add(w with
        {
            id = Guid.NewGuid().ToString(),
            text = b,
            inUs = at
        });
        Refresh();
        list.SelectedItem = left;
    }
    void MergeNext()
    {
        if (selected is not Word w || w.locked)
            return;
        var next = timeline.SkipWhile(item => item != w).Skip(1).FirstOrDefault(item => item.speaker == w.speaker);
        if (next == null || next.locked)
            return;
        Remember();
        var joined = w with
        {
            text = w.text + " " + next.text,
            outUs = Math.Max(w.outUs, next.outUs)
        };
        p.words[p.words.IndexOf(w)] = joined;
        p.words.Remove(next);
        Refresh();
        list.SelectedItem = joined;
    }
    void CheckOverlap()
    {
        var until = new Dictionary<string, long>();
        int count = 0;
        foreach (var word in timeline)
        {
            long end = until.GetValueOrDefault(word.speaker);
            if (word.inUs < end)
                count++;
            until[word.speaker] = Math.Max(end, word.outUs);
        }
        warnings.Visibility = count == 0 ? Visibility.Collapsed : Visibility.Visible;
        warnings.Text = count + L(" chevauchement(s) sur un même rôle", " same-role overlap(s)");
    }
    void RoleFolder()
    {
        if (p == null)
            return;
        var dialog = new OpenFolderDialog();
        if (dialog.ShowDialog() != true)
            return;
        var root = Directory.CreateDirectory(Path.Combine(dialog.FolderName, "OpenDub-" + Guid.NewGuid().ToString("N")[..8])).FullName;
        int index = 0;
        foreach (var role in p.speakers)
        {
            string folder = Directory.CreateDirectory(Path.Combine(root, $"Role-{++index}")).FullName;
            var cues = timeline.Where(w => w.speaker == role.Key).ToList();
            File.WriteAllText(Path.Combine(folder, "cues.json"), JsonSerializer.Serialize(new
            {
                p.projectId,
                p.revision,
                role,
                cues
            }, new JsonSerializerOptions { WriteIndented = true }));
            File.WriteAllLines(Path.Combine(folder, "script.txt"), cues.Select(w => $"{TimeSpan.FromTicks(w.inUs * 10):hh\\:mm\\:ss\\.fff}   {w.text}"));
        }
        MessageBox.Show(root);
    }
    async Task<(int Audio, bool Direct)?> PickAudio(string path)
    {
        var info = new ProcessStartInfo(Project.Tool("ffprobe")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in new[] { "-v", "error", "-show_entries", "stream=index,codec_type,codec_name,pix_fmt,channels:stream_tags=language,title", "-of", "json", path })
            info.ArgumentList.Add(a);
        using var proc = Process.Start(info);
        using var reg = operation.Token.Register(() => { try { proc.Kill(true); } catch (InvalidOperationException) { } });
        var errors = proc.StandardError.ReadToEndAsync();
        var json = await proc.StandardOutput.ReadToEndAsync();
        await proc.WaitForExitAsync();
        operation.Token.ThrowIfCancellationRequested();
        if (proc.ExitCode != 0)
            throw new IOException(await errors);
        using var doc = JsonDocument.Parse(json);
        var streams = doc.RootElement.GetProperty("streams").EnumerateArray().ToArray();
        string Field(JsonElement st, string name) => st.ValueKind == JsonValueKind.Object && st.TryGetProperty(name, out var field) ? field.ToString() : "";
        var picture = streams.FirstOrDefault(st => Field(st, "codec_type") == "video");
        if (picture.ValueKind != JsonValueKind.Object)
            throw new IOException(L("Aucune vidéo lisible.", "No video track found."));
        var tracks = streams.Where(st => Field(st, "codec_type") == "audio").ToArray();
        if (tracks.Length < 2)
        {
            bool direct = Path.GetExtension(path).Equals(".mp4", StringComparison.OrdinalIgnoreCase) && Field(picture, "codec_name") == "h264" && Field(picture, "pix_fmt") == "yuv420p" && (tracks.Length == 0 || Field(tracks[0], "codec_name") == "aac");
            return (0, direct);
        }
        var panel = new StackPanel { Margin = new(18) };
        var window = new Window { Owner = this, Title = L("Piste audio", "Audio track"), Content = panel, SizeToContent = SizeToContent.WidthAndHeight, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = B("242320"), Foreground = B("F5F2ED") };
        Dark(window);
        panel.Children.Add(Caption(L("Piste à utiliser pour le projet", "Project audio track"), 17));
        var choice = Choice(420, tracks.Select((st, i) =>
        {
            var tags = st.TryGetProperty("tags", out var raw) ? raw : default;
            return $"{i + 1}    {Field(tags, "language")}   {Field(st, "codec_name")}   {Field(st, "channels")} ch    {Field(tags, "title")}".Trim();
        }).ToArray());
        panel.Children.Add(choice);
        Btn(panel, "OK", () => window.DialogResult = true, true);
        return window.ShowDialog() == true ? (choice.SelectedIndex, false) : null;
    }
}
