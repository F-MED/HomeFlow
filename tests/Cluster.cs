using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;
using System.Net;
namespace HomeFlow.Tests;

[Collection("Postgres")]
public class Cluster : IChat
{
    int attempts;
    Task IChat.Send(string phone, string message)
    {
        if (++attempts == 1) throw new HttpRequestException();
        return Task.CompletedTask;
    }
    Task<(byte[], string)> IChat.Media(string id) => throw new NotSupportedException();
    [Fact]
    public async Task ProductionCookiePairingAndReminderRecovery()
    {
        if (Environment.GetEnvironmentVariable("TEST_DB") is not string cs) return;
        var tenant = Guid.NewGuid();
        var key = Guid.NewGuid().ToString("N");
        await using var api = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting("HOME_ID", tenant.ToString()).UseSetting("DATABASE", cs).UseSetting("OWNER_PIN", "123456").UseSetting("PAIR_KEY", key));
        using var client = api.CreateClient();
        client.DefaultRequestHeaders.Add("X-HomeFlow", "1");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/pair", new { key = "bad" })).StatusCode);
        Assert.True((await client.PostAsJsonAsync("/api/pair", new { key })).IsSuccessStatusCode);
        Assert.Equal(0, (await client.GetFromJsonAsync<JsonElement>("/api/home")).GetProperty("revision").GetInt32());
        var store = new Memory(new());
        var h = await store.Read();
        h.Add(new("Overdue", "", new(2020, 1, 1)));
        Assert.True(await store.Save(h, 0)); Assert.False(await store.Save(h, 0));
        using var worker = new Reminders(store, this, new("test", tenant, "127.0.0.1:6379"), TimeProvider.System);
        await Assert.ThrowsAsync<HttpRequestException>(() => worker.Run());
        await worker.Run(); await worker.Run();
        Assert.Equal(2, attempts);
    }
}
