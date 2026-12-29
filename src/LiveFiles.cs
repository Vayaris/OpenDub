using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;

partial class Studio
{
    List<Take> SelectSharedTakes(Window parent, string role)
    {
        var takes = p.takes.Where(t => t.speaker == role && t.cueId != null).ToList();
        if (takes.Count == 0) throw new InvalidOperationException(L("Enregistrez une réplique de ce rôle dans le Studio.", "Record a line for this role in Studio."));
        var body = new StackPanel { Margin = new(18) };
        var dialog = new Window { Owner = parent, Title = L("Choisir les WAV à partager", "Select WAV files to share"),
            Width = 475, SizeToContent = SizeToContent.Height, Background = B("201F1D"),
            Foreground = B("FAF6EE"), WindowStartupLocation = WindowStartupLocation.CenterOwner };
        Dark(dialog);
        var note = Caption(L("Le fichier contiendra uniquement les WAV cochés et leurs repères. Aucun envoi automatique.",
            "Only checked WAVs and their timing data will be included. Nothing is sent automatically."));
        note.TextWrapping = TextWrapping.Wrap;
        body.Children.Add(note);
        var names = new List<(CheckBox box, Take clip)>();
        foreach (var t in takes)
        {
            var name = new CheckBox {
                Content = $"{t.startUs / 1e6:0.000} s    {Path.GetFileName(t.LocalFile)}",
                ToolTip = t.LocalFile, Foreground = B("FAF6EE"), Margin = new(7), IsChecked = t.chosen
            };
            names.Add((name, t));
            body.Children.Add(name);
        }
        Btn(body, L("Créer le fichier…", "Create package…"), () => dialog.DialogResult = true, true);
        Limit(dialog, body);
        if (dialog.ShowDialog() != true) return [];
        return names.Where(n => n.box.IsChecked == true).Select(n => n.clip).ToList();
    }

    async Task ExchangeLiveFiles(Window owner, int mode, string role, TextBlock report, Func<Task<string>> mediaHash)
    {
        string path;
        List<Take> chosen = [];
        if (mode == 2)
        {
            var picker = new OpenFileDialog { Filter = "OpenDub|*.odtakes" };
            if (picker.ShowDialog(owner) != true) return;
            path = picker.FileName;
        }
        else
        {
            if (mode == 0)
            {
                if (!p.words.Any(x => x.speaker == role))
                    throw new InvalidOperationException(L("Ce rôle est vide.", "This role has no lines."));
                if (MessageBox.Show(owner, L(
                    "Inclure la vidéo entière avec son audio original et les répliques du rôle sélectionné ? Les prises, affectations et autres scripts seront exclus. Ne partagez que des contenus autorisés.",
                    "Include the full video with original audio and the selected role’s lines? Takes, actor assignments and other scripts will be excluded. Only share authorized content."),
                    p.speakers[role], MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            }
            else
            {
                chosen = SelectSharedTakes(owner, role);
                if (chosen.Count == 0) return;
            }
            var picker = new SaveFileDialog { Filter = mode == 0 ? "OpenDub|*.odub" : "OpenDub|*.odtakes",
                FileName = mode == 0 ? "Role.odub" : "Takes.odtakes", AddExtension = true };
            if (picker.ShowDialog(owner) != true) return;
            path = picker.FileName;
            if (File.Exists(path) || !path.EndsWith(mode == 0 ? ".odub" : ".odtakes", StringComparison.OrdinalIgnoreCase))
                throw new IOException(L("Choisissez un nouveau nom de fichier.", "Choose a new file name."));
        }
        Begin(false);
        owner.IsEnabled = false;
        report.Text = L("Vérification…", "Checking…");
        try
        {
            var current = p;
            var master = video;
            if (mode == 0)
            {
                var copy = LivePack.ForActor(current, role);
                var staging = path + "." + Guid.NewGuid().ToString("N") + ".partial";
                try
                {
                    await Task.Run(() => copy.Save(staging, master));
                    File.Move(staging, path);
                }
                finally { if (File.Exists(staging)) File.Delete(staging); }
            }
            else if (mode == 1)
            {
                var hash = await mediaHash();
                await Task.Run(() => LivePack.Write(current, role, chosen, hash, path));
            }
            else
            {
                var hash = await mediaHash();
                var staging = Path.Combine(temp, "returns-" + Guid.NewGuid().ToString("N"));
                var reviewSet = await Task.Run(() => LivePack.Read(current, hash, path, staging));
                int count = reviewSet.matches.Count;
                var summary = L(
                    $"Révision {reviewSet.revision} → {p.revision} · {count} compatibles, {reviewSet.duplicate} doublons, {reviewSet.conflict} répliques modifiées ignorées.",
                    $"Revision {reviewSet.revision} → {p.revision} · {count} compatible, {reviewSet.duplicate} duplicate, {reviewSet.conflict} changed lines skipped.");
                report.Text = summary;
                if (count == 0 || !owner.IsVisible) return;
                string sample = string.Join("\n", reviewSet.matches.Take(6).Select(item => $"{p.speakers[item.speaker]}   {item.startUs / 1e6:0.000} s"));
                if (MessageBox.Show(this, summary + "\n\n" + sample + "\n\n" + L(
                    "Ajouter les prises compatibles comme variantes sans écraser les choix actuels ?",
                    "Add compatible alternate takes without replacing current choices?"),
                    "OpenDub", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                current.takes.AddRange(reviewSet.matches);
                renamed = true;
                review?.Invalidate();
                report.Text = summary + L(" Enregistrez le projet.", " Save your project.");
                return;
            }
            report.Text = L("Fichier créé · ", "Package created · ") + Path.GetFileName(path);
        }
        finally { owner.IsEnabled = true; Finish(); }
    }
}
