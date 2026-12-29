using System.Text.Json;

namespace Tsr.Reporting.Api.Domain;

/// <summary>A question about one student as it is kept: the member number and the class, never a name. Its dates and short name are beside it.</summary>
internal sealed record StudentQuestion(int Student, int ClassId, IReadOnlyList<string> Parts)
{
    public const string Attendance = "attendance";
    public const string Mcqs = "mcqs";
    public const string Recitation = "recitation";
    public const string AskAgain = "Ask this again in your AI app";

    /// <summary>The parts of a record, in the order they are written.</summary>
    public static readonly IReadOnlyList<string> AllParts = [Attendance, Mcqs, Recitation];

    public string ToJson() => JsonSerializer.Serialize(this, ReportingJson.Answers.StudentQuestion);

    /// <summary>The question about a student a kept definition holds; null for a question about classes.</summary>
    public static StudentQuestion? Parse(string definition)
    {
        using var json = JsonDocument.Parse(definition);
        return json.RootElement.TryGetProperty("student", out _) ? json.RootElement.Deserialize(ReportingJson.Answers.StudentQuestion) : null;
    }

    /// <summary>The parts and the period in words.</summary>
    public string InWords(int? days, string? from, string? to)
    {
        var parts = Parts.Select(p => p == Mcqs ? "MCQs" : p).ToList();
        var listed = parts.Count == 1 ? parts[0] : string.Join(", ", parts.SkipLast(1)) + " and " + parts[^1];
        var period = (days, from, to) switch
        {
            ({ } last, _, _) => $"Last {last} days",
            (null, null, null) => "Last 30 days",
            (null, { }, { }) => $"{from} to {to}",
            (null, { }, null) => $"From {from}",
            _ => $"The 30 days up to {to}",
        };
        return char.ToUpperInvariant(listed[0]) + listed[1..] + ". " + period;
    }
}
