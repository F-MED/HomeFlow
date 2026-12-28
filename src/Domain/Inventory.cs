using static HomeFlow.Domain.Rule;
namespace HomeFlow.Domain;

public record Item(Guid Id, string Name, decimal Quantity, string Unit, string Category, string Brand = "", decimal Price = 0, DateTimeOffset? Bought = null);
public record Equipment(string Name, string Service, DateTime Due, int Days, string Instructions = "", string Model = "", string Cycle = "after")
{
    public Guid Id { get; init; } = Guid.NewGuid();
}

public static class Inventory
{
    public static void Register(this Household h, Equipment equipment)
    {
        var e = equipment with { Id = Guid.NewGuid(), Name = Text(equipment.Name, 60), Service = Text(equipment.Service, 65) };
        Require(e.Days > 0 && e.Model.Length <= 100 && e.Instructions.Length <= 1800);
        h.Add(new($"{e.Service} · {e.Name}", "", e.Due, "Manutenção", 20, Every: e.Days, Cycle: e.Cycle, Notes: e.Instructions));
        h.Tasks[^1] = h.Tasks[^1] with { EquipmentId = e.Id };
        h.Equipment.Add(e);
    }

    public static void Shop(this Household h, Item item, bool merge = false)
    {
        var name = Text(item.Name);
        var unit = Text(item.Unit, 16);
        Require(item.Quantity is > 0 and <= 10000 && item.Price is >= 0 and <= 1000000 && item.Brand.Length <= 70);
        Require(item.Id != Guid.Empty && h.Items.All(x => x.Id != item.Id), "conflict");
        var same = h.Items.Find(x => x.Bought == null && string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase) && x.Unit == unit && x.Brand == item.Brand);
        if (same != null)
        {
            Require(merge, "duplicate");
            h.Items[h.Items.IndexOf(same)] = same with { Quantity = same.Quantity + item.Quantity };
        }
        else h.Items.Add(item with { Name = name, Category = Text(item.Category, 40), Unit = unit, Bought = null });
    }
    public static void Buy(this Household h, Guid id, DateTimeOffset at, bool purchased = true)
    {
        int i = h.Items.FindIndex(x => x.Id == id);
        Require(i >= 0, "missing");
        if (h.Items[i].Bought.HasValue != purchased) h.Items[i] = h.Items[i] with { Bought = purchased ? at : null };
    }
}
