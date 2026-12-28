global using Xunit;
global using HomeFlow.Domain;
global using HomeFlow.Application;
global using HomeFlow.Infrastructure;
global using System.Text.Json;
global using System.Net.Http.Json;
namespace HomeFlow.Tests;

public class Rules
{
    readonly Household h = new();
    readonly DateTime now = new(2026, 6, 1, 8, 0, 0);
    Chore Sample => new("Clean", "A", now);
    public Rules() { h.SaveMember(new("A")); h.SaveMember(new("B", Away: true)); h.SaveMember(new("C", Review: true)); }
    [Fact]
    public void RotateAcrossAvailablePeopleAndUndoExactlyOnce()
    {
        h.Configure(new(Rotation: true, Goal: 5));
        h.Add(Sample with { Every = 7, Rotation = ["A", "B", "C"], Start = now.AddDays(-1), Checklist = ["Wipe"] });
        var id = h.Tasks[0].Id;
        Assert.Throws<Rule>(() => h.Move(id, "done", now, false));
        h.Update(id, "A", "", [0]);
        h.Move(id, "done", now.AddDays(15), false);
        h.Move(id, "done", now.AddDays(15), false);
        Assert.Equal(5, h.Balance);
        Assert.Equal("C", h.Tasks[1].Owner);
        Assert.Equal(now.AddDays(20), h.Tasks[1].Start);
        h.Move(id, "todo", now, false);
        Assert.Single(h.Tasks);
        Assert.Equal(0, h.Balance);
        h.Move(id, "done", now, false);
        h.Redeem(new DateTimeOffset(now, TimeSpan.Zero));
        Assert.Throws<Rule>(() => h.Redeem(DateTimeOffset.UtcNow));
        h.Move(h.Tasks[1].Id, "doing", now, false);
        Assert.Throws<Rule>(() => h.Move(id, "todo", now, false));
    }
    [Fact]
    public void ReviewOnlyWhenEnabled()
    {
        h.Configure(new(Approval: true));
        h.Add(Sample with { Owner = "C" });
        var id = h.Tasks.Single().Id;
        h.Move(id, "done", now, false);
        Assert.Equal("review", h.Find(id).Status);
        Assert.Throws<Rule>(() => h.Move(id, "done", now, false));
        Assert.Throws<Rule>(() => h.Configure(new()));
        h.Move(id, "done", now, true);
        Assert.Equal(5, h.Balance);
        h.Configure(new());
        h.SaveMember(new("C", Locale: "en"));
        Assert.Equal(3, h.People.Count);
        Assert.Throws<Rule>(() => h.SaveMember(new("X", "?")));
    }
    [Fact]
    public void CompletionAndSkipUseDifferentAnchors()
    {
        h.Register(new("Bedroom", "AC", now, 90));
        h.Move(h.Tasks[0].Id, "done", now.AddDays(4), false);
        Assert.Equal(now.AddDays(94), h.Tasks[1].Due);
        h.Move(h.Tasks[1].Id, "skip", now.AddDays(5), false);
        Assert.Equal(now.AddDays(184), h.Tasks[2].Due);
        Assert.Equal(20, h.Balance);
    }
    [Fact]
    public void ShoppingHistoryIsIdempotent()
    {
        var a = new Item(Guid.NewGuid(), "Soap", 1, "L", "Care");
        var b = a with { Id = Guid.NewGuid(), Name = "soap" };
        h.Shop(a);
        Assert.Throws<Rule>(() => h.Shop(a));
        Assert.Throws<Rule>(() => h.Shop(b));
        h.Shop(b, true);
        var at = DateTimeOffset.UtcNow;
        h.Buy(a.Id, at);
        h.Buy(a.Id, at.AddDays(1));
        Assert.Equal(at, h.Items.Single().Bought);
        Assert.Equal(2, h.Items.Single().Quantity);
        h.Buy(a.Id, at, false);
        Assert.Null(h.Items.Single().Bought);
    }
    [Fact]
    public void InvalidInputsNeverEnterHousehold()
    {
        foreach (var t in new[] { Sample with { Owner = "X" }, Sample with { Title = " " }, Sample with { Xp = 60 }, Sample with { Due = default }, Sample with { Start = now.AddDays(3) }, Sample with { Every = -1 }, Sample with { Rotation = ["X"] }, Sample with { Priority = "?" }, Sample with { Cycle = "?" }, Sample with { Checklist = new string[31] } })
            Assert.Throws<Rule>(() => h.Add(t));
        foreach (var p in new[] { new Preferences(Zone: "?"), new Preferences(Goal: 0), new Preferences(Logo: "X"), new Preferences(Rise: 25), new Preferences(Blank: 24), new Preferences(Dim: -1) })
            Assert.Throws<Rule>(() => h.Configure(p));
        Assert.Throws<Rule>(() => h.Find(Guid.Empty));
        Assert.Throws<Rule>(() => h.Register(new("AC", "Test", now, 0)));
        Assert.Throws<Rule>(() => Rule.Text("a\0"));
        Assert.Throws<Rule>(() => Rule.Text("abc", 1));
        Assert.Empty(h.Tasks);
    }
    [Fact]
    public void LedgerPreservesEveryCent()
    {
        var l = h.Ledger;
        l.Account("Bank"); l.Account("Cash"); l.Budget("Rent", 100);
        var e = new Entry("Test", 100, "Bank", "installments", new(2026, 1, 31), "Rent", Split: ["A", "B"], Months: 3);
        l.Post(e, h.People);
        Assert.Equal(100, l.Entries.Sum(row => row.Amount));
        Assert.Equal(33.34m, l.Entries.Last().Amount);
        Assert.Equal(28, l.Entries[1].Date.Day);
        Assert.False(l.Entries[1].Paid);
        l.Pay(l.Entries[1].Id);
        Assert.True(l.Entries[1].Paid);
        l.Post(e with { Kind = "bill" }, h.People);
        l.Post(e with { Kind = "transfer", To = "Cash" }, h.People);
        Assert.Equal(7, l.Entries.Count);
        foreach (var bad in new[] { e with { Amount = 0 }, e with { Kind = "transfer", To = "Bank" }, e with { Kind = "?" }, e with { Months = 121 }, e with { Split = ["Q"] }, e with { Account = "?" } })
            Assert.Throws<Rule>(() => l.Post(bad, h.People));
    }
    [Fact]
    public void DependenciesPointInward()
    {
        string[] Assemblies(Type t) => t.Assembly.GetReferencedAssemblies().Select(x => x.Name!).ToArray();
        Assert.DoesNotContain(Assemblies(typeof(Chore)), x => x is "Application" or "Host" or "Infrastructure" || x.StartsWith("Microsoft.") || x.StartsWith("Npgsql"));
        Assert.DoesNotContain(Assemblies(typeof(Workspace)), x => x is "Host" or "Infrastructure" || x.StartsWith("Microsoft.AspNetCore") || x.StartsWith("Npgsql"));
        Assert.DoesNotContain("Host", Assemblies(typeof(Postgres)));
    }
}
