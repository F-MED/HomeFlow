using System.Text;
using System.Security.Cryptography;
namespace HomeFlow.Tests;

public class Messaging : IChat, IAssistant, IUpdates
{
    readonly Memory store = new(new Household());
    readonly List<string> sent = [];
    string answer = "";
    Task IChat.Send(string phone, string message) { sent.Add(message); return Task.CompletedTask; }
    public Task<(byte[], string)> Media(string id) => Task.FromResult<(byte[], string)>(([255, 216, 255, 1, 1, 1, 1, 1, 1], "image/jpeg"));
    public Task<string> Transcribe(byte[] data, string type) => Task.FromResult("buy honey");
    public Task<string> Interpret(string text, byte[]? data, string type) => Task.FromResult(answer);
    Task IUpdates.Notify() => Task.CompletedTask;
    Messenger Bot() => new(this, store, new(["Alice"], "family", true), new(this), this, store, this, TimeProvider.System);
    [Fact]
    public async Task PhotoCaptionRequiresLinkedSenderAndConfirmation()
    {
        var bot = Bot();
        var input = new Incoming("01", "Alice", "Reparar a porta até sábado", "7", "image", "family");
        await bot.Receive(input with { From = "Bob" });
        await bot.Receive(input with { Group = "other" });
        Assert.Empty(sent);
        await bot.Receive(input);
        await bot.Receive(input);
        Assert.Single(sent);
        Assert.Empty((await store.Read()).Tasks);
        await bot.Receive(new("02", "Alice", "sim", Group: "family"));
        var task = (await store.Read()).Tasks.Single();
        Assert.Equal(DayOfWeek.Saturday, task.Due.DayOfWeek);
        Assert.NotNull(await store.ReadPhoto(task.Photo!.Value));
        await bot.Receive(new("03", "Alice", "today"));
        await bot.Receive(new("04", "Alice", "", "8", "audio"));
        await bot.Receive(new("05", "Alice", "yes"));
        await bot.Receive(new("06", "Alice", "list"));
        Assert.Contains("honey", sent.Last());
        await bot.Receive(new("07", "Alice", "bought honey"));
        await bot.Receive(new("08", "Alice", "cancel"));
        Assert.Null((await store.Read()).Items.Single().Bought);
        await bot.Receive(new("09", "Alice", "bought honey"));
        await bot.Receive(new("10", "Alice", "yes"));
        Assert.NotNull((await store.Read()).Items.Single().Bought);
    }
    [Fact]
    public async Task ParseAndValidateAssistantSuggestions()
    {
        var c = new Capture(this);
        var h = await store.Read();
        h.SaveMember(new("Léo"));
        var now = DateTime.UtcNow;
        var draft = await c.Draft(h, now, "Coloca dois litros de leite e uma dúzia de ovos na lista.");
        Capture.Commit(h, draft, DateTimeOffset.UtcNow);
        Assert.Equal(12, h.Items[1].Quantity);
        Assert.Equal("L", h.Items[0].Unit);
        Assert.Equal("unclear", (await c.Draft(h, now, "comprei café")).Intent);
        var task = await c.Draft(h, now, "Léo amanhã às 18:35");
        Assert.Equal("Léo", task.Owner);
        Assert.Equal(now.Date.AddDays(1).AddHours(18).AddMinutes(35), task.Due);
        var empty = await c.Draft(h, now, "", Guid.NewGuid());
        Capture.Commit(h, empty, DateTimeOffset.UtcNow);
        Assert.Equal("inbox", h.Tasks[0].Status);
        h.Register(new("TV", "Plug", now, 30));
        var service = await c.Draft(h, now, "serviced tv");
        Capture.Commit(h, service, DateTimeOffset.UtcNow);
        Assert.Equal("done", h.Tasks[1].Status);
        answer = """{"intent":"receipt","products":[{"name":"ovos","quantity":12,"unit":"un"}]}""";
        var receipt = await c.Draft(h, now, "receipt");
        Capture.Commit(h, receipt, DateTimeOffset.UtcNow);
        Assert.NotNull(h.Items[1].Bought);
        answer = """{"intent":"pin"}""";
        await Assert.ThrowsAsync<Rule>(() => c.Draft(h, now, "PIN"));
        Assert.Throws<Rule>(() => Capture.Commit(h, new("finance"), DateTimeOffset.UtcNow));
        Assert.Contains("clarify", Capture.Describe(h, new("unclear"), now));
    }
    [Fact]
    public void SignedPayloadSupportsDifferentMedia()
    {
        var bytes = Encoding.UTF8.GetBytes("""{"entry":[{"changes":[{"value":{"statuses":[]}},{"value":{"metadata":{"phone_number_id":"7"},"messages":[{"type":"image","from":"a","id":"1","image":{"caption":"Door","id":"3"}},{"type":"text","id":"2","from":"b","text":{"body":"test"}},{"type":"sticker"}]}}]}]}""");
        var sig = "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData("test"u8, bytes));
        Assert.True(Webhook.Valid("test", bytes, sig));
        Assert.False(Webhook.Valid("test", bytes, "bad"));
        Assert.Empty(Webhook.Parse(bytes, "8"));
        Assert.Equal(["Door", "test"], Webhook.Parse(bytes, "7").Select(m => m.Text));
        Application.Media.Validate([137, 80, 78, 71, 13, 10, 26, 10, 1], "image/png");
        Application.Media.Validate("RIFF1234WEBP1"u8.ToArray(), "image/webp");
        Assert.Throws<Rule>(() => Application.Media.Validate(new byte[20], "text/html"));
    }
    sealed class Fake : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage m, CancellationToken token)
        {
            Assert.Equal("Bearer", m.Headers.Authorization?.Scheme);
            var body = m.RequestUri!.AbsolutePath switch
            {
                "/chat/completions" => """{"choices":[{"message":{"content":"ok"}}]}""",
                "/audio/transcriptions" => """{"text":"ok"}""",
                "/7" => """{"url":"https://lookaside.fbsbx.com/media","mime_type":"image/jpeg"}""",
                _ => """{"state":"on"}"""
            };
            return Task.FromResult(new HttpResponseMessage { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
    [Fact]
    public async Task HttpContracts()
    {
        using var http = new HttpClient(new Fake());
        var provider = new Provider("https://example.invalid", "token", "model");
        var ai = new Assistant(http, provider, provider, provider);
        Assert.Equal("ok", await ai.Transcribe([1], "audio/ogg"));
        Assert.Equal("ok", await ai.Interpret("go", [2], "image/jpeg"));
        Assert.Equal("ok", await ai.Interpret("go", null, ""));
        var chat = new GraphChat(http, provider, "team");
        await chat.Send("team", "test"); await chat.Send("alice", "test");
        Assert.Equal("image/jpeg", (await chat.Media("7")).Item2);
        var ha = new HomeAssistant(http, provider);
        var d = new Device("Light", "light.hall", "HA", true);
        Assert.Equal("on", await ha.State(d));
        await ha.Switch(d, true); await ha.Switch(d, false);
        await Assert.ThrowsAsync<Rule>(() => ha.Switch(d with { AllowControl = false }, false));
        await Assert.ThrowsAsync<Rule>(() => ha.Switch(d with { Entity = "lock.front" }, false));
        var r = new Reminders(store, this, new("", Guid.NewGuid(), ""), TimeProvider.System);
        await r.Run(); r.Dispose();
    }
}

