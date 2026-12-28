using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using Hangfire;
using Hangfire.PostgreSql;
using HomeFlow.Application;
using HomeFlow.Domain;
using HomeFlow.Infrastructure;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Caching.Memory;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);
string Env(string k, string fallback = "") => builder.Configuration[k] ?? fallback;
var demo = Env("DEMO") == "true";
var tenant = Guid.Parse(Env("HOME_ID", "5ffba344-a19a-4196-87ae-bc51900fdd3b"));
var key = Env("PAIR_KEY");
var pin = demo ? "123456" : Env("OWNER_PIN");
if (!demo && (key.Length < 24 || pin.Length is < 6 or > 16 || !pin.All(char.IsAsciiDigit))) throw new InvalidOperationException("Configure PAIR_KEY, OWNER_PIN and DATABASE or explicitly set DEMO=true for sample data.");
var s = builder.Services;
var pins = new Pins();
var seed = Starter.Create(pins, pin, demo, DateTimeOffset.UtcNow);
s.AddSingleton<IPins>(pins);
s.AddSingleton<IBackupStatus, BackupStatus>();
s.AddSingleton(TimeProvider.System);
s.AddSingleton<IModule, TasksModule>().AddSingleton<IModule, FamilyModule>().AddSingleton<IModule, ShoppingModule>()
.AddSingleton<IModule, FinanceModule>().AddSingleton<IModule, CaptureModule>();
s.AddSingleton<Workspace>().AddSingleton<IUpdates, Updates>().AddSingleton<Capture>().AddSingleton<Messenger>();
s.AddSignalR();
s.AddAuthentication("device").AddCookie("device", o =>
{
    o.Cookie.Name = "HomeFlow.Device";
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.ExpireTimeSpan = TimeSpan.FromDays(30);
    o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = 401; return Task.CompletedTask; };
});
s.AddAuthorization();
s.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.AddFixedWindowLimiter("login", c => { c.PermitLimit = 20; c.Window = TimeSpan.FromMinutes(1); });
});
s.AddMemoryCache();
var db = Env("DATABASE");
if (demo)
{
    var storage = new Memory(seed);
    s.AddSingleton<IStore>(storage).AddSingleton<IPhotos>(storage);
}
else
{
    var source = NpgsqlDataSource.Create(db);
    var store = new Postgres(source, tenant);
    await store.Initialize(seed);
    s.AddSingleton(_ => source).AddSingleton<IStore>(store).AddSingleton<IPhotos>(store);
    s.AddHangfire(c => c.UsePostgreSqlStorage(o => o.UseNpgsqlConnection(db)));
    s.AddHangfireServer(o => o.WorkerCount = 2);
}
Provider Model(string name) => new(Env(name + "_URL"), Env(name + "_TOKEN"), Env(name + "_MODEL"));
var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(25), MaxResponseContentBufferSize = 8000000 };
var chatGroup = Env("WA_GROUP");
var phoneId = Env("WA_PHONE");
s.AddSingleton<IAssistant>(new Assistant(http, Model("SPEECH"), Model("VISION"), Model("LANGUAGE")));
s.AddSingleton<IChat>(new GraphChat(http, new("https://graph.facebook.com/" + Env("GRAPH_VERSION", "v24.0"), Env("WA_TOKEN"), phoneId), chatGroup));
s.AddSingleton(new ChatOptions(Env("WA_MEMBERS").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), chatGroup, Env("WA_VISION") == "true"));
s.AddSingleton<IAutomation>(new HomeAssistant(http, Model("HA")));
var devices = JsonSerializer.Deserialize<Device[]>(Env("DEVICES", "[]"), JsonSerializerOptions.Web)!;
var redis = Env("REDIS");
s.AddSingleton(new ReminderOptions(Env("REMIND_TO"), tenant, redis));
s.AddSingleton<Reminders>();
var app = builder.Build();
if (!demo) app.Services.GetRequiredService<IRecurringJobManager>().AddOrUpdate<Reminders>("due-" + tenant, r => r.Run(), "*/5 * * * *");
app.Use(async (ctx, next) =>
{
    ctx.Response.Headers.CacheControl = "no-store";
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["Content-Security-Policy"] = "frame-ancestors 'none'; object-src 'none'; base-uri 'self'";
    try
    {
        if (ctx.Request.Method == "POST" && ctx.Request.Path.StartsWithSegments("/api") && ctx.Request.Headers["X-HomeFlow"] != "1")
        {
            ctx.Response.StatusCode = 403;
            return;
        }
        await next();
    }
    catch (Exception e) when (!ctx.Response.HasStarted)
    {
        var code = e switch
        {
            Rule rule => rule.Message,
            JsonException or BadHttpRequestException or NullReferenceException or InvalidOperationException or KeyNotFoundException or ArgumentException or OverflowException => "invalid",
            HttpRequestException or TaskCanceledException => "provider",
            _ => "server"
        };
        ctx.Response.StatusCode = code switch { "locked" => 403, "missing" => 404, "conflict" => 409, "provider" => 502, "server" => 500, _ => 400 };
        if (code == "server") app.Logger.LogError("Request failed with {Type}", e.GetType().Name);
        await ctx.Response.WriteAsJsonAsync(new { code });
    }
});
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapGet("/health", async (IStore store) => new { ok = (await store.Read()).Revision >= 0 });
app.MapGet("/api/status", (HttpContext c) => new { demo, paired = c.User.Identity!.IsAuthenticated, speech = Env("SPEECH_URL") != "", smart = devices.Length > 0 });
app.MapPost("/api/pair", async (HttpContext c, Pair input) =>
{
    if (!demo && !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(input.Key))) return Results.Unauthorized();
    await c.SignInAsync("device", new ClaimsPrincipal(new ClaimsIdentity([new Claim("home", tenant.ToString())], "device")), new AuthenticationProperties { IsPersistent = true });
    return Results.Ok();
}).RequireRateLimiting("login");
var api = app.MapGroup("/api").RequireAuthorization(p => p.RequireClaim("home", tenant.ToString()));
api.MapGet("/home", (Workspace workspace) => workspace.View(null));
api.MapPost("/private", async (Access access, Workspace workspace, IMemoryCache cache) =>
{
    Gate.Limit(cache, access);
    var result = await workspace.View(access);
    Gate.Pass(cache, access);
    return result;
});
api.MapPost("/change", async (Envelope body, Workspace workspace, IMemoryCache cache) =>
{
    if (body.Access != null) Gate.Limit(cache, body.Access);
    await workspace.Execute(body.Change, body.Access);
    if (body.Access != null) Gate.Pass(cache, body.Access);
    return Results.NoContent();
});
api.MapPost("/photo", async (HttpRequest req, IPhotos photos) =>
{
    var bytes = await Gate.Bytes(req, 3000000);
    var type = req.ContentType ?? "";
    Media.Validate(bytes, type);
    return new { id = await photos.Put(bytes, type) };
});
api.MapGet("/photo/{id:guid}", async (Guid id, IPhotos photos) =>
{
    var photo = await photos.ReadPhoto(id);
    return photo.HasValue ? Results.File(photo.Value.Bytes, photo.Value.Type) : Results.NotFound();
});
api.MapPost("/voice", async (HttpRequest req, IAssistant assistant) =>
{
    var mime = req.ContentType?.Split(';')[0] ?? "";
    Rule.Require(mime is "audio/webm" or "audio/ogg");
    return new { text = await assistant.Transcribe(await Gate.Bytes(req, 7000000), mime) };
});
api.MapPost("/preview", async (Note note, Capture capture, IStore store) =>
{
    var home = await store.Read();
    var local = home.Local(DateTimeOffset.UtcNow);
    var proposal = await capture.Draft(home, local, Rule.Text(note.Text, 1000));
    return new { proposal, summary = Capture.Describe(home, proposal, local) };
});
api.MapGet("/devices", async (IAutomation control) =>
{
    return await Task.WhenAll(devices.Select(async (d, index) => new { index, d.Label, d.Provider, d.AllowControl, state = await control.State(d) }));
});
api.MapPost("/devices/{index:int}", async (int index, Control command, Workspace workspace, IStore store, IAutomation control, IMemoryCache cache) =>
{
    Gate.Limit(cache, command.Access);
    Rule.Require(workspace.Verify(await store.Read(), command.Access), "locked");
    Gate.Pass(cache, command.Access);
    Rule.Require(index >= 0 && index < devices.Length);
    await control.Switch(devices[index], command.On);
});
app.MapHub<HouseHub>("/live").RequireAuthorization(p => p.RequireClaim("home", tenant.ToString()));
app.MapGet("/webhooks/whatsapp", (HttpRequest r) => Env("WA_VERIFY") != "" && r.Query["hub.mode"] == "subscribe" && r.Query["hub.verify_token"] == Env("WA_VERIFY")
    ? Results.Text(r.Query["hub.challenge"].ToString()) : Results.NotFound());
