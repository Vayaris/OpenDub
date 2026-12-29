using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

internal static class LivePack
{
    internal record Clip(string hash, string cue, long start, long anchor, string line);
    internal record ReturnSet(int version, string project, int revision, string media, string role, Clip[] clips);
    internal record Review(List<Take> matches, int duplicate, int conflict, int revision);

    public static Project ForActor(Project project, string role)
    {
        var words = project.words.Where(w => w.speaker == role).ToList();
        var ids = words.Select(w => w.id).ToHashSet();
        return Project.New(project.durationUs) with {
            projectId = project.projectId, revision = project.revision,
            speakers = new() { [role] = project.speakers[role] }, words = words,
            lineBreaks = project.lineBreaks.Where(ids.Contains).ToList()
        };
    }

    static string LineId(DialogueLine line) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            line.words.Select(w => new { w.id, w.text, w.inUs, w.outUs }))));

    const long MaxClip = 268435456;
    const long MaxBundle = 1073741824;
    public static void Write(Project p, string role, IReadOnlyList<Take> clips, string media, string path)
    {
        if (clips.Count is < 1 or > 100 || clips.Any(c => c.speaker != role || !p.takes.Contains(c)) ||
            clips.Sum(t => new FileInfo(t.LocalFile).Length) > MaxBundle) throw new InvalidDataException("1–100 WAV · 1 GiB");
        var lines = p.Lines().Where(x => x.speaker == role)
            .SelectMany(x => x.words.Select(w => (w.id, line: x))).ToDictionary(t => t.id, t => t.line);
        var data = clips.Select(t =>
        {
            if (t.cueId == null || !lines.TryGetValue(t.cueId, out var item)) throw new InvalidDataException("Missing cue ID");
            return new Clip(t.id, item.id, t.startUs, item.inUs, LineId(item));
        }).ToArray();
        var manifest = new ReturnSet(1, p.projectId, p.revision, media, role, data);
        string partial = path + "." + Guid.NewGuid().ToString("N") + ".partial";
        try
        {
            using (var zip = ZipFile.Open(partial, ZipArchiveMode.Create))
            {
                using (var output = zip.CreateEntry("return.json").Open()) JsonSerializer.Serialize(output, manifest);
                foreach (var t in clips)
                {
                    using var input = File.OpenRead(t.LocalFile);
                    if (input.Length is < 44 or > MaxClip || Convert.ToHexString(SHA256.HashData(input)).ToLowerInvariant() != t.id)
                        throw new InvalidDataException("Modified WAV");
                    input.Position = 0;
                    using var output = zip.CreateEntry(t.Asset, CompressionLevel.NoCompression).Open();
                    input.CopyTo(output);
                }
            }
            File.Move(partial, path);
        }
        finally { if (File.Exists(partial)) File.Delete(partial); }
    }

    public static Review Read(Project p, string media, string path, string staging)
    {
        using var zip = ZipFile.OpenRead(path);
        var meta = zip.GetEntry("return.json");
        if (zip.Entries.Count is < 2 or > 101 || meta == null || meta.Length is <= 0 or > 262144) throw new InvalidDataException();
        ReturnSet bundle;
        using (var input = meta.Open())
        {
            byte[] data = new byte[meta.Length];
            input.ReadExactly(data);
            if (input.ReadByte() != -1) throw new InvalidDataException();
            bundle = JsonSerializer.Deserialize<ReturnSet>(data);
        }
        if (bundle is not {version: 1, clips: { Length: >= 1 and <= 100 }} || bundle.project != p.projectId ||
            bundle.media != media || !p.speakers.ContainsKey(bundle.role) || zip.Entries.Count != 1 + bundle.clips.Length ||
            zip.Entries.Sum(e => e.Length) > MaxBundle + 262144) throw new InvalidDataException("Project / video / role");
        var lines = p.Lines().Where(x => x.speaker == bundle.role).ToDictionary(l => l.id);
        int conflict = 0, duplicate = 0;
        var copy = p with { takes = [..p.takes] };
        var accepted = new List<Take>();
        foreach (var c in bundle.clips)
        {
            if (c?.hash?.Length != 64 || !c.hash.All(Uri.IsHexDigit) || c.cue == null || c.start < 0 || c.start >= p.durationUs)
                throw new InvalidDataException();
            if (copy.takes.Any(t => t.id == c.hash)) { duplicate++; continue; }
            if (!lines.TryGetValue(c.cue, out var line) || c.anchor != line.inUs || c.line != LineId(line))
            {
                conflict++;
                continue;
            }
            var wav = zip.GetEntry($"takes/{c.hash}.wav");
            if (wav == null || wav.Length is < 44 or > MaxClip) throw new InvalidDataException();
            Directory.CreateDirectory(staging);
            string file = Path.Combine(staging, $"Dub-{c.hash[..10]}-{accepted.Count + 1}.wav");
            using (var input = wav.Open())
            using (var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write))
            {
                byte[] buffer = new byte[65536];
                int n;
                while ((n = input.Read(buffer)) > 0)
                {
                    if (output.Position + n > wav.Length) throw new InvalidDataException();
                    output.Write(buffer, 0, n);
                }
                if (output.Length != wav.Length) throw new InvalidDataException();
            }
            var item = copy.Attach(file, c.start, bundle.role, c.cue);
            if (item.id != c.hash || item.durationUs <= 0) throw new InvalidDataException("WAV");
            accepted.Add(item);
        }
        return new(accepted, duplicate, conflict, bundle.revision);
    }
}
