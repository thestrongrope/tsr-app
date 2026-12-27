using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Tsr.Shared.Api;

namespace Tsr.Platform.Api.Domain;

/// <summary>What a reviewer asked for when marking an item handled: whether to tell the sender, the note (null: none; always null when not telling) and the version it was released in (null: none).</summary>
internal sealed record FeedbackAsk(bool TellSender, string? Note, string? ReleasedVersion = null);

/// <summary>What became of telling the sender: the <c>tellResult</c> of the answer.</summary>
internal static class TellResult
{
    public const string NotAsked = "not_asked";
    public const string AlreadyHandled = "already_handled";
    public const string AlreadyTold = "already_told";
    public const string NoAccount = "no_account";
    public const string Told = "told";
}

/// <summary>The reviewer's answer to one feedback item: reading the request, and the texts of the message (issue 437).</summary>
internal static partial class FeedbackReply
{
    public const int MaxNoteLength = 500;

    public const int StartLength = 80;

    public const string Title = "Your feedback to TSR";

    private const string NoNote = "The TSR team has looked at it.";

    public const string BadVersion = "releasedVersion must be a version like 2.0.4";

    /// <summary>The optional body <c>{tellSender, note, releasedVersion}</c>. An app that does not know these fields sends none, which is "do not tell" and no version. Lengths are Unicode code points, as <see cref="FeedbackText"/> counts them.</summary>
    public static Result<FeedbackAsk> Read(JsonBody body)
    {
        ArgumentNullException.ThrowIfNull(body);
        var version = VersionOf(body.Get("releasedVersion"));
        if (!version.IsSuccess)
        {
            return Result.Fail<FeedbackAsk>(version.Error!);
        }

        var ask = ReadTelling(body);
        return ask.IsSuccess ? Result.Ok(ask.Value! with { ReleasedVersion = version.Value!.Length == 0 ? null : version.Value }) : ask;
    }

    /// <summary>The trimmed version, "" for none.</summary>
    private static Result<string> VersionOf(JsonElement raw)
    {
        if (raw.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return Result.Ok(string.Empty);
        }

        if (raw.ValueKind != JsonValueKind.String)
        {
            return Result.Fail<string>(BadVersion);
        }

        var version = raw.GetString()!.Trim();
        return version.Length == 0 || VersionPattern().IsMatch(version) ? Result.Ok(version) : Result.Fail<string>(BadVersion);
    }

    // N.N.N, ASCII digits only, each part bounded so the column's 14 characters always fit.
    [GeneratedRegex(@"^[0-9]{1,4}\.[0-9]{1,4}\.[0-9]{1,4}\z", RegexOptions.CultureInvariant)]
    private static partial Regex VersionPattern();

    private static Result<FeedbackAsk> ReadTelling(JsonBody body)
    {
        var tell = body.Get("tellSender").ValueKind;
        if (tell is JsonValueKind.Undefined or JsonValueKind.Null or JsonValueKind.False)
        {
            return Result.Ok(new FeedbackAsk(false, null));
        }

        if (tell is not JsonValueKind.True)
        {
            return Result.Fail<FeedbackAsk>("tellSender must be true or false");
        }

        var raw = body.Get("note");
        if (raw.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return Result.Ok(new FeedbackAsk(true, null));
        }

        // The database cannot store a NUL character.
        if (raw.ValueKind != JsonValueKind.String || raw.GetString()!.Contains('\0', StringComparison.Ordinal))
        {
            return Result.Fail<FeedbackAsk>("note must be text");
        }

        var note = raw.GetString()!.Trim();
        if (note.EnumerateRunes().Count() > MaxNoteLength)
        {
            return Result.Fail<FeedbackAsk>("note must be at most " + MaxNoteLength + " characters");
        }

        return Result.Ok(new FeedbackAsk(true, note.Length == 0 ? null : note));
    }

    /// <summary>The message: the inbox has the whole feedback, the push only its start, because a phone cuts long text and the push service refuses more than 4 KB.</summary>
    public static FeedbackNotice NoticeOf(int feedbackId, int token, string text, string? note, string? releasedVersion = null) =>
        new(feedbackId, token, Title, Body(text, note, releasedVersion), Body(StartOf(text), note, releasedVersion));

    /// <summary>The first <see cref="StartLength"/> characters on one line, with "…" when something was cut.</summary>
    internal static string StartOf(string text)
    {
        var line = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var runes = line.EnumerateRunes().ToList();
        if (runes.Count <= StartLength)
        {
            return line;
        }

        var start = new StringBuilder();
        foreach (var rune in runes.Take(StartLength))
        {
            start.Append(rune);
        }

        return start.ToString().TrimEnd() + "…";
    }

    // The version goes before the note: a note may end without punctuation.
    private static string Body(string text, string? note, string? releasedVersion)
    {
        var released = releasedVersion is null ? string.Empty : $"Released in version {releasedVersion}. ";
        return $"Thank you for your feedback: \"{text}\". {released}{note ?? NoNote}";
    }
}
