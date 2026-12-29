using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Text.Json;
using System.Security.Cryptography;

partial class Studio
{
    string projectPath, restoredDraft;
    DateTime projectWriteTime;
    static string DraftFolder => Path.Combine(Data, "Recovery");
    string draftFile = NewDraft();
    static string NewDraft() => Path.Combine(DraftFolder, Guid.NewGuid().ToString("N") + ".odub");
    bool IsDraft(string file) => string.Equals(Path.GetDirectoryName(Path.GetFullPath(file)), Path.GetFullPath(DraftFolder), StringComparison.OrdinalIgnoreCase);
    static IEnumerable<FileInfo> DraftFiles()
    {
        try { return new DirectoryInfo(DraftFolder).GetFiles("*.odub").OrderByDescending(f => f.LastWriteTimeUtc).ToArray(); }
        catch { return []; }
    }
    bool HasDraft => DraftFiles().Any();
    bool snapshotActive;
    string lastSnapshot;
    CancellationTokenSource draftCancel = new();
    readonly DispatcherTimer recoveryClock = new();
    SettingsData prefs = ReadPreferences();

    sealed record SettingsData(int Autosave = 45, bool UseGpu = false, bool AutoUpdate = true, bool Guided = true);
    static string PreferencesPath => Path.Combine(Data, "settings.json");
    static SettingsData ReadPreferences()
    {
        try { return JsonSerializer.Deserialize<SettingsData>(File.ReadAllText(PreferencesPath)) ?? new(); }
        catch { return new(); }
    }
    void StartRecovery()
    {
        recoveryClock.Interval = TimeSpan.FromSeconds(2);
        var due = DateTime.UtcNow;
        recoveryClock.Tick += (_, _) =>
        {
#if INSTALLED
            if (pendingUpdate && OwnedWindows.Count == 0 && IsActive && !busy && !studioOpen && prefs.AutoUpdate && !checking)
            {
                pendingUpdate = false;
                CheckUpdates(false);
            }
#endif
            if (studioOpen || prefs.Autosave <= 0 || DateTime.UtcNow < due || p == null || busy || StudioCapturing || snapshotActive || opening || (!renamed && undo.Count == 0)) return;
            due = DateTime.UtcNow.AddSeconds(Math.Clamp(prefs.Autosave, 10, 600));
            SaveRecovery();
        };
        recoveryClock.Start();
        Closed += (_, _) => { recoveryClock.Stop(); ForgetSnapshot(); };
    }
    void ForgetSnapshot(bool saved = false)
    {
        draftCancel.Cancel();
        draftCancel.Dispose();
        draftCancel = new();
        try { File.Delete(draftFile); } catch { }
        if (saved && restoredDraft != null && IsDraft(restoredDraft))
            try { File.Delete(restoredDraft); } catch { }
        restoredDraft = null;
        draftFile = NewDraft();
        lastSnapshot = null;
    }
    async void SaveRecovery()
    {
        snapshotActive = true;
        var token = draftCancel.Token;
        var target = draftFile;
        var stage = target + ".building";
        var source = video;
        var bed = bedPath;
        try
        {
            var snap = Snapshot();
            var key = await Task.Run(() => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new {snap,bed}))));
            if (key == lastSnapshot || token.IsCancellationRequested) return;
            Directory.CreateDirectory(DraftFolder);
            await Task.Run(() =>
            {
                long required = new FileInfo(source).Length + (bed == null ? 0 : new FileInfo(bed).Length)
                    + snap.takes.Sum(t => new FileInfo(t.LocalFile).Length);
                if (new DriveInfo(Path.GetPathRoot(target)).AvailableFreeSpace < required + 67108864)
                    throw new IOException(L("Espace disque insuffisant", "Not enough disk space"));
                snap.Save(stage, source, bed, token);
            });
            if (token.IsCancellationRequested) return;
            File.Move(stage, target, true);
            lastSnapshot = key;
            if (!busy) status.Text = L("Récupération", "Recovery") + "  ·  " + DateTime.Now.ToShortTimeString();
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { if (!token.IsCancellationRequested) status.Text = L("Récupération impossible · ", "Recovery failed · ") + e.Message; }
        finally { snapshotActive = false; try { File.Delete(stage); } catch { } }
    }
    void RestoreDraft()
    {
        var box = new StackPanel { Margin = new(20) };
        var dialog = Sheet(L("Récupérer un projet", "Recover a project"), box);
        string chosen = null;
        box.Children.Add(Caption(L("Enregistrez une copie après ouverture.", "Save a copy after opening.")));
        foreach (var draft in DraftFiles())
            Btn(box, $"{draft.LastWriteTime:g}   ·   {draft.Length / 1048576d:0.0} MiB   ·   {draft.Name[..Math.Min(6,draft.Name.Length)]}",
                () => { chosen = draft.FullName; dialog.Close(); });
        dialog.ShowDialog();
        if (chosen != null) Open(chosen);
    }
    Window Sheet(string title, StackPanel box, int width = 520)
    {
        var window = new Window { Owner = this, Title = title, Width = Math.Min(width, SystemParameters.WorkArea.Width - 20),
            SizeToContent = SizeToContent.Height, Background = B("201F1D"), Foreground = B("F6EFE3"),
            WindowStartupLocation = WindowStartupLocation.CenterOwner };
        Dark(window);
        Limit(window, box);
        box.Children.Add(Caption(title, 23, "F8F3EA"));
        return window;
    }
    void Preferences()
    {
        var box = new StackPanel { Margin = new(22) };
        var dialog = Sheet(L("Préférences", "Preferences"), box, 560);
        box.Children.Add(Caption(L("Copie de récupération après modification", "Recovery copy after changes")));
        var period = Choice(216, L("Désactivée", "Off"), "15 s", "45 s", "2 min", "5 min");
        int[] seconds = [0,15,45,120,300];
        period.SelectedIndex = Math.Max(0, Array.IndexOf(seconds, prefs.Autosave));
        period.HorizontalAlignment = HorizontalAlignment.Left;
        box.Children.Add(period);
        var note = Caption(L("La copie complète inclut les médias et les prises. Elle reste sur le disque en cas de fermeture inattendue.", "A full recovery copy includes media and takes. It stays on disk after an unexpected exit."));
        note.TextWrapping = TextWrapping.Wrap;
        box.Children.Add(note);
        CheckBox Option(string text, bool initial)
        {
            var check = new CheckBox { Content = text, IsChecked = initial, Foreground = B("F6EFE3"), Margin = new(6,10,6,10) };
            box.Children.Add(check);
            return check;
        }
        var gpu = Option(L("Essayer CUDA pour la transcription (repli CPU)", "Try CUDA for transcription (CPU fallback)"), prefs.UseGpu);
        var guided = Option(L("Comparer avant de remplacer les mots", "Compare before replacing words"), prefs.Guided);
#if INSTALLED
        var check = Option(L("Vérifier les mises à jour au démarrage", "Check for updates at launch"), prefs.AutoUpdate);
#endif
        var lang = Choice(216,"English","Français");
        lang.SelectedIndex = fr ? 1 : 0;
        lang.HorizontalAlignment = HorizontalAlignment.Left;
        box.Children.Add(Caption(L("Langue au prochain démarrage", "Language on next launch")));
        box.Children.Add(lang);
        var folder = Caption(Data);
        folder.TextWrapping = TextWrapping.Wrap;
        box.Children.Add(folder);
        Btn(box,L("Ouvrir les données locales", "Open local data"), () => {
            Directory.CreateDirectory(Data);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Data) { UseShellExecute = true });
        });
        Btn(box,L("Enregistrer", "Save"), () =>
        {
            var update = false;
#if INSTALLED
            update = check.IsChecked == true;
#endif
            var next = new SettingsData(seconds[period.SelectedIndex], gpu.IsChecked == true, update, guided.IsChecked == true);
            Directory.CreateDirectory(Data);
            File.WriteAllText(PreferencesPath, JsonSerializer.Serialize(next));
            File.WriteAllText(Path.Combine(Data,"language.txt"),lang.SelectedIndex == 1 ? "FR" : "EN");
            prefs = next;
            dialog.Close();
        },true);
        dialog.ShowDialog();
    }
}
