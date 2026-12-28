using HomeFlow.Domain;
namespace HomeFlow.Application;

public interface IStore
{
    Task<Household> Read();
    Task<bool> Save(Household home, long expected);
}
public interface IPhotos
{
    Task<Guid> Put(byte[] bytes, string type);
    Task<(byte[] Bytes, string Type)?> ReadPhoto(Guid id);
}
public interface IPins
{
    string Encode(string pin);
    bool Check(string pin, string hash);
}
public interface IUpdates { Task Notify(); }
public interface IAssistant
{
    Task<string> Transcribe(byte[] bytes, string mime);
    Task<string> Interpret(string text, byte[]? photo, string type);
}
public record Device(string Label, string Entity, string Provider, bool AllowControl = false);
public interface IAutomation
{
    Task<string> State(Device device);
    Task Switch(Device device, bool on);
}
public interface IChat
{
    Task Send(string phone, string message);
    Task<(byte[] Bytes, string Type)> Media(string id);
}
public record Attachment(byte[] Bytes, string Type);
public static class Media
{
    public static void Validate(byte[] data, string type) =>
        Rule.Require(data.Length is > 8 and <= 3000000 && (type switch
        {
            "image/jpeg" => data.AsSpan().StartsWith(new byte[] { 255, 216, 255 }),
            "image/png" => data.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
            "image/webp" => data.Length > 12 && data.AsSpan(8, 4).SequenceEqual("WEBP"u8),
            _ => false
        }), "image");
}
