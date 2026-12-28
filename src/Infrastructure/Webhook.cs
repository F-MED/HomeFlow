using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HomeFlow.Application;
namespace HomeFlow.Infrastructure;

public static class Webhook
{
    public static bool Valid(string secret, byte[] data, string signature)
    {
        if (secret == "") return false;
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), data);
        var expected = "sha256=" + Convert.ToHexStringLower(hash);
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(signature));
    }
    static string? Field(JsonElement e, string key) => e.TryGetProperty(key, out var v) ? v.GetString() : null;
    public static IEnumerable<Incoming> Parse(byte[] data, string phoneId)
    {
        using var doc = JsonDocument.Parse(data);
        foreach (var entry in doc.RootElement.GetProperty("entry").EnumerateArray())
            foreach (var change in entry.GetProperty("changes").EnumerateArray())
            {
                var v = change.GetProperty("value");
                if (!v.TryGetProperty("messages", out var messages) || Field(v.GetProperty("metadata"), "phone_number_id") != phoneId) continue;
                foreach (var m in messages.EnumerateArray())
                {
                    var type = Field(m, "type");
                    if (type is not ("text" or "audio" or "image")) continue;
                    var body = m.GetProperty(type);
                    yield return new Incoming(Field(m, "id")!, Field(m, "from")!, Field(body, "body") ?? Field(body, "caption") ?? "", Field(body, "id"), type, Field(m, "group_id"));
                }
            }
    }
}
