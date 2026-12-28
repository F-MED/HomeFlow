using System.Text.Json;
using HomeFlow.Domain;
namespace HomeFlow.Application;

public record Incoming(string Id, string From, string Text, string? MediaId = null, string Type = "text", string? Group = null);
public record ChatOptions(string[] Phones, string? Group, bool Vision);
public sealed class Messenger(IChat chat, IPhotos photos, ChatOptions options, Capture capture, IAssistant assistant, IStore store, IUpdates updates, TimeProvider clock)
{
    public async Task Receive(Incoming m)
    {
        if (!options.Phones.Contains(m.From) || m.Group != null && (string.IsNullOrEmpty(options.Group) || m.Group != options.Group)) return;
        string key = "pending:" + m.From + ":" + m.Group;
        var now = clock.GetUtcNow();
        var h = await store.Read();
        if (h.Messages.ContainsKey(m.Id)) return;
        var text = m.Text.Trim();
        string reply;
        if (text.ToLowerInvariant() is "sim" or "yes" or "confirmar" && h.Messages.Remove(key, out var pending))
        {
            var (created, draft) = JsonSerializer.Deserialize<Pending>(pending)!;
            if (now - created > TimeSpan.FromMinutes(15)) reply = "Expirado / Expired";
            else
            {
                Capture.Commit(h, draft, now);
                reply = "Salvo / Saved";
            }
        }
        else
        {
            h.Messages.Remove(key);
            if (text.ToLowerInvariant() is "cancelar" or "cancel" or "não" or "no") reply = "Cancelado / Cancelled";
            else
            {
                Guid? photo = null;
                Attachment? attachment = null;
                if (m.MediaId != null)
                {
                    var (bytes, type) = await chat.Media(m.MediaId);
                    if (m.Type == "audio") text = await assistant.Transcribe(bytes, type);
                    else
                    {
                        Media.Validate(bytes, type);
                        if (options.Vision) attachment = new(bytes, type);
                        if (!text.StartsWith("recibo", StringComparison.OrdinalIgnoreCase)) photo = await photos.Put(bytes, type);
                    }
                }
                var proposal = await capture.Draft(h, h.Local(now), text, photo, attachment);
                reply = Capture.Describe(h, proposal, h.Local(now));
                if (reply == "") reply = "Lista vazia / Empty";
                if (proposal.Intent is not ("list" or "today" or "unclear"))
                {
                    h.Messages[key] = JsonSerializer.Serialize(new Pending(now, proposal));
                    reply += "\nConfirmar? Sim / Cancelar · Yes / Cancel";
                }
            }
        }
        h.Messages[m.Id] = "ok";
        if (h.Messages.Count > 4096) h.Messages.Remove(h.Messages.Keys.First(x => !x.StartsWith("pending:")));
        Rule.Require(await store.Save(h, h.Revision), "conflict");
        await updates.Notify();
        await chat.Send(m.Group ?? m.From, reply.Length > 4000 ? reply[..4000] : reply);
    }
    record Pending(DateTimeOffset Created, Proposal Draft);
}
