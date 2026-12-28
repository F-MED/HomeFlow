using HomeFlow.Domain;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Globalization;
namespace HomeFlow.Application;

public record Product(string Name, decimal Quantity = 1, string Unit = "un");
public record Proposal(string Intent, string Title = "", Product[]? Products = null, DateTime? Due = null,
    Guid? Photo = null, string Owner = "", Guid? Target = null);

public sealed class Capture(IAssistant assistant)
{
    public async Task<Proposal> Draft(Household h, DateTime local, string text, Guid? id = null, Attachment? image = null)
    {
        text = text.Trim();
        var lower = text.ToLowerInvariant().TrimEnd('?', '.');
        if (lower is "lista" or "compras" or "list" or "o que falta comprar") return new("list");
        if (lower is "hoje" or "today" or "o que falta fazer hoje") return new("today");
        var buy = Regex.Match(lower, @"^(?:comprei|já comprei|bought|marcar comprado) (?:o |a )?(.+)$");
        if (buy.Success)
        {
            var matches = h.Items.Where(i => i.Bought == null && i.Name.Equals(buy.Groups[1].Value, StringComparison.OrdinalIgnoreCase)).ToArray();
            return matches.Length == 1 ? new("buy", matches[0].Name, Target: matches[0].Id) : new("unclear");
        }
        if (text.Length == 0 && image == null) return new("inbox", "Foto recebida", Photo: id);
        var answer = await assistant.Interpret($"Local time {local:s}. Input: {text}", image?.Bytes, image?.Type ?? "");
        if (answer != "")
        {
            var draft = JsonSerializer.Deserialize<Proposal>(answer, JsonSerializerOptions.Web) ?? throw new Rule("invalid");
            Rule.Require(draft.Intent is "task" or "shop" or "receipt" or "service" or "unclear");
            return draft with { Photo = id, Target = null, Owner = h.People.Any(m => m.Name == draft.Owner) ? draft.Owner : "" };
        }
        var shop = Regex.Match(lower, @"^(?:comprar|compra|add to list|buy|acabou|adiciona|coloca|lista)\s*:?\s+(.+?)(?: na lista)?$");
        if (shop.Success)
        {
            var products = Regex.Split(shop.Groups[1].Value, @"\s*(?:,| e | and )\s*").Select(Parse).ToArray();
            return new("shop", Products: products);
        }
        var done = Regex.Match(lower, @"^(?:troquei|fiz|serviço|servico|serviced)\s+(.+)$");
        if (done.Success) return new("service", done.Groups[1].Value);
        var time = Regex.Match(lower, @"(?:às |at | )(\d{1,2})(?:(?:h|:)(\d{2})?)?$");
        var day = local.Date.AddDays(lower.Contains("amanhã") || lower.Contains("tomorrow") ? 1 : 0);
        var due = day.AddHours(20);
        if (time.Success) due = day.AddHours(int.Parse(time.Groups[1].Value) % 24).AddMinutes(int.TryParse(time.Groups[2].Value, out var min) ? min % 60 : 0);
        if (lower.Contains("sábado") || lower.Contains("saturday")) due = due.AddDays((6 - (int)day.DayOfWeek + 7) % 7);
        var owner = h.People.Find(p => lower.Contains(p.Name, StringComparison.OrdinalIgnoreCase))?.Name ?? "";
        return new("task", text.Length > 0 ? text : "Foto recebida", Due: due, Photo: id, Owner: owner);
    }

    static Product Parse(string raw)
    {
        var s = raw.Trim().Replace("uma dúzia", "12").Replace("dois ", "2 ").Replace("duas ", "2 ").Replace("três ", "3 ");
        var m = Regex.Match(s, @"^(\d+)\s*(litros?|l|kg|g|unidades?|un)?\b\s*(?:de )?(.+)$");
        if (!m.Success) return new(Rule.Text(s));
        var unit = m.Groups[2].Value;
        return new(Rule.Text(m.Groups[3].Value), decimal.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), unit.StartsWith('l') ? "L" : unit is "kg" or "g" ? unit : "un");
    }

    public static string Describe(Household h, Proposal p, DateTime local) => p.Intent switch
    {
        "list" => string.Join("\n", h.Items.Where(x => x.Bought == null).Select(x => $"{x.Name} · {x.Quantity} {x.Unit}")),
        "today" => string.Join("\n", h.Tasks.Where(x => x.Status is "todo" or "doing" && x.Due.Date <= local.Date).Select(x => x.Title)),
        "shop" or "receipt" => string.Join(", ", (p.Products ?? []).Select(x => $"{x.Quantity} {x.Unit} {x.Name}")),
        "unclear" => "Especifique o item / Please clarify",
        _ => $"{p.Title} {p.Owner} {p.Due:dd/MM HH:mm}".Trim()
    };

    public static void Commit(Household h, Proposal p, DateTimeOffset now)
    {
        switch (p.Intent)
        {
            case "shop":
            case "receipt":
                Rule.Require(p.Products is { Length: > 0 and <= 50 });
                foreach (var product in p.Products!)
                {
                    if (p.Intent == "receipt")
                    {
                        var matches = h.Items.Where(x => x.Bought == null && x.Name.Equals(product.Name, StringComparison.OrdinalIgnoreCase)).ToList();
                        Rule.Require(matches.Count == 1, "missing");
                        h.Buy(matches[0].Id, now);
                    }
                    else h.Shop(new(Guid.NewGuid(), product.Name, product.Quantity, product.Unit, "Mercado"));
                }
                break;
            case "service":
                var jobs = h.Tasks.Where(t => t.EquipmentId != null && t.Status is "todo" or "doing" &&
                    (t.Title.Contains(p.Title, StringComparison.OrdinalIgnoreCase) || p.Title.Contains(h.Equipment.Single(e => e.Id == t.EquipmentId).Name, StringComparison.OrdinalIgnoreCase))).ToList();
                Rule.Require(jobs.Count == 1, "ambiguous");
                h.Move(jobs[0].Id, "done", h.Local(now), false);
                break;
            case "buy": h.Buy(p.Target ?? Guid.Empty, now); break;
            case "task":
            case "inbox": h.Add(new(p.Title, p.Owner, p.Due ?? h.Local(now), Photo: p.Photo), p.Intent == "inbox"); break;
            default: throw new Rule("invalid");
        }
    }
}

public sealed class CaptureModule : IModule
{
    public IEnumerable<string> Actions => ["capture"];
    public void Apply(Operation op) => Capture.Commit(op.Home, op.Parse<Proposal>(), op.At);
}
