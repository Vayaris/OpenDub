#if INSTALLED
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;

partial class Studio
{
    static readonly HttpClient github = new() { Timeout = TimeSpan.FromMinutes(10) };
    bool checking, ready, pendingUpdate;
    System.Windows.Controls.Button updateButton;
    void UpdateStatus(string text)
    {
        status.Text = text;
        if (updateButton != null) updateButton.Content = text;
    }
    static readonly Version currentRelease = new(1, 1, 0);

    internal static (Version Version, Uri Url, string Hash, long Size)? SelectUpdate(JsonElement releases)
    {
        (Version Version, Uri Url, string Hash, long Size)? best = null;
        foreach (var release in releases.EnumerateArray())
        {
            if (release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean()) continue;
            var tag = release.GetProperty("tag_name").GetString();
            if (!Regex.IsMatch(tag, @"^[Vv][0-9]+(\.[0-9]+){0,2}$")) continue;
            var parts = tag[1..].Split('.');
            if (!Version.TryParse(string.Join(".", parts.Concat(Enumerable.Repeat("0", 3 - parts.Length))), out var version)
                || version <= (best?.Version ?? currentRelease)) continue;
            foreach (var asset in release.GetProperty("assets").EnumerateArray())
            {
                var name = $"OpenDub-{tag}-Setup.exe";
                if (asset.GetProperty("name").GetString() != name || asset.GetProperty("state").GetString() != "uploaded") continue;
                var hash = asset.GetProperty("digest").GetString();
                var url = $"https://github.com/Vayaris/OpenDub/releases/download/{tag}/{name}";
                long size = asset.GetProperty("size").GetInt64();
                if (asset.GetProperty("browser_download_url").GetString() == url && size is > 0 and < 1073741824 &&
                    hash != null && Regex.IsMatch(hash, @"\Asha256:[a-fA-F0-9]{64}\z"))
                    best = (version, new Uri(url), hash[7..], size);
            }
        }
        return best;
    }

    internal static async Task VerifyUpdate(Stream file, string hash, long size)
    {
        if (file.Length != size || !Convert.ToHexString(await SHA256.HashDataAsync(file).ConfigureAwait(false)).Equals(hash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException();
    }

    async void CheckUpdates(bool manual)
    {
        if (!manual && !prefs.AutoUpdate) return;
        if (ready)
        {
            if (manual) MessageBox.Show(this, L("Fermez OpenDub pour installer la mise à jour.", "Exit OpenDub to install the update."), "OpenDub");
            return;
        }
        if (checking) return;
        checking = true;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/repos/Vayaris/OpenDub/releases?per_page=100");
            request.Headers.UserAgent.ParseAdd("OpenDub/1.1.0");
            using var response = await github.SendAsync(request, timeout.Token);
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var update = SelectUpdate(json.RootElement);
            if (!IsVisible) return;
            if (update is not { } next)
            {
                if (manual) MessageBox.Show(this, L("Aucune mise à jour stable disponible.", "No stable update available."), "OpenDub");
                return;
            }
            if (!manual && (!IsActive || busy || studioOpen || OwnedWindows.Count > 0))
            {
                pendingUpdate = true;
                return;
            }
            if (busy || StudioCapturing) return;
            if (MessageBox.Show(this, L($"Télécharger OpenDub {next.Version} depuis GitHub et lancer l’installation à la fermeture ?",
                $"Download OpenDub {next.Version} from GitHub and run setup when you exit?"), "OpenDub",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            manual = true;
            var folder = Directory.CreateTempSubdirectory("OpenDub-").FullName;
            var path = Path.Combine(folder, Path.GetFileName(next.Url.LocalPath));
            try
            {
                UpdateStatus(L("Téléchargement…", "Downloading…"));
                using var download = await github.GetAsync(next.Url);
                download.EnsureSuccessStatusCode();
                using var file = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
                await download.Content.CopyToAsync(file);
                file.Position = 0;
                await VerifyUpdate(file, next.Hash, next.Size);
            }
            catch { UpdateStatus(L("Réessayer", "Retry update")); File.Delete(path); throw; }
            ready = true;
            Closed += (_, _) =>
            {
                try
                {
                    using var locked = File.OpenRead(path);
                    VerifyUpdate(locked, next.Hash, next.Size).GetAwaiter().GetResult();
                    Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, Verb = "runas", WorkingDirectory = folder });
                }
                catch { MessageBox.Show(L("Installation annulée ou impossible.", "Setup was cancelled or failed."), "OpenDub"); }
            };
            UpdateStatus(L("Mise à jour prête", "Update ready"));
            MessageBox.Show(this, L("Fermez OpenDub pour installer la mise à jour.", "Exit OpenDub to install the update."), "OpenDub");
            return;
        }
        catch
        {
            if (IsVisible && manual) MessageBox.Show(this, L("Mise à jour impossible. Vérifiez votre connexion et réessayez.", "Update failed. Check your connection and try again."), "OpenDub");
        }
        finally { checking = false; }
    }
}
#endif