app.MapPost("/webhooks/whatsapp", async (HttpRequest req, Messenger messenger) =>
{
    var data = await Gate.Bytes(req, 500000);
    if (!Webhook.Valid(Env("WA_SECRET"), data, req.Headers["X-Hub-Signature-256"].ToString())) return Results.Unauthorized();
    foreach (var m in Webhook.Parse(data, phoneId)) await messenger.Receive(m);
    return Results.Ok();
});
app.Run();

public partial class Program { }
public sealed class BackupStatus : IBackupStatus
{
    public string? Last(string target)
    {
        var file = target == "drive" ? "/status/drive" : "/status/local";
        return File.Exists(file) ? File.ReadAllText(file).Trim() : null;
    }
}
public record Pair(string Key);
public record Envelope(Change Change, Access? Access);
public record Control(Access Access, bool On);
public record Note(string Text);
public sealed class HouseHub : Hub { }
public sealed class Updates(IHubContext<HouseHub> hub) : IUpdates
{
    public Task Notify() => hub.Clients.All.SendAsync("refresh");
}
public sealed class Pins : IPins
{
    readonly PasswordHasher<string> hasher = new();
    public string Encode(string pin) => hasher.HashPassword("homeflow", pin);
    public bool Check(string pin, string hash) => hasher.VerifyHashedPassword("homeflow", hash, pin) != PasswordVerificationResult.Failed;
}

public static class Gate
{
    public static void Limit(IMemoryCache cache, Access a)
    {
        Rule.Require(a.Name.Length <= 32 && a.Pin.Length <= 16);
        var counter = cache.GetOrCreate("pin", x => { x.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(2); return new Counter(); });
        Rule.Require(Interlocked.Increment(ref counter!.Value) <= 8, "locked");
    }
    public static void Pass(IMemoryCache cache, Access a) => cache.Remove("pin");
    sealed class Counter { public int Value; }
    public static async Task<byte[]> Bytes(HttpRequest req, int limit)
    {
        Rule.Require(req.ContentLength > 0 && req.ContentLength <= limit);
        var data = new byte[req.ContentLength!.Value];
        await req.Body.ReadExactlyAsync(data);
        return data;
    }
}
