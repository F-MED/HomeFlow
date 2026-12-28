using HomeFlow.Domain;
using static HomeFlow.Domain.Rule;
namespace HomeFlow.Application;

public record Access(string Name, string Pin);
public interface IBackupStatus { string? Last(string target); }
public sealed class Workspace(IStore store, IUpdates updates, IPins pins, TimeProvider clock, IEnumerable<IModule> modules, IBackupStatus status)
{
    readonly Dictionary<string, IModule> routes = modules.SelectMany(m => m.Actions.Select(a => (a, m))).ToDictionary(x => x.a, x => x.m);
    public bool Verify(Household h, Access login) => h.Pins.TryGetValue(login.Name, out var hash) && pins.Check(login.Pin, hash);
    public async Task<object> View(Access? login)
    {
        var h = await store.Read();
        var admin = login != null;
        if (admin) Require(Verify(h, login!), "locked");
        return new
        {
            h.Revision,
            h.Settings,
            h.People,
            h.Tasks,
            h.Items,
            h.Equipment,
            h.Prizes,
            h.Balance,
            now = h.Local(clock.GetUtcNow()),
            admins = admin ? h.Pins.Keys.ToArray() : null,
            backup = admin ? new { local = status.Last("local"), drive = status.Last("drive") } : null,
            ledger = admin && h.Settings.Finance ? h.Ledger : null
        };
    }
    public async Task Execute(Change change, Access? login)
    {
        var h = await store.Read();
        Require(change.Request != Guid.Empty && routes.ContainsKey(change.Action));
        var admin = login != null;
        if (admin) Require(Verify(h, login!), "locked");
        if (h.Applied.Contains(change.Request)) return;
        Require(change.Revision == h.Revision, "conflict");
        routes[change.Action].Apply(new(h, change, clock.GetUtcNow(), admin));
        h.Applied.Add(change.Request);
        if (h.Applied.Count > 2048) h.Applied.RemoveAt(0);
        Require(await store.Save(h, h.Revision), "conflict");
        await updates.Notify();
    }
}

public static class Starter
{
    public static Household Create(IPins pins, string pin, bool demo, DateTimeOffset at)
    {
        var h = new Household();
        var owner = demo ? "Fábio" : "Admin";
        h.SaveMember(new(owner));
        h.Pins[owner] = pins.Encode(pin);
        if (!demo) return h;
        h.SaveMember(new("Ana"));
        h.SaveMember(new("Léo", Review: true));
        var date = h.Local(at).Date;
        h.Add(new("Tirar o lixo", "Léo", date.AddHours(18), "Cozinha", Every: 2, Rotation: ["Léo", "Ana", "Fábio"]));
        h.Add(new("Dobrar as roupas", "Fábio", date.AddHours(19), "Lavanderia", 10));
        h.Add(new("Lavar a louça", "Ana", date.AddHours(17.5), "Cozinha", 10));
        h.Move(h.Tasks[^1].Id, "doing", date, false);
        h.Add(new("Regar as plantas", "Fábio", date.AddHours(16), "Varanda"));
        h.Move(h.Tasks[^1].Id, "done", date.AddHours(16), false);
        h.Add(new("Dar ração ao Bento", "Léo", date.AddHours(15), "Sala"));
        h.Move(h.Tasks[^1].Id, "done", date.AddHours(15), false);
        for (int n = 1; n <= 9; n++)
        {
            h.Add(new(n % 2 == 0 ? "Arrumar a sala" : "Cuidar do jardim", n % 2 == 0 ? "Léo" : "Ana", date.AddDays(-n), "Casa", n == 9 ? 10 : 20));
            h.Move(h.Tasks[^1].Id, "done", date.AddDays(-n), false);
        }
        h.Register(new("Ar-condicionado", "Limpar filtro", date.AddDays(3).AddHours(10), 90));
        foreach (var (name, q, u) in new[] { ("Leite", 2, "L"), ("Ovos", 12, "un"), ("Banana", 1, "kg"), ("Detergente", 1, "un") })
            h.Shop(new(Guid.NewGuid(), name, q, u, name == "Detergente" ? "Limpeza" : "Mercado"));
        return h;
    }
}
