var dir = Directory.CreateTempSubdirectory().FullName;
try
{
    var v = dir + "/test.mp4";
    var p = Project.Load("examples/Signal.odub", v);
    if (p.words.Count != 7 || Project.X(p.words[1].inUs, 1400000) != 384)
        throw new Exception();
    p.words[1] = p.words[1] with
    {
        inUs = 1500000
    };
    p.Save(dir + "/copy.odub", v);
    if (Project.Load(dir + "/copy.odub", dir + "/copy.mp4").words[1].inUs != 1500000)
        throw new Exception();
    var bed = dir + "/reduced.mp4";
    File.Copy(v, bed);
    using (var atom = File.Open(bed, FileMode.Append))
        atom.Write([0, 0, 0, 8, 102, 114, 101, 101]); // MP4 free box
    var archive = dir + "/two.odub";
    p.Save(archive, v, bed);
    try
    {
        p.Save(archive, v, dir + "/missing.mp4");
        throw new Exception("Missing media accepted");
    }
    catch (FileNotFoundException) { }
    if (Directory.GetFiles(dir, "*.partial").Length != 0)
        throw new Exception("Partial save");
    var restored = Project.Load(archive, dir + "/master.mp4", out var track);
    if (restored.schemaVersion != 2 || !File.ReadAllBytes(track).SequenceEqual(File.ReadAllBytes(bed)))
        throw new Exception("Track lost");
    try
    {
        restored.Save(archive, dir + "/master.mp4");
        throw new Exception("Silent downgrade");
    }
    catch (InvalidOperationException) { }
    using (var zip = System.IO.Compression.ZipFile.Open(archive, System.IO.Compression.ZipArchiveMode.Update))
    {
        using var data = zip.GetEntry("media/reduced.mp4").Open();
        int first = data.ReadByte();
        data.Position = 0;
        data.WriteByte((byte)(first ^ 1));
    }
    try
    {
        Project.Load(archive, dir + "/bad.mp4", out _);
        throw new Exception("Corruption accepted");
    }
    catch (InvalidDataException) { }
    if (File.Exists(dir + "/bad.mp4") || File.Exists(dir + "/bad.reduced.mp4"))
        throw new Exception("Partial extraction");

    var style = new BandStyle(750, 576, 324, true, true);
    if (BandStyle.Read(style.Save()) != style || style.X(2200000, 2200000) != 576 || style.X(3200000, 2200000) != 1326)
        throw new Exception("Style");
    var custom = p with
    {
        layout = style.Save()
    };
    custom.Render(v, dir + "/custom.mp4", 0, fps: 24);
    var locked = p.words[0] with
    {
        locked = true
    };
    p.words[0] = locked;
    var merged = p.Merge([locked with { text = "wrong" }, new Word("fresh", 0, 10000, "a", "new")]);
    if (merged.Count != 2 || !merged.Contains(locked))
        throw new Exception("Lock");
    var session = new ReviewSession(true, true);
    System.Text.Json.JsonElement Call(string op, object body, bool approve = false)
    {
        var input = System.Text.Json.JsonSerializer.SerializeToElement(body);
        return System.Text.Json.JsonSerializer.SerializeToElement(session.Handle(p, op, input, (before, after) =>
        {
            if (!approve)
                return false;
            p.words[p.words.IndexOf(before)] = after;
            return true;
        }));
    }
    var scope = new ReviewSession(false, false);
    if (!Equals(scope.Handle(p, "list", default, null), "denied"))
        throw new Exception("Consent");
    var response = Call("list", new
    {
        fromUs = 0,
        toUs = 6000000,
        offset = 0,
        limit = 1
    });
    if (response.GetProperty("cues").GetArrayLength() != 1)
        throw new Exception("Page");
    string version = response.GetProperty("revision").GetString();
    var change = new
    {
        revision = version,
        id = p.words[1].id,
        text = "test",
        inUs = 1500000,
        outUs = 1700000,
        speaker = p.words[1].speaker
    };
    var denied = Call("propose", change).GetProperty("patchId").GetString();
    if (Call("apply", new
    {
        patchId = denied
    }).GetString() != "denied")
        throw new Exception("Rejected");
    var pending = Call("propose", change).GetProperty("patchId").GetString();
    session.Invalidate();
    if (Call("apply", new
    {
        patchId = pending
    }, true).GetString() != "conflict" || Call("propose", change).GetString() != "conflict")
        throw new Exception("Stale revision");
    version = Call("summary", new
    {
    }).GetProperty("revision").GetString();
    if (Call("propose", change with
    {
        revision = version,
        id = locked.id
    }).GetString() != "locked_or_missing")
        throw new Exception("Lock");
    var patch = Call("propose", change with
    {
        revision = version
    }).GetProperty("patchId").GetString();
    var saved = p.words[1];
    if (Call("apply", new
    {
        patchId = patch
    }, true).GetString() != "applied" || p.words[1].text != "test" || Call("apply", new
    {
        patchId = patch
    }, true).GetString() != "conflict")
        throw new Exception("Apply once");
    p.words[1] = saved;

    var audio = dir + "/reduced.m4a";
    File.WriteAllBytes(audio, [1, 2, 3]);
    archive = dir + "/recovery.odub";
    p.Save(archive, v, bed);
    p.Save(archive, v, audio);
    using (var cancellation = new CancellationTokenSource())
    {
        try
        {
            p.Save(archive, v, audio, cancellation.Token, _ => cancellation.Cancel());
            throw new Exception("Save not cancelled");
        }
        catch (OperationCanceledException) { }
        if (Directory.GetFiles(dir, "*.partial").Length != 0 || Project.Load(archive, dir + "/after-cancel.mp4").schemaVersion != 3)
            throw new Exception("Interrupted save");
    }
    using (var stopRead = new CancellationTokenSource())
    {
        try
        {
            Project.Load(archive, dir + "/stopped.mp4", out _, stopRead.Token, _ => stopRead.Cancel());
            throw new Exception("Open not cancelled");
        }
        catch (OperationCanceledException) { }
        if (File.Exists(dir + "/stopped.mp4"))
            throw new Exception("Partial open");
    }
    var old = Directory.GetFiles(dir, "recovery.odub.*.bak").Single();
    if (Project.Load(old, dir + "/old.mp4").schemaVersion != 2)
        throw new Exception("Recovery");
    var compact = Project.Load(archive, dir + "/compact.mp4", out var aac);
    if (compact.schemaVersion != 3 || !compact.words[0].locked || !File.ReadAllBytes(aac).SequenceEqual(File.ReadAllBytes(audio)))
        throw new Exception("Compact");
    var wav = dir + "/take.wav";
    var raw = new byte[1044];
    "RIFF"u8.CopyTo(raw);
    "WAVEfmt "u8.CopyTo(raw.AsSpan(8));
    "data"u8.CopyTo(raw.AsSpan(36));
    File.WriteAllBytes(wav, raw);
    var take = compact.Attach(wav, 100000, "a", locked.id);
    try
    {
        compact.Attach(wav, 200000, "a", locked.id);
        throw new Exception("Duplicate accepted");
    }
    catch (InvalidDataException) { }
    var bundle = dir + "/bundle.odub";
    compact.Save(bundle, v, aac);
    File.Delete(wav);
    var loaded = Project.Load(bundle, dir + "/bundle.mp4", out var restoredAudio);
    if (loaded.schemaVersion != 4 || restoredAudio == null || !File.ReadAllBytes(loaded.takes.Single().LocalFile).SequenceEqual(raw))
        throw new Exception("WAV not restored");
    File.AppendAllText(loaded.takes[0].LocalFile, "altered");
    try
    {
        loaded.Save(bundle, v, restoredAudio);
        throw new Exception("Changed take accepted");
    }
    catch (InvalidDataException) { }
    if (Project.Load(bundle, dir + "/safe.mp4").takes.Count != 1)
        throw new Exception("Unsafe replacement");


    var file = dir + "/unchanged.mp4";
    File.WriteAllText(file, "original");
    using (var stop = new CancellationTokenSource())
    {
        try
        {
            p.Render(v, file, 0, null, stop.Token, _ => stop.Cancel());
            throw new Exception("Cancellation");
        }
        catch (OperationCanceledException) { }
        if (File.ReadAllText(file) != "original")
            throw new Exception("Replaced");
    }
    if (args.Length == 1 && args[0] == "demo")
    {
        string RunFfmpeg(params string[] args)
        {
            var si = new System.Diagnostics.ProcessStartInfo(Project.Tool("ffmpeg")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, WorkingDirectory = dir };
            foreach (var arg in new[] { "-v", "error", "-nostdin" }.Concat(args))
                si.ArgumentList.Add(arg);
            using var proc = System.Diagnostics.Process.Start(si);
            var result = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit();
            if (proc.ExitCode != 0)
                throw new Exception("FFmpeg");
            return result.Trim();
        }
        RunFfmpeg("-f", "lavfi", "-i", "testsrc2=size=360x640:rate=30:duration=2", "-c:v", "libx264", "vertical.mp4");
        Project.New(2000000).Render(dir + "/vertical.mp4", dir + "/silent.mp4", 0);
        Console.WriteLine("OK portrait source without audio");
        var original = dir + "/dawn.mp4";
        var sample = Project.Load("examples/Dawn.odub", original);
        RunFfmpeg("-i", original, "-vn", "-af", "volume=0.1", "bed.m4a");
        RunFfmpeg("-ss", "0.5", "-i", original, "-t", "2", "-vn", "a.wav");
        RunFfmpeg("-ss", "4", "-i", original, "-t", "2", "-vn", "b.wav");
        sample.Attach(dir + "/a.wav", 500000, "a", null);
        sample.Attach(dir + "/b.wav", 4000000, "b", null);
        sample.Save(dir + "/dawn.odub", original, dir + "/bed.m4a");
        File.Delete(dir + "/a.wav");
        File.Delete(dir + "/b.wav");
        var reopened = Project.Load(dir + "/dawn.odub", dir + "/again.mp4", out var backing);
        reopened.Mix(dir + "/again.mp4", backing, reopened.takes, dir + "/dub.mp4", CancellationToken.None, _ => { });
        reopened.Render(dir + "/again.mp4", dir + "/reference.mp4", 3, gpu: true);
        reopened.Remix(dir + "/reference.mp4", backing, dir + "/paired.mp4", 3, CancellationToken.None);
        string Hash(string file, string track) => RunFfmpeg("-i", file, "-map", "0:" + track + ":0", "-c", "copy", "-f", "hash", "-");
        if (Hash("reference.mp4", "v") != Hash("paired.mp4", "v") || Hash("reference.mp4", "a") == Hash("paired.mp4", "a"))
            throw new Exception("Paired streams");
        Console.WriteLine("OK v4 audio + 2 takes, mix, matched video, distinct audio");
    }

    foreach (int d in new[] { 0, 3 })
        p.Render(v, Path.Combine(dir, "Signal" + d + ".mp4"), d);
}
finally { Directory.Delete(dir, true); }


if (args.Length == 2)
{
    var integration = Project.New(11000000);
    integration.words.AddRange(System.Text.Json.JsonSerializer.Deserialize<List<Word>>(File.ReadAllText(args[0])));
    integration.Render(args[1], Path.GetFullPath("Integration.mp4"), 0);
}
