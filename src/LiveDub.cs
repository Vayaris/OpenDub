using Microsoft.Win32;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

partial class Studio
{
    Action<long> LiveCue { get; set; }
    Window liveWindow;

    void LiveDub()
    {
        if (p == null || busy || StudioCapturing || studioOpen) return;
        if (liveWindow != null) { liveWindow.Activate(); return; }
        var originalVideo = video;
        string originalId = p.projectId, digest = null;
        bool Same() => !atHome && p?.projectId == originalId && video == originalVideo;
        var panel = new StackPanel { Margin = new(21, 14, 21, 18) };
        var dialog = liveWindow = new Window {
            Owner = this, Title = "Live Dub · " + L("Expérimental", "Experimental"), Width = 500,
            Height = Math.Min(685, SystemParameters.WorkArea.Height * .85), MinWidth = 390, MinHeight = 340,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = B("201F1D"), Foreground = Brushes.White,
            Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
        };
        Dark(dialog);
        TextBlock Text(string text, int size = 14, string color = "D1CABC")
        {
            var block = Caption(text, size, color);
            block.TextWrapping = TextWrapping.Wrap;
            panel.Children.Add(block);
            return block;
        }
        WrapPanel Row()
        {
            var row = new WrapPanel { Margin = new(0, 3, 0, 3) };
            panel.Children.Add(row);
            return row;
        }
        Text(L("Mon rôle", "My role"), 18, "F8F3EA");
        var role = Choice(175, p.speakers.Values.ToArray());
        var ids = p.speakers.Keys.ToArray();
        role.SelectedIndex = Math.Max(0, Array.IndexOf(ids, selected?.speaker));
        string Role() => ids[role.SelectedIndex];
        var cast = Row();
        cast.Children.Add(role);
        Btn(cast, L("Studio local", "Local studio"), () =>
        {
            if (!Same() || busy || studioOpen) return;
            var at = media.Position.Ticks / 10;
            var lines = p.Lines().Where(x => x.speaker == Role()).ToList();
            var line = lines.FirstOrDefault(x => x.outUs > at) ?? lines.FirstOrDefault();
            if (line == null) throw new InvalidOperationException(L("Aucune réplique pour ce rôle.", "This role has no lines."));
            list.SelectedItem = line.words[0];
            Takes();
        });
        Text(L("Répétition à deux", "Two-person rehearsal"), 18, "F8F3EA");
        Text(L("Même projet et même vidéo sur les deux PC. Réseau local privé uniquement. L’organisateur contrôle la lecture. Aucun son ni média transmis. Gardez Discord ouvert pour parler.",
               "Open the same project and video on both PCs. Trusted private LAN only. The host controls playback. No audio or media is sent. Keep Discord open to talk."), 13);
        var hosts = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(a => a.Address)
            .Where(ip => LiveLink.Private(ip) && !IPAddress.IsLoopback(ip)).Distinct().Prepend(IPAddress.Loopback).ToArray();
        var network = Row();
        var ip = Choice(178, hosts.Select(x => IPAddress.IsLoopback(x) ? L("Ce PC uniquement", "This PC only") : x.ToString()).ToArray());
        network.Children.Add(ip);
        var invite = new TextBox { Margin = new(4), MaxLength = 180, Padding = new(8,6,8,6), ToolTip = L("Invitation privée", "Private invitation") };
        var connection = new WrapPanel();
        var shared = new WrapPanel { Visibility = Visibility.Collapsed };
        var info = Caption("", 14, "E6B572");
        info.TextWrapping = TextWrapping.Wrap;
        var peer = Caption("", 13);
        var life = new CancellationTokenSource();
        CancellationTokenSource session = null;
        LiveLink link = null;
        long serial = 0;
        bool linking = false;
        async Task<string> MediaHash()
        {
            if (digest != null) return digest;
            using var input = File.OpenRead(originalVideo);
            return digest = Convert.ToHexString(await SHA256.HashDataAsync(input, life.Token));
        }
        void Disconnect()
        {
            serial++;
            var old = session;
            session = null;
            old?.Cancel();
            link?.Dispose();
            link = null;
            linking = false;
            connection.Visibility = network.Visibility = Visibility.Visible;
            shared.Visibility = Visibility.Collapsed;
            invite.Clear();
            invite.IsReadOnly = false;
            info.Text = L("Session fermée.", "Session closed.");
            peer.Text = "";
        }
        async Task Send(LiveLink.Packet data)
        {
            var target = link;
            if (target == null) return;
            try { await target.Send(data, session.Token); }
            catch { if (link == target) Disconnect(); }
        }
        async Task Apply(LiveLink.Packet packet)
        {
            if (!Same() || busy || StudioCapturing || link == null) return;
            long turn = ++serial;
            long remaining = packet.time - link.HostTime;
            if (packet.position < 0 || packet.position > p.durationUs || remaining > 5000 || remaining < -5000)
                throw new InvalidDataException("Timeline");
            if (studioOpen)
            {
                if (packet.op == "play") LiveCue?.Invoke(Environment.TickCount64 + Math.Max(0, remaining));
                return;
            }
            Pause();
            loop.IsChecked = false;
            speed.SelectedIndex = 0;
            Jump(packet.position / 1e6);
            if (packet.op == "pause") { info.Text = "Pause"; return; }
            var token = session.Token;
            while (remaining > 0)
            {
                info.Text = L("Départ dans ", "Starting in ") + Math.Ceiling(remaining / 1000d) + " s";
                await Task.Delay((int)Math.Min(remaining, 100), token);
                if (turn != serial || link == null) return;
                remaining = packet.time - link.HostTime;
            }
            if (!Same() || busy || studioOpen || StudioCapturing || !IsEnabled) return;
            if (remaining < -80) Jump(packet.position / 1e6 - remaining / 1000d);
            if (!play) Toggle();
            info.Text = L("Lecture synchronisée", "Synchronized playback");
        }
        async void RunCommand(LiveLink.Packet data, bool send)
        {
            try
            {
                if (send) await Send(data);
                if (link != null) await Apply(data);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Disconnect(); info.Text = ex.Message; }
        }
        void HostCommand(bool start)
        {
            if (link?.Host != true || busy || !Same() || studioOpen) return;
            var position = Math.Clamp(media.Position.Ticks / 10, 0, p.durationUs);
            RunCommand(new(start ? "play" : "pause", link.HostTime + (start ? 3000 : 0), position), true);
        }
        var go = Btn(shared, L("Départ · 3 s", "Start · 3 s"), () => HostCommand(true), true);
        var pause = Btn(shared, L("Pause / recaler", "Pause / align"), () => HostCommand(false));
        Btn(shared, L("Quitter", "Leave"), Disconnect);
        async void Connect(bool host)
        {
            if (linking || busy || !Same()) return;
            bool consent = MessageBox.Show(dialog, host ?
                L("Ouvrir une session privée de 10 minutes sur l’adresse choisie ? Partagez l’invitation uniquement avec votre partenaire.",
                  "Listen for one guest for 10 minutes on the chosen address? Only share the invitation with your partner.") :
                L("Autoriser cet organisateur à piloter la lecture ? Le micro reste sous votre contrôle.",
                  "Allow this host to control playback? You keep control of the microphone."),
                "Live Dub", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
            if (!consent) return;
            var address = hosts[ip.SelectedIndex];
            var code = invite.Text;
            using var current = CancellationTokenSource.CreateLinkedTokenSource(life.Token);
            var token = current.Token;
            session = current;
            linking = true;
            connection.Visibility = network.Visibility = Visibility.Collapsed;
            shared.Visibility = Visibility.Visible;
            go.Visibility = pause.Visibility = Visibility.Collapsed;
            invite.IsReadOnly = true;
            info.Text = L("Vérification de la vidéo…", "Checking video…");
            string error = null;
            try
            {
                var scene = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(
                    originalId + "/" + await MediaHash())));
                token.ThrowIfCancellationRequested();
                var partner = host ? await LiveLink.Listen(address, scene, text =>
                {
                    invite.Text = text;
                    invite.Focus();
                    invite.SelectAll();
                    info.Text = L("Copiez l’invitation privée avec Ctrl+C.", "Copy the private invitation with Ctrl+C.");
                }, token) : await LiveLink.Join(code, scene, token);
                if (token.IsCancellationRequested) { partner.Dispose(); return; }
                link = partner;
                invite.Clear();
                if (host) go.Visibility = pause.Visibility = Visibility.Visible;
                info.Text = host ? L("Partenaire connecté", "Partner connected") : L("Connecté · ", "Connected · ") + partner.RoundTrip + " ms";
                await partner.Send(new("role", value: Role()), token);
                while (!token.IsCancellationRequested)
                {
                    var packet = await partner.Read(token);
                    if (token.IsCancellationRequested || !Same()) return;
                    if (packet.op == "role")
                        peer.Text = L("Partenaire · ", "Partner · ") + (packet.value != null && p.speakers.TryGetValue(packet.value, out var label) ? label : "—");
                    else if (!host && packet.op is "play" or "pause") RunCommand(packet, false);
                    else throw new InvalidDataException();
                    await Task.Delay(20, token);
                }
            }
            catch (Exception ex)
            {
                if (!token.IsCancellationRequested)
                    error = L("Connexion interrompue. Vérifiez le réseau, le projet et l’invitation. ", "Connection ended. Check network, project and invitation. ") + ex.Message;
            }
            finally
            {
                if (session == current) { Disconnect(); if (error != null) info.Text = error; }
            }
        }
        role.SelectionChanged += async (_, _) => { if (role.SelectedIndex >= 0) await Send(new("role", value: Role())); };
        Btn(network, L("Créer un salon", "Host session"), () => Connect(true), true);
        panel.Children.Add(invite);
        panel.Children.Add(connection);
        Btn(connection, L("Rejoindre par invitation", "Join by invitation"), () => Connect(false));
        panel.Children.Add(shared);
        panel.Children.Add(info);
        panel.Children.Add(peer);
        Text(L("Échange par fichiers", "File exchange"), 18, "F8F3EA");
        Text(L("Envoyez un projet par rôle, puis récupérez les prises. Aucun transfert automatique.",
               "Share one role project, then collect takes. No automatic transfer."), 13);
        var files = Row();
        var report = Text("", 13, "E6B572");
        Btn(files, L("Projet du rôle", "Role project"), () => Exchange(0));
        Btn(files, L("Envoyer les prises", "Package takes"), () => Exchange(1));
        Btn(files, L("Importer", "Import"), () => Exchange(2));
        async void Exchange(int mode)
        {
            if (!Same() || busy || studioOpen || linking) { report.Text = L("Quittez la session avant l’échange.", "Leave the session before file exchange."); return; }
            try
            {
                var roleId = Role();
                await ExchangeLiveFiles(dialog, mode, roleId, report, MediaHash);
            }
            catch (Exception ex) { report.Text = ex.Message; }
        }
        var watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        watch.Tick += (_, _) => { if (!Same() && dialog.IsVisible) dialog.Close(); };
        watch.Start();
        dialog.Closed += (_, _) =>
        {
            watch.Stop();
            life.Cancel();
            Disconnect();
            life.Dispose();
            liveWindow = null;
        };
        dialog.Show();
    }
}

