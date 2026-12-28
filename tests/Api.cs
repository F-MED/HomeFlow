using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;
using Npgsql;
namespace HomeFlow.Tests;

[Collection("Postgres")]
public class Api
{
    [Fact]
    public async Task DemoWithPrivateModulesAndConflicts()
    {
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.UseSetting("DEMO", "true").UseSetting("WA_VERIFY", "sample"));
        var c = factory.CreateClient();
        async Task<JsonElement> Home() => await c.GetFromJsonAsync<JsonElement>("/api/home");
        Assert.True((await c.GetFromJsonAsync<JsonElement>("/health")).GetProperty("ok").GetBoolean());
        Assert.True((await c.GetFromJsonAsync<JsonElement>("/api/status")).GetProperty("demo").GetBoolean());
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/home")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsJsonAsync("/api/pair", new { key = "" })).StatusCode);
        c.DefaultRequestHeaders.Add("X-HomeFlow", "1");
        Assert.True((await c.PostAsJsonAsync("/api/pair", new { key = "" })).IsSuccessStatusCode);
        var home = await Home();
        Assert.Equal(180, home.GetProperty("balance").GetInt32());
        Assert.Equal(JsonValueKind.Null, home.GetProperty("ledger").ValueKind);
        var admin = new Access("Fábio", "123456");
        Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsJsonAsync("/api/private", new Access("Fábio", "wrong"))).StatusCode);
        long rev = 0;
        async Task Apply(string action, object data, bool unlocked = false, HttpStatusCode status = HttpStatusCode.NoContent)
        {
            var change = new { request = Guid.NewGuid(), revision = rev, action, data };
            var response = await c.PostAsJsonAsync("/api/change", new { change, access = unlocked ? admin : null });
            Assert.Equal(status, response.StatusCode);
            if (status == HttpStatusCode.NoContent) rev++;
        }
        await Apply("account", new { name = "X" }, false, HttpStatusCode.Forbidden);
        await Apply("account", new { name = "X" }, true, HttpStatusCode.BadRequest);
        await Apply("preferences", new Preferences(Finance: true, Goal: 50), true);
        await Apply("member", new Member("B"), true);
        await Apply("pin", new { name = "B", pin = "983112" }, true);
        await Apply("pin", new { name = "B", pin = "" }, true);
        await Apply("reward", new { }, true);
        await Apply("account", new { name = "X" }, true);
        await Apply("budget", new { name = "Fuel", amount = 100 }, true);
        var entry = new Entry("Oil", 5, "X", "expense", new DateOnly(2026, 1, 1), "Fuel");
        await Apply("entry", entry, true);
        await Apply("import", new[] { entry }, true);
        var priv = await (await c.PostAsJsonAsync("/api/private", admin)).Content.ReadFromJsonAsync<JsonElement>();
        var bill = priv.GetProperty("ledger").GetProperty("entries")[0].GetProperty("id").GetGuid();
        await Apply("pay", new { id = bill }, true);
        await Apply("task", new Chore("Dish", "", new DateTime(2026, 9, 1)));
        var id = (await Home()).GetProperty("tasks").EnumerateArray().Last().GetProperty("id").GetGuid();
        await Apply("update", new { id, owner = "B", blocked = "", checks = Array.Empty<int>() });
        await Apply("move", new { id, status = "done" });
        await Apply("equipment", new Equipment("Car", "Oil", new DateTime(2026, 9, 2), 10));
        var item = new Item(Guid.NewGuid(), "Flour", 1, "kg", "Market");
        await Apply("item", item);
        await Apply("merge", item with { Id = Guid.NewGuid() });
        await Apply("purchase", new { id = item.Id, bought = true });
        var preview = await (await c.PostAsJsonAsync("/api/preview", new { text = "comprar sal" })).Content.ReadFromJsonAsync<JsonElement>();
        await Apply("capture", preview.GetProperty("proposal"));
        Assert.Equal(rev, (await Home()).GetProperty("revision").GetInt64());
        rev--;
        await Apply("item", item, false, HttpStatusCode.Conflict);
        using var img = new ByteArrayContent([255, 216, 255, 0, 0, 0, 0, 0, 0]);
        img.Headers.ContentType = new("image/jpeg");
        var up = await (await c.PostAsync("/api/photo", img)).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(9, (await c.GetByteArrayAsync("/api/photo/" + up.GetProperty("id").GetString())).Length);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/api/photo/" + Guid.NewGuid())).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsync("/api/voice", img)).StatusCode);
        Assert.Empty((await c.GetFromJsonAsync<Device[]>("/api/devices"))!);
        Assert.Equal("code", await c.GetStringAsync("/webhooks/whatsapp?hub.mode=subscribe&hub.verify_token=sample&hub.challenge=code"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsJsonAsync("/webhooks/whatsapp", new { })).StatusCode);
    }
    [Fact]
    public async Task ConcurrentRequestsCannotOverwriteAnotherHousehold()
    {
        var cs = Environment.GetEnvironmentVariable("TEST_DB");
        if (cs == null) return;
        await using var source = NpgsqlDataSource.Create(cs);
        var a = new Postgres(source, Guid.NewGuid()); var b = new Postgres(source, Guid.NewGuid());
        var seed = Starter.Create(new Pins(), "123456", false, DateTimeOffset.UtcNow);
        await a.Initialize(seed); await b.Initialize(seed);
        var submits = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => a.Save(new(), 0)));
        Assert.Single(submits, x => x);
        Assert.Equal(1, (await a.Read()).Revision);
        Assert.Equal(0, (await b.Read()).Revision);
        var id = await a.Put(new byte[10], "image/png");
        Assert.NotNull(await a.ReadPhoto(id)); Assert.Null(await b.ReadPhoto(id));
    }
}
