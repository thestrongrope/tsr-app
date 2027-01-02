namespace Tsr.Assessment.Api.Domain;

/// <summary>A language of the MCQ page: its key, its id in the standard MCQ tables, its name and the letters its codes start with.</summary>
internal sealed record McqLanguage(string Id, int LanguageId, string Name, string Prefix)
{
    public const string English = "en";

    public static readonly IReadOnlyList<McqLanguage> All =
    [
        new(English, 1, "English", "EN"),
        new("ur", 2, "Roman Urdu", "UR"),
        new("gu", 3, "Gujarati", "GU"),
    ];

    public static McqLanguage? Of(string? id) => All.FirstOrDefault(l => l.Id == id);

    /// <summary>The language whose letters the code starts with; null for a code without any.</summary>
    public static McqLanguage? OfCode(string code) => All.FirstOrDefault(l => code.StartsWith(l.Prefix + "-", StringComparison.OrdinalIgnoreCase));

    /// <summary>The code without its language letters: what ties the three texts of a lesson.</summary>
    public static string TailOf(string code) => OfCode(code) is { } language ? code[(language.Prefix.Length + 1)..] : code;

    public string CodeOf(string tail) => Prefix + "-" + tail;
}

/// <summary>The levels a standard MCQ is offered to, by their class level id.</summary>
internal static class McqLevels
{
    internal sealed record Level(int Id, string Name);

    public static readonly IReadOnlyList<Level> All = [new(2, "Abuzar"), new(3, "Miqdad"), new(4, "Ammar")];

    public static bool Known(int id) => All.Any(l => l.Id == id);

    public static string NameOf(int id) => All.Single(l => l.Id == id).Name;
}

/// <summary>One question with its right answer, up to three others and why each of them is not right.</summary>
internal sealed record McqQuestion(
    string? Question, string? Answer, string? Option1, string? Option2, string? Option3, string? Reason1, string? Reason2, string? Reason3)
{
    /// <summary>The text with no null question or answer and no empty other answer or reason.</summary>
    public McqQuestion Cleaned() => new(
        Question ?? string.Empty, Answer ?? string.Empty, Blank(Option1), Blank(Option2), Blank(Option3), Blank(Reason1), Blank(Reason2), Blank(Reason3));

    /// <summary>What a question must have before classes get it. A draft may still lack it.</summary>
    public string? Missing() => McqField.Filled("question", Question) ?? McqField.Filled("right answer", Answer);

    /// <summary>Why the question cannot be saved; null when it can.</summary>
    public string? Fault() =>
        McqField.Optional("question", Question, McqField.Long)
        ?? McqField.Optional("right answer", Answer, McqField.Long)
        ?? McqField.Optional("first other answer", Option1, McqField.Long)
        ?? McqField.Optional("second other answer", Option2, McqField.Long)
        ?? McqField.Optional("third other answer", Option3, McqField.Long)
        ?? McqField.Optional("reason of the first other answer", Reason1, McqField.Long)
        ?? McqField.Optional("reason of the second other answer", Reason2, McqField.Long)
        ?? McqField.Optional("reason of the third other answer", Reason3, McqField.Long);

    private static string? Blank(string? value) => string.IsNullOrEmpty(value) ? null : value;
}

/// <summary>A lesson's text in one language: its headings and all its questions, saved whole.</summary>
internal sealed record McqContent(string? Topic, string? Subject, string? Lesson, string? Name, IReadOnlyList<McqQuestion>? Questions)
{
    public McqContent Cleaned() => new(
        (Topic ?? string.Empty).Trim(),
        (Subject ?? string.Empty).Trim(),
        Lesson ?? string.Empty,
        Name ?? string.Empty,
        [.. (Questions ?? []).Select(q => (q ?? new McqQuestion(null, null, null, null, null, null, null, null)).Cleaned())]);

    /// <summary>Why the headings cannot be saved; null when they can.</summary>
    public string? HeadingFault() =>
        McqField.Required("topic", Topic, McqField.Long)
        ?? McqField.Optional("subject", Subject, McqField.Long)
        ?? McqField.Optional("lesson", Lesson, McqField.Long)
        ?? McqField.Optional("name", Name, McqField.Name);

    /// <summary>Why the text cannot be saved; null when it can. Only on a cleaned text.</summary>
    public string? Fault() => HeadingFault() ?? FirstOfQuestions(question => question.Fault());

    /// <summary>What is still to be written before the text can be put in use; null when nothing is. Only on a cleaned text.</summary>
    public string? Missing() => Questions!.Count == 0 ? "Add a question before putting it in use." : FirstOfQuestions(question => question.Missing());

    private string? FirstOfQuestions(Func<McqQuestion, string?> check) =>
        Questions!.Select((question, index) => check(question) is { } fault ? $"Question {index + 1}: {fault}" : null).FirstOrDefault(f => f is not null);

    /// <summary>The same words in the same places. Only on two cleaned texts.</summary>
    public bool SameAs(McqContent other) =>
        Topic == other.Topic && Subject == other.Subject && Lesson == other.Lesson && Name == other.Name && Questions!.SequenceEqual(other.Questions!);
}

/// <summary>The checks of one field. The limits are those of the standard MCQ tables, so that what is saved can be put in use.</summary>
internal static class McqField
{
    public const int Long = 500;
    public const int Name = 100;
    public const int Code = 200;

    public static string? Filled(string field, string? value) => string.IsNullOrWhiteSpace(value) ? $"The {field} is empty" : null;

    public static string? Required(string field, string? value, int limit) => Filled(field, value) ?? Optional(field, value, limit);

    public static string? Optional(string field, string? value, int limit)
    {
        if (value is null)
        {
            return null;
        }

        if (value.Contains('\0'))
        {
            return $"The {field} has a character that cannot be saved";
        }

        return value.EnumerateRunes().Count() > limit ? $"The {field} is longer than {limit} characters" : null;
    }
}
