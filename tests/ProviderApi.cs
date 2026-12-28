using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace HomeFlow.Tests;

public class ProviderApi : IAutomation, IAssistant
{
    bool? switched;
    public Task<string> State(Device device) => Task.FromResult("off");
    Task IAutomation.Switch(Device device, bool on)
    {
        Assert.Equal("light.table", device.Entity);
        switched = on;
        return Task.CompletedTask;
    }
    public Task<string> Transcribe(byte[] bytes, string mime) => bytes[0] switch
    {
        0 => throw new HttpRequestException("provider details"),
        1 => throw new IOException("internal details"),
        2 => throw new JsonException("malformed response"),
        _ => Task.FromResult("buy milk")
    };
    public Task<string> Interpret(string text, byte[]? photo, string type) => Task.FromResult("");

    [Fact]
    public async Task ControlRequiresPinAndConfiguredDeviceAndErrorsStayPrivate()
    {
        var device = new Device("Lamp", "light.table", "HA", true);
        await using var host = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
            b.UseSetting("DEMO", "true").UseSetting("DEVICES", JsonSerializer.Serialize(new[] { device }))
                .ConfigureServices(s => s.AddSingleton<IAutomation>(this).AddSingleton<IAssistant>(this)));
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Add("X-HomeFlow", "1");
        (await client.PostAsJsonAsync("/api/pair", new { key = "" })).EnsureSuccessStatusCode();
        var admin = new Access("Fábio", "123456");
        var cmd = new Control(admin, true);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/devices/0", new Control(new("Ana", "123456"), true))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/devices/1", cmd)).StatusCode);
        Assert.Null(switched);
        Assert.Equal("off", (await client.GetFromJsonAsync<JsonElement>("/api/devices"))[0].GetProperty("state").GetString());
        (await client.PostAsJsonAsync("/api/devices/0", cmd)).EnsureSuccessStatusCode();
        Assert.True(switched);
        foreach (var (index, status, code) in new[] {
            (0, HttpStatusCode.BadGateway, "provider"), (1, HttpStatusCode.InternalServerError, "server"),
            (2, HttpStatusCode.BadRequest, "invalid"), (3, HttpStatusCode.OK, "buy milk") })
        {
            using var audio = new ByteArrayContent([(byte)index]);
            audio.Headers.ContentType = new("audio/webm");
            using var res = await client.PostAsync("/api/voice", audio);
            Assert.Equal(status, res.StatusCode);
            var response = await res.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(code, response.GetProperty(res.IsSuccessStatusCode ? "text" : "code").GetString());
        }
    }

    [Fact]
    public async Task SignedCallbackAcknowledgesUnlinkedSenderWithoutCreatingTasks()
    {
        var secret = Guid.NewGuid().ToString();
        await using var host = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
            b.UseSetting("DEMO", "true").UseSetting("WA_SECRET", secret).UseSetting("WA_PHONE", "42"));
        using var client = host.CreateClient();
        byte[] bytes = """{"entry":[{"changes":[{"value":{"metadata":{"phone_number_id":"42"},"messages":[{"type":"text","from":"3","id":"first","text":{"body":"Test"}}]}}]}]}"""u8.ToArray();
        var signature = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), bytes);
        using var payload = new ByteArrayContent(bytes);
        payload.Headers.Add("X-Hub-Signature-256", "sha256=" + Convert.ToHexStringLower(signature));
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync("/webhooks/whatsapp", payload)).StatusCode);
        Assert.Equal(0, (await host.Services.GetRequiredService<IStore>().Read()).Revision);
    }
}
