using System.Text.Json;
using HomeFlow.Application;
using HomeFlow.Domain;
using Npgsql;
namespace HomeFlow.Infrastructure;

public sealed class Memory(Household seed) : IStore, IPhotos
{
    string json = JsonSerializer.Serialize(seed);
    readonly Lock gate = new();
    readonly Dictionary<Guid, (byte[], string)> pictures = [];
    public Task<Household> Read() => Task.FromResult(JsonSerializer.Deserialize<Household>(Volatile.Read(ref json))!);
    public Task<bool> Save(Household h, long expected)
    {
        lock (gate)
        {
            if (Read().Result.Revision != expected) return Task.FromResult(false);
            h.Revision = expected + 1;
            Volatile.Write(ref json, JsonSerializer.Serialize(h));
            return Task.FromResult(true);
        }
    }
    public Task<Guid> Put(byte[] bytes, string type)
    {
        var id = Guid.NewGuid();
        lock (gate) pictures[id] = (bytes, type);
        return Task.FromResult(id);
    }
    public Task<(byte[], string)?> ReadPhoto(Guid id)
    {
        lock (gate) return Task.FromResult<(byte[], string)?>(pictures.TryGetValue(id, out var v) ? v : null);
    }
}

public sealed class Postgres(NpgsqlDataSource db, Guid tenant) : IStore, IPhotos
{
    public async Task Initialize(Household seed)
    {
        await using var schema = db.CreateCommand(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "schema.sql")));
        await schema.ExecuteNonQueryAsync();
        await using var insert = db.CreateCommand("INSERT INTO homes(id,state) VALUES ($1,$2::jsonb) ON CONFLICT DO NOTHING");
        insert.Parameters.AddWithValue(tenant);
        insert.Parameters.AddWithValue(JsonSerializer.Serialize(seed));
        await insert.ExecuteNonQueryAsync();
    }
    public async Task<Household> Read()
    {
        await using var query = db.CreateCommand("SELECT state::text FROM homes WHERE id=$1");
        query.Parameters.AddWithValue(tenant);
        return JsonSerializer.Deserialize<Household>((string)(await query.ExecuteScalarAsync())!)!;
    }
    public async Task<bool> Save(Household h, long expected)
    {
        h.Revision = expected + 1;
        await using var save = db.CreateCommand("UPDATE homes SET state=$2::jsonb, revision=revision+1, changed_at=now() WHERE id=$1 AND revision=$3");
        save.Parameters.AddWithValue(tenant);
        save.Parameters.AddWithValue(JsonSerializer.Serialize(h));
        save.Parameters.AddWithValue(expected);
        return await save.ExecuteNonQueryAsync() == 1;
    }
    public async Task<Guid> Put(byte[] bytes, string type)
    {
        var id = Guid.NewGuid();
        await using var insert = db.CreateCommand("INSERT INTO photos(home,id,mime,body) VALUES ($1,$2,$3,$4)");
        insert.Parameters.AddWithValue(tenant);
        insert.Parameters.AddWithValue(id);
        insert.Parameters.AddWithValue(type);
        insert.Parameters.AddWithValue(bytes);
        await insert.ExecuteNonQueryAsync();
        return id;
    }
    public async Task<(byte[], string)?> ReadPhoto(Guid id)
    {
        await using var q = db.CreateCommand("SELECT body,mime FROM photos WHERE home=$1 AND id=$2");
        q.Parameters.AddWithValue(tenant);
        q.Parameters.AddWithValue(id);
        await using var r = await q.ExecuteReaderAsync();
        return await r.ReadAsync() ? (r.GetFieldValue<byte[]>(0), r.GetString(1)) : null;
    }
}
