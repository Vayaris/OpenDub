using System.Windows;
using System.IO;
using System.Security.Cryptography;
using System.Windows.Controls;
using System.Diagnostics;
partial class Studio
{
    async void InspectModels()
    {
        if (busy)
            return;
        Begin();
        try
        {
            string hub = Path.Combine(Data, "hf", "hub");
            string Model(string name, string revision) => Path.Combine(hub, "models--Systran--faster-whisper-" + name, "snapshots", revision, "model.bin");
            (string Name, string Path, string Hash)[] entries = [
               ("Whisper base",Model("base","ebe41f70d5b6dfa9166e2c581c45c9c0cfc57b66"),"d01c3014881c9c6f3133c182f3d2887eb6ca1c789a7538c5c007196857a0a6a9"),
          ("Whisper small",Model("small","536b0662742c02347bc0e980a01041f333bce120"),"3e305921506d8872816023e4c273e75d2419fb89b24da97b4fe7bce14170d671"),
          ("3D-Speaker",Path.Combine(Data,"speaker.onnx"),"98daf9bcf1c8abf3db374fec4c27a5eda7c58705bb3f180d057b085a72a88bb5"),
          ("HQ3",Path.Combine(Data,"HQ3.onnx"),"317554b07fe1ea5279a77f2b1520a41ea4b93432560c4ffd08792c30fddf9adc")
            ];
            var text = new List<string>();
            foreach (var entry in entries)
            {
                message.Text = "SHA-256 · " + entry.Name;
                if (!File.Exists(entry.Path))
                {
                    text.Add(entry.Name + "   ·   " + L("absent", "missing"));
                    continue;
                }
                await using var stream = File.OpenRead(entry.Path);
                var digest = Convert.ToHexString(await SHA256.HashDataAsync(stream, operation.Token));
                string result = digest.Equals(entry.Hash, StringComparison.OrdinalIgnoreCase) ? "OK" : L("fichier altéré", "modified");
                text.Add($"{entry.Name}    ·    {stream.Length / 1048576d:0} MiB    ·    {result}");
            }
            var drive = new DriveInfo(Path.GetPathRoot(temp));
            var ram = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1073741824d;
            text.Add("");
            text.Add($"CPU × {Environment.ProcessorCount}     ·     RAM ~ {ram:0.0} GiB");
            text.Add(L("Espace temporaire libre", "Free temp space") + $"    ·    {drive.AvailableFreeSpace / 1073741824d:0.0} GiB");
            if (p != null)
                text.Add(L("Décodage audio estimé", "Estimated audio decode") + $"    ·    {p.durationUs / 1e6 * 529200 / 1048576:0} MiB");
            var smi = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");
            if (File.Exists(smi))
            {
                var si = new ProcessStartInfo(smi, "--query-gpu=name,memory.free,driver_version --format=csv,noheader") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
                using var proc = Process.Start(si);
                var data = proc.StandardOutput.ReadToEndAsync();
                await proc.WaitForExitAsync(operation.Token);
                if (proc.ExitCode == 0)
                    text.Add((await data).Trim());
            }
            text.Add("");
            text.Add(L("Conseil CPU", "CPU suggestion") + "    ·    " + (ram >= 12 && Environment.ProcessorCount >= 8 ? "small" : "base"));
            var stack = new StackPanel { Margin = new(22) };
            stack.Children.Add(Caption(L("Modèles et matériel", "Models and hardware"), 21, "F4EFE7"));
            foreach (var line in text)
                stack.Children.Add(Caption(line, 14, "DEDAD2"));
            var report = new Window { Owner = this, Title = "OpenDub", Content = stack, Background = B("242320"), WindowStartupLocation = WindowStartupLocation.CenterOwner, SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize };
            Dark(report);
            Btn(stack, "OK", report.Close, true);
            Limit(report, stack);
            report.ShowDialog();
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { MessageBox.Show(e.Message, "OpenDub"); }
        finally { Finish(); }
    }
}
