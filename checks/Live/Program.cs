using System.Net;
using System.Security.Cryptography;

static void Check(bool truth, string label)
{
    if (!truth) throw new InvalidOperationException(label);
    Console.WriteLine("OK " + label);
}
using var timer = new CancellationTokenSource(TimeSpan.FromSeconds(60));
var ct = timer.Token;
Check(!LiveLink.Private(IPAddress.Parse("8.8.8.8")) && !LiveLink.Private(IPAddress.Any), "reject public and wildcard addresses");
for (int repeat = 0; repeat < 2; repeat++)
{
    string code = null;
    var hosting = LiveLink.Listen(IPAddress.Loopback, "scene", s => code = s, ct);
    var joining = LiveLink.Join(code, "scene", ct);
    await Task.WhenAll(hosting, joining);
    using var guest = await joining;
    using var host = await hosting;
    var when = host.HostTime + 3000;
    await host.Send(new("play", when, 4500000), ct);
    await Task.Delay(100, ct);
    var packet = await guest.Read(ct);
    Check(packet.op == "play" && packet.position == 4500000 && Math.Abs(packet.time - guest.HostTime - 2900) < 200, "scheduled GO after 100 ms delay");
    await guest.Send(new("role", value: "a"), ct);
    Check((await host.Read(ct)).value == "a", "role announcement");
    await host.Send(new("pause", host.HostTime, 5200000), ct);
    Check((await guest.Read(ct)).position == 5200000, "pause and seek");
    Console.WriteLine($"RTT {guest.RoundTrip} ms, offset {guest.ClockOffset} ms");
}
foreach (var test in new[] { "scene", "key", "pin" })
{
    string code = null;
    var h = LiveLink.Listen(IPAddress.Loopback, "scene", s => code = s, ct);
    if (test == "key") code = code[..^1] + (code[^1] == 'A' ? "B" : "A");
    if (test == "pin") { var f = code.Split(':'); f[3] = new string('F', 64); code = string.Join(':', f); }
    var g = LiveLink.Join(code, test == "scene" ? "other" : "scene", ct);
    try { await Task.WhenAll(h, g); } catch { }
    Check(g.IsFaulted && h.IsFaulted, "reject wrong " + test);
}
string folder = Directory.CreateTempSubdirectory("LiveCheck-").FullName;
string FileIn(string name) => Path.Combine(folder, name);
try
{
    var video = FileIn("video.mp4");
    var p = Project.Load("examples/Signal.odub", video);
    var line = p.Lines()[0];
    p.actors[line.speaker] = "Private";
    var media = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(video)));
    var copy = LivePack.ForActor(p, line.speaker);
    copy.Save(FileIn("Role.odub"), video);
    var actor = Project.Load(FileIn("Role.odub"), FileIn("role.mp4"));
    Check(actor.words.All(w => w.speaker == line.speaker) && actor.speakers.Count == 1 && actor.actors.Count == 0 &&
          actor.projectId == p.projectId && actor.takes.Count == 0, "role project roundtrip and privacy");
    for (int i = 1; i < 3; i++)
    {
        var wav = FileIn(i + ".wav");
        using (var outFile = new BinaryWriter(File.Create(wav)))
        {
            outFile.Write("RIFF"u8); outFile.Write(96036); outFile.Write("WAVEfmt "u8); outFile.Write(16);
            outFile.Write((short)1); outFile.Write((short)1); outFile.Write(48000); outFile.Write(96000);
            outFile.Write((short)2); outFile.Write((short)16); outFile.Write("data"u8); outFile.Write(96000);
            outFile.Write(i); outFile.Write(new byte[95996]);
        }
        actor.Attach(wav, line.inUs, line.speaker, line.id);
    }
    var bundle = FileIn("Return.odtakes");
    LivePack.Write(actor, line.speaker, actor.takes, media, bundle);
    var saved = p with { revision = p.revision + 4 };
    var review = LivePack.Read(saved, media, bundle, FileIn("accepted"));
    Check(review.matches.Count == 2 && saved.takes.Count == 0, "revision-safe preview with two variants");
    var edited = saved with { words = saved.words.Select(w => w.id == line.id ? w with { inUs = w.inUs + 1 } : w).ToList() };
    Check(LivePack.Read(edited, media, bundle, FileIn("conflict")).conflict == 2, "timing changes skipped");
    saved.takes.AddRange(review.matches);
    Check(LivePack.Read(saved, media, bundle, FileIn("dupes")).duplicate == 2, "repeated import deduplicated");
    try { LivePack.Read(saved with { projectId = "other" }, media, bundle, FileIn("wrong")); throw new Exception(); }
    catch (InvalidDataException) { Console.WriteLine("OK wrong project refused"); }
}
finally { Directory.Delete(folder, true); }
