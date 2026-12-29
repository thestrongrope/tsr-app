using System.Text.Json;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>What a syllabus hard copy request and its closing may hold (issue 400), apart from any database.</summary>
internal static class CopyRequestRules
{
    public const string Open = "open";
    public const string Cancelled = "cancelled";

    private const string Fulfilled = "fulfilled";
    private const string Declined = "declined";
    private const int MaxCopies = 500;
    private const int MaxNote = 500;

    internal sealed record NewCopyRequest(int SyllabusId, int Copies, string? Note);

    internal sealed record CloseInput(string Status, string? Note);

    public static Result<NewCopyRequest> NewRequest(JsonBody body)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (!TryWhole(body.Get("syllabusId"), out var item))
        {
            return Result.Fail<NewCopyRequest>("syllabusId is required");
        }

        if (!TryWhole(body.Get("copies"), out var copies) || copies is < 1 or > MaxCopies)
        {
            return Result.Fail<NewCopyRequest>("copies must be a whole number from 1 to 500");
        }

        var note = NoteOf(body);
        return note.IsSuccess ? Result.Ok(new NewCopyRequest(item, copies, TextOrNull(note.Value!))) : Result.Fail<NewCopyRequest>(note.Error!);
    }

    public static Result<CloseInput> Closing(JsonBody body)
    {
        ArgumentNullException.ThrowIfNull(body);
        var status = body.Get("status");
        if (status.ValueKind != JsonValueKind.String || status.GetString() is not (Fulfilled or Declined))
        {
            return Result.Fail<CloseInput>("status must be fulfilled or declined");
        }

        var note = NoteOf(body);
        return note.IsSuccess ? Result.Ok(new CloseInput(status.GetString()!, TextOrNull(note.Value!))) : Result.Fail<CloseInput>(note.Error!);
    }

    /// <summary>The number of copies the form starts with: one for each active student, within what may be asked for.</summary>
    public static int Offered(int activeStudents) => Math.Clamp(activeStudents, 1, MaxCopies);

    /// <summary>A status the desk's list can be narrowed to; none given is every status.</summary>
    public static bool IsFilter(string? status) => string.IsNullOrEmpty(status) || status is Open or Fulfilled or Declined or Cancelled;

    private static bool TryWhole(JsonElement value, out int number)
    {
        number = 0;
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out number);
    }

    // The note, trimmed; "" when there is none. A NUL byte is refused: PostgreSQL text cannot hold one.
    private static Result<string> NoteOf(JsonBody body)
    {
        var value = body.Get("note");
        if (value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return Result.Ok(string.Empty);
        }

        var text = value.ValueKind == JsonValueKind.String ? PhpText.Trim(value.GetString()!) : null;
        return text is null || PhpText.CodePointCount(text) > MaxNote || text.Contains('\0', StringComparison.Ordinal)
            ? Result.Fail<string>("note must be text of at most 500 characters")
            : Result.Ok(text);
    }

    private static string? TextOrNull(string text) => text.Length == 0 ? null : text;
}
