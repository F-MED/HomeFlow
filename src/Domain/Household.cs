namespace HomeFlow.Domain;

public sealed class Rule(string code) : Exception(code)
{
    public static void Require(bool condition, string code = "invalid")
    {
        if (!condition) throw new Rule(code);
    }
    public static string Text(string? value, int max = 100)
    {
        Require(!string.IsNullOrWhiteSpace(value) && value.Length <= max && !value.Contains('\0'));
        return value!.Trim();
    }
}

public record Member(string Name, string Locale = "pt-BR", bool Away = false, bool Review = false);
public record Preferences(string Name = "HomeFlow", string Zone = "America/Sao_Paulo",
    bool Rotation = false, bool Approval = false, bool Finance = false,
    int Goal = 250, string Reward = "Noite de cinema", string Wake = "HomeFlow", string Logo = "House",
    string Nickname = "Família", int Dim = 22, int Blank = 0, int Rise = 7);
public record Prize(Guid Id, string Name, int Cost, DateTimeOffset At);
public sealed class Household
{
    public long Revision { get; set; }
    public Preferences Settings { get; set; } = new();
    public List<Member> People { get; init; } = [];
    public List<Chore> Tasks { get; init; } = [];
    public List<Item> Items { get; init; } = [];
    public List<Equipment> Equipment { get; init; } = [];
    public List<Prize> Prizes { get; init; } = [];
    public Ledger Ledger { get; init; } = new();
    public Dictionary<string, string> Pins { get; init; } = [];
    public Dictionary<string, string> Messages { get; init; } = [];
    public List<Guid> Applied { get; init; } = [];
    public int Earned => Tasks.Where(t => t.Status == "done").Sum(t => t.Xp);
    public int Balance => Earned - Prizes.Sum(p => p.Cost);
    public DateTime Local(DateTimeOffset now) => TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(Settings.Zone)).DateTime;
    public void Configure(Preferences p)
    {
        Rule.Require(p.Goal is > 0 and <= 100000 && p.Dim is >= 0 and <= 23 && p.Blank is >= 0 and <= 23 && p.Rise is >= 0 and <= 23);
        Rule.Require(TimeZoneInfo.TryFindSystemTimeZoneById(p.Zone, out _));
        Rule.Require(p.Approval || Tasks.All(t => t.Status != "review"), "pending");
        Rule.Require(p.Logo is "House" or "Heart" or "Star");
        Settings = p with { Name = Rule.Text(p.Name, 30), Reward = Rule.Text(p.Reward, 60), Wake = Rule.Text(p.Wake, 30), Nickname = Rule.Text(p.Nickname, 30) };
    }
    public void SaveMember(Member m)
    {
        var name = Rule.Text(m.Name, 32);
        Rule.Require(m.Locale is "en" or "pt-BR");
        var index = People.FindIndex(x => x.Name == name);
        if (index < 0) People.Add(m with { Name = name });
        else People[index] = m;
    }
    public void Redeem(DateTimeOffset at)
    {
        Rule.Require(Balance >= Settings.Goal, "points");
        Prizes.Add(new(Guid.NewGuid(), Settings.Reward, Settings.Goal, at));
    }
}
