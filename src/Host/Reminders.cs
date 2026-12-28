using HomeFlow.Application;
using StackExchange.Redis;
public record ReminderOptions(string Phone, Guid Home, string Redis);
public sealed class Reminders(IStore store, IChat chat, ReminderOptions options, TimeProvider clock) : IDisposable
{
    readonly Lazy<ConnectionMultiplexer> redis = new(() => ConnectionMultiplexer.Connect(options.Redis));
    public async Task Run()
    {
        if (options.Phone == "") return;
        var h = await store.Read();
        var now = h.Local(clock.GetUtcNow());
        var cache = redis.Value.GetDatabase();
        foreach (var t in h.Tasks.Where(t => t.Status is "todo" or "doing" && t.Due <= now))
        {
            var key = $"home:{options.Home}:due:{t.Id}:{now:yyyyMMdd}";
            if (!await cache.StringSetAsync(key, "1", TimeSpan.FromHours(26), When.NotExists)) continue;
            try { await chat.Send(options.Phone, $"{h.Settings.Name} · {t.Title} · {t.Due:dd/MM HH:mm}"); }
            catch { await cache.KeyDeleteAsync(key); throw; }
        }
    }
    public void Dispose() { if (redis.IsValueCreated) redis.Value.Dispose(); }
}
