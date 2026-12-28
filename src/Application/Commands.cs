using System.Text.Json;
using HomeFlow.Domain;
using static HomeFlow.Domain.Rule;
namespace HomeFlow.Application;

public record Change(Guid Request, long Revision, string Action, JsonElement Data);
public record Operation(Household Home, Change Change, DateTimeOffset At, bool Admin)
{
    public T Parse<T>() where T : class => Change.Data.Deserialize<T>(JsonSerializerOptions.Web) ?? throw new Rule("invalid");
    public DateTime Local => Home.Local(At);
    public void Authorize() => Require(Admin, "locked");
}
public interface IModule
{
    IEnumerable<string> Actions { get; }
    void Apply(Operation op);
}

public sealed class TasksModule : IModule
{
    public IEnumerable<string> Actions => ["task", "update", "move", "equipment"];
    public record Transition(Guid Id, string Status);
    public record Edit(Guid Id, string Owner, string Blocked, int[] Checks);
    public void Apply(Operation op)
    {
        var home = op.Home;
        switch (op.Change.Action)
        {
            case "task": home.Add(op.Parse<Chore>()); break;
            case "equipment": home.Register(op.Parse<Equipment>()); break;
            case "update":
                var e = op.Parse<Edit>();
                home.Update(e.Id, e.Owner, e.Blocked, e.Checks);
                break;
            default:
                var t = op.Parse<Transition>();
                home.Move(t.Id, t.Status, op.Local, op.Admin);
                break;
        }
    }
}
public sealed class ShoppingModule : IModule
{
    public IEnumerable<string> Actions => ["item", "merge", "purchase"];
    public record Check(Guid Id, bool Bought, DateTimeOffset? Expected = null);
    public void Apply(Operation op)
    {
        if (op.Change.Action == "purchase")
        {
            var check = op.Parse<Check>();
            var item = op.Home.Items.Find(i => i.Id == check.Id) ?? throw new Rule("missing");
            Require(item.Bought == check.Expected || (check.Bought && item.Bought.HasValue), "conflict");
            op.Home.Buy(check.Id, op.At, check.Bought);
        }
        else op.Home.Shop(op.Parse<Item>(), op.Change.Action == "merge");
    }
}
public sealed class FamilyModule(IPins pins) : IModule
{
    public IEnumerable<string> Actions => ["preferences", "member", "reward", "pin"];
    public record Credential(string Name, string Pin);
    public void Apply(Operation op)
    {
        op.Authorize();
        var h = op.Home;
        switch (op.Change.Action)
        {
            case "preferences": h.Configure(op.Parse<Preferences>()); break;
            case "member": h.SaveMember(op.Parse<Member>()); break;
            case "pin":
                var c = op.Parse<Credential>();
                Require(h.People.Any(p => p.Name == c.Name));
                if (c.Pin == "")
                {
                    Require(h.Pins.Count > 1);
                    h.Pins.Remove(c.Name);
                }
                else
                {
                    Require(c.Pin.Length is >= 6 and <= 16 && c.Pin.All(char.IsAsciiDigit));
                    h.Pins[c.Name] = pins.Encode(c.Pin);
                }
                break;
            default: h.Redeem(op.At); break;
        }
    }
}
public sealed class FinanceModule : IModule
{
    public IEnumerable<string> Actions => ["account", "budget", "entry", "pay", "import"];
    public record Setting(string Name, decimal Amount = 0);
    public record Bill(Guid Id);
    public void Apply(Operation op)
    {
        op.Authorize();
        Require(op.Home.Settings.Finance, "disabled");
        var l = op.Home.Ledger;
        switch (op.Change.Action)
        {
            case "account": l.Account(op.Parse<Setting>().Name); break;
            case "budget":
                var b = op.Parse<Setting>();
                l.Budget(b.Name, b.Amount);
                break;
            case "pay": l.Pay(op.Parse<Bill>().Id); break;
            case "import":
                var entries = op.Parse<Entry[]>();
                Require(entries.Length is > 0 and <= 200);
                foreach (var entry in entries) l.Post(entry, op.Home.People);
                break;
            default: l.Post(op.Parse<Entry>(), op.Home.People); break;
        }
    }
}
