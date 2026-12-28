using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

partial class Studio
{
    CancellationTokenSource access;
    ReviewSession review;
    Button connect, more;
    void Revoke()
    {
        access?.Cancel();
        access = null;
        review = null;
        if (connect != null)
            connect.Content = "MCP";
        if (more != null)
            more.Content = "•••";
    }
    async void Authorize()
    {
        if (access != null)
        {
            Revoke();
            return;
        }
        if (p == null || busy)
            return;
        var description = L("Autoriser un client local à consulter les compteurs du projet ? Le client peut transmettre les informations à un service distant. Cliquez à nouveau sur MCP pour couper l’accès.", "Allow a local client to read project counts? The client may send information to a remote service. Click MCP again to disconnect.");
        bool Ask(string text) => MessageBox.Show(this, text, "OpenDub · MCP", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
        if (!Ask(description))
            return;
        bool words = Ask(L("Autoriser aussi le texte par plages de 60 secondes maximum ?", "Also allow text in ranges of up to 60 seconds?"));
        bool changes = words && Ask(L("Autoriser les propositions de correction ? Chaque application demandera confirmation.", "Allow edit proposals? Every change needs approval."));
        using var scope = new CancellationTokenSource();
        access = scope;
        more.Content = "MCP •";
        review = new ReviewSession(words, changes);
        connect.Content = L("MCP · couper", "MCP · stop");
        var token = scope.Token;
        try
        {
            using var pipe = new NamedPipeServerStream("OpenDub.Preview.Editor", PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await pipe.WaitForConnectionAsync(token);
            token.ThrowIfCancellationRequested();
            if (!Ask(L("Un client Windows local demande la connexion maintenant. Est-ce celui que vous venez de lancer ?", "A local Windows client is connecting now. Is this the client you just started?")))
                return;
            using var reader = new StreamReader(pipe, Encoding.UTF8);
            using var writer = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true };
            var session = Guid.NewGuid().ToString("N");
            await writer.WriteLineAsync(session);
            while (!token.IsCancellationRequested)
            {
                var line = await reader.ReadLineAsync(token);
                if (line == null || line.Length > 12000 || token.IsCancellationRequested)
                    break;
                object response;
                try
                {
                    using var doc = JsonDocument.Parse(line);
                    var data = doc.RootElement;
                    if (data.GetProperty("session").GetString() != session)
                        break;
                    response = busy ? "busy" : review.Handle(p, data.GetProperty("op").GetString(), data.GetProperty("body"), (before, after) =>
                    {
                        string Show(Word w) => $"{w.speaker}   {w.inUs / 1e6:0.000} – {w.outUs / 1e6:0.000} s\n{w.text}";
                        if (!Ask(L("Appliquer cette correction ?", "Apply this change?") + "\n\n" + Show(before) + "\n\n→\n" + Show(after)) || token.IsCancellationRequested)
                            return false;
                        Remember();
                        p.words[p.words.IndexOf(before)] = after;
                        Refresh();
                        list.SelectedItem = after;
                        return true;
                    });
                }
                catch (JsonException) { response = "invalid_json"; }
                catch (ArgumentException) { response = "invalid_arguments"; }
                catch (KeyNotFoundException) { response = "missing_field"; }
                if (!token.IsCancellationRequested)
                    await writer.WriteLineAsync(JsonSerializer.Serialize(response));
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { if (!token.IsCancellationRequested) MessageBox.Show(e.Message, "OpenDub · MCP"); }
        finally { if (access == scope) Revoke(); }
    }
}
