using System.Text.Json;
using Tsr.Shared.Api;

namespace Tsr.Platform.Api.Domain;

/// <summary>One change of feedback asked for, its values checked: the item it marks, or the request it records.</summary>
internal sealed record FeedbackStep(string Action, long Id = 0, FeedbackAsk? Ask = null, bool NoteGiven = false, FeedbackRecording? Recording = null);

/// <summary>
/// Reading a change of feedback asked for. The values have the names the screen's routes use and are read by the routes' own readers, so a refusal is in the same words.
/// Two values differ from a route: <c>tellSender</c> is true when not given, and the clientId of a record is made here.
/// </summary>
internal static class FeedbackSteps
{
    public const string Start = "start_feedback";
    public const string Unstart = "unstart_feedback";
    public const string Reopen = "reopen_feedback";
    public const string Close = "close_feedback";
    public const string Record = "record_feedback";

    private static readonly Dictionary<string, string[]> Fields = new(StringComparer.Ordinal)
    {
        [Start] = ["id"],
        [Unstart] = ["id"],
        [Reopen] = ["id"],
        [Close] = ["id", "note", "releasedVersion", "tellSender"],
        [Record] = ["memberToken", "text", "operational"],
    };

    public static IReadOnlyList<string> Actions { get; } = [.. Fields.Keys];

    public static Result<FeedbackStep> Read(string action, JsonElement values)
    {
        if (!Fields.TryGetValue(action, out var taken))
        {
            return Result.Fail<FeedbackStep>("Unknown action");
        }

        if (values.ValueKind != JsonValueKind.Object)
        {
            return Result.Fail<FeedbackStep>("Each change must be an object");
        }

        var parsed = JsonBody.Parse(System.Text.Encoding.UTF8.GetBytes(values.GetRawText()));
        if (!parsed.IsSuccess)
        {
            return Result.Fail<FeedbackStep>(parsed.Error!);
        }

        if (values.EnumerateObject().Select(p => p.Name).FirstOrDefault(p => !taken.Contains(p, StringComparer.Ordinal)) is { } unknown)
        {
            return Result.Fail<FeedbackStep>("Unknown field: " + (unknown.Length <= 100 ? unknown : unknown[..100]));
        }

        if (action == Record)
        {
            return ReadRecord(values);
        }

        var id = parsed.Value!.Get("id");
        if (id.ValueKind != JsonValueKind.Number || !id.TryGetInt64(out var number) || number <= 0)
        {
            return Result.Fail<FeedbackStep>(FeedbackReview.NotFound);
        }

        return action == Close ? ReadClose(number, values, parsed.Value!) : Result.Ok(new FeedbackStep(action, number));
    }

    private static Result<FeedbackStep> ReadClose(long id, JsonElement values, JsonBody sent)
    {
        var tell = sent.Get("tellSender");
        var body = tell.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null ? With(values, "tellSender", w => w.WriteBoolean("tellSender", true)) : sent;
        var ask = FeedbackReply.Read(body);
        if (!ask.IsSuccess)
        {
            return Result.Fail<FeedbackStep>(ask.Error!);
        }

        var note = sent.Get("note");
        var noteGiven = note.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(note.GetString());
        return Result.Ok(new FeedbackStep(Close, id, ask.Value, noteGiven));
    }

    private static Result<FeedbackStep> ReadRecord(JsonElement values)
    {
        var recording = FeedbackRecord.Read(With(values, "clientId", w => w.WriteString("clientId", Guid.NewGuid().ToString())));
        return recording.IsSuccess ? Result.Ok(new FeedbackStep(Record, Recording: recording.Value)) : Result.Fail<FeedbackStep>(recording.Error!);
    }

    // The values with one of them written here. They were parsed before, so this parses too.
    private static JsonBody With(JsonElement values, string name, Action<Utf8JsonWriter> write)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            foreach (var property in values.EnumerateObject().Where(p => !p.NameEquals(name)))
            {
                property.WriteTo(writer);
            }

            write(writer);
            writer.WriteEndObject();
        }

        return JsonBody.Parse(stream.ToArray()).Value!;
    }
}
