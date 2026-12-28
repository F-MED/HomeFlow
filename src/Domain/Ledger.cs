using static HomeFlow.Domain.Rule;
namespace HomeFlow.Domain;

public record Entry(string Label, decimal Amount, string Account, string Kind, DateOnly Date,
    string Category, string To = "", string[]? Split = null, int Months = 1, bool Paid = true)
{
    public Guid Id { get; init; } = Guid.NewGuid();
}
public sealed class Ledger
{
    public List<string> Accounts { get; init; } = [];
    public Dictionary<string, decimal> Budgets { get; init; } = [];
    public List<Entry> Entries { get; init; } = [];
    public void Account(string name)
    {
        name = Text(name, 40);
        Require(!Accounts.Contains(name), "duplicate");
        Accounts.Add(name);
    }
    public void Budget(string category, decimal amount)
    {
        Require(amount >= 0);
        Budgets[Text(category, 60)] = amount;
    }
    public void Post(Entry entry, List<Member> people)
    {
        Require(entry.Amount is > 0 and < 1000000000 && decimal.Round(entry.Amount, 2) == entry.Amount);
        Require(entry.Kind is "income" or "expense" or "transfer" or "bill" or "installments");
        Require(Accounts.Contains(entry.Account) && (entry.Kind != "transfer" || (Accounts.Contains(entry.To) && entry.To != entry.Account)));
        Require(entry.Months is >= 1 and <= 120 && entry.Date.Year is >= 2000 and <= 9900);
        Require((entry.Split ?? []).All(n => people.Any(p => p.Name == n)));
        var months = entry.Kind is "bill" or "installments" ? entry.Months : 1;
        var amount = entry.Kind == "installments" ? decimal.Floor(entry.Amount * 100 / months) / 100 : entry.Amount;
        Require(amount > 0);
        for (int i = 0; i < months; i++)
            Entries.Add(entry with
            {
                Id = Guid.NewGuid(),
                Label = Text(entry.Label),
                Category = Text(entry.Category, 60),
                Amount = entry.Kind == "installments" && i == months - 1 ? entry.Amount - amount * i : amount,
                Date = entry.Date.AddMonths(i),
                Paid = i == 0 && entry.Paid
            });
    }
    public void Pay(Guid id)
    {
        var i = Entries.FindIndex(e => e.Id == id);
        Require(i >= 0, "missing");
        Entries[i] = Entries[i] with { Paid = true };
    }
}
