using System.Text.Json;

public sealed class ReviewSession(bool textAllowed, bool changesAllowed)
{
    string revision = Guid.NewGuid().ToString("N");
    (string id, Word before, Word after)? proposal;
    public void Invalidate()
    {
        revision = Guid.NewGuid().ToString("N");
        proposal = null;
    }
    public object Handle(Project p, string op, JsonElement args, Func<Word, Word, bool> accept)
    {
        if (op == "summary")
            return new
            {
                revision,
                p.durationUs,
                count = p.words.Count,
                locked = p.words.Count(w => w.locked),
                textAllowed,
                changesAllowed
            };
        if (!textAllowed)
            return "denied";
        string Str(string key) => args.GetProperty(key).GetString();
        long Num(string key) => args.GetProperty(key).GetInt64();
        if (op == "list")
        {
            long from = Num("fromUs"), to = Num("toUs");
            int offset = args.GetProperty("offset").GetInt32(), limit = args.GetProperty("limit").GetInt32();
            if (from < 0 || to <= from || to - from > 60000000 || offset < 0 || limit is < 1 or > 100)
                return "invalid_range";
            var cues = p.words.Where(w => w.outUs > from && w.inUs < to).OrderBy(w => w.inUs).Skip(offset).Take(limit)
               .Select(w => new { w.id, w.inUs, w.outUs, w.speaker, w.locked, text = w.text[..Math.Min(w.text.Length, 500)] }).ToArray();
            return new
            {
                revision,
                cues
            };
        }
        if (!changesAllowed)
            return "denied";
        if (op == "propose")
        {
            if (Str("revision") != revision)
                return "conflict";
            var old = p.words.FirstOrDefault(w => w.id == Str("id"));
            if (old == null || old.locked)
                return "locked_or_missing";
            var next = old with
            {
                text = Str("text")?.Trim(),
                speaker = Str("speaker"),
                inUs = Num("inUs"),
                outUs = Num("outUs")
            };
            if (next.text?.Length is null or < 1 or > 300 || next.text.Any(char.IsControl) || !p.speakers.ContainsKey(next.speaker) || next.inUs < 0 || next.outUs <= next.inUs || next.outUs > p.durationUs)
                return "invalid_edit";
            var patchId = Guid.NewGuid().ToString("N");
            proposal = (patchId, old, next);
            return new
            {
                patchId,
                before = old,
                after = next
            };
        }
        if (op == "apply")
        {
            if (proposal is not { } patch || patch.id != Str("patchId") || !p.words.Contains(patch.before))
                return "conflict";
            proposal = null;
            if (!accept(patch.before, patch.after))
                return "denied";
            Invalidate();
            return "applied";
        }
        return "unknown";
    }
}
