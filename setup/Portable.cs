using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Diagnostics;
using System.Windows.Forms;
using System.Reflection;

[assembly: AssemblyTitle("OpenDub 1.0.0 Portable")]
[assembly: AssemblyVersion("1.0.0.0")]
class Portable
{
    static string Hash(Stream stream)
    {
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
    }

    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            var parent = AppDomain.CurrentDomain.BaseDirectory;
            var target = Path.Combine(parent, "OpenDub-v1.0.0-Portable");
            var app = Path.Combine(target, "OpenDub.exe");
            bool first = !Directory.Exists(target);
            if (first)
            {
                var stage = Path.Combine(parent, "OpenDub-" + Guid.NewGuid().ToString("N"));
                using (var data = Assembly.GetExecutingAssembly().GetManifestResourceStream("Payload"))
                {
                    if (Hash(data) != Package.Hash) throw new InvalidDataException("Package checksum mismatch.");
                    data.Position = 0;
                    using (var zip = new ZipArchive(data, ZipArchiveMode.Read))
                        zip.ExtractToDirectory(stage);
                }
                Directory.Move(stage, target);
            }
            else
            {
                using (var manifest = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Manifest")))
                {
                    string line;
                    while ((line = manifest.ReadLine()) != null)
                    {
                        var file = Path.Combine(target, line.Substring(66));
                        using (var stream = File.OpenRead(file))
                            if (Hash(stream) != line.Substring(0,64))
                                throw new IOException("Application files changed. Move the portable EXE into an empty folder and run it again. Keep your Data folder.");
                    }
                }
            }
            var arg = args.Length == 1 && (args[0] == "--en" || args[0] == "--fr") ? args[0] : "";
            Process.Start(new ProcessStartInfo(app,arg) { WorkingDirectory=target, UseShellExecute=false });
            return 0;
        }
        catch (Exception e)
        {
            MessageBox.Show(e.Message + "\n\nUse a short, writable folder for OpenDub Portable.", "OpenDub 1.0.0 Portable", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}
