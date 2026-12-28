using static HomeFlow.Domain.Rule;
namespace HomeFlow.Domain;

public record Chore(string Title, string Owner, DateTime Due, string Room = "Casa", int Xp = 5,
    string Priority = "normal", DateTime? Start = null, int Every = 0, string Cycle = "fixed",
    string[]? Rotation = null, string[]? Checklist = null, string Notes = "", string Blocked = "",
    Guid? Photo = null)
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Status { get; init; } = "todo";
    public DateTime? Closed { get; init; }
    public Guid? Previous { get; init; }
    public Guid? EquipmentId { get; init; }
    public int[] Checked { get; init; } = [];
}

public static class Board
{
    public static Chore Find(this Household h, Guid id) => h.Tasks.Find(x => x.Id == id) ?? throw new Rule("missing");
    public static void Add(this Household h, Chore t, bool inbox = false)
    {
        Require(t.Xp is 5 or 10 or 20 && t.Priority is "normal" or "high" && t.Every is >= 0 and <= 3650);
        Require(t.Due.Year is >= 2000 and <= 9900 && (t.Start == null || t.Start <= t.Due) && t.Cycle is "fixed" or "after");
        Require(t.Owner == "" || h.People.Any(p => p.Name == t.Owner));
        Require((t.Rotation ?? []).All(n => h.People.Any(m => m.Name == n)));
        Require(t.Notes.Length <= 2000 && t.Blocked.Length <= 120 && (t.Checklist ?? []).Length <= 30);
        h.Tasks.Add(t with
        {
            Id = Guid.NewGuid(),
            Title = Text(t.Title, 140),
            Room = Text(t.Room, 50),
            Checklist = (t.Checklist ?? []).Select(s => Text(s)).ToArray(),
            Checked = [],
            Status = inbox ? "inbox" : "todo",
            Closed = null,
            Previous = null,
            EquipmentId = null
        });
    }
    public static void Update(this Household h, Guid id, string owner, string reason, int[] checks)
    {
        var t = h.Find(id);
        Require(t.Status is "todo" or "doing" or "inbox");
        Require(owner == "" || h.People.Any(p => p.Name == owner));
        Require(reason.Length <= 120 && checks.All(i => i >= 0 && i < t.Checklist!.Length));
        h.Tasks[h.Tasks.IndexOf(t)] = t with { Owner = owner, Blocked = reason, Checked = checks.Distinct().ToArray() };
    }
    public static void Move(this Household h, Guid id, string target, DateTime now, bool admin)
    {
        var t = h.Find(id);
        Require(target is "todo" or "doing" or "done" or "skip");
        if (target == t.Status) return;
        if (t.Status == "review") Require(admin, "locked");
        if (t.Status is "done" or "skip")
        {
            Require(target == "todo");
            var next = h.Tasks.Find(c => c.Previous == id);
            if (next != null)
            {
                Require(next.Status == "todo", "successor");
                h.Tasks.Remove(next);
            }
        }
        if (target == "done")
        {
            Require(t.Blocked == "" && t.Checked.Length == t.Checklist!.Length, "blocked");
            if (h.Settings.Approval && !admin && h.People.Any(p => p.Name == t.Owner && p.Review)) target = "review";
        }
        var closed = target is "done" or "skip";
        h.Tasks[h.Tasks.IndexOf(t)] = t with { Status = target, Closed = closed ? now : null };
        if (!closed || t.Every == 0) return;
        var due = t.Cycle == "after" && target == "done" ? now.AddDays(t.Every) : t.Due.AddDays(t.Every);
        if (due <= now) due = due.AddDays((Math.Floor((now - due).TotalDays / t.Every) + 1) * t.Every);
        string owner = t.Owner;
        if (h.Settings.Rotation && t.Rotation is { Length: > 0 } names)
        {
            int i = Array.IndexOf(names, t.Owner);
            owner = Enumerable.Range(1, names.Length).Select(n => names[(i + n) % names.Length])
                .FirstOrDefault(n => h.People.Any(p => p.Name == n && !p.Away)) ?? "";
        }
        h.Tasks.Add(t with
        {
            Id = Guid.NewGuid(),
            Previous = id,
            Owner = owner,
            Due = due,
            Start = t.Start + (due - t.Due),
            Closed = null,
            Status = "todo",
            Checked = [],
            Blocked = ""
        });
    }
}
