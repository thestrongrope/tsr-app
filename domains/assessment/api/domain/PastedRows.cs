using System.Text;

namespace Tsr.Assessment.Api.Domain;

/// <summary>
/// Rows copied from a spreadsheet, as the clipboard holds them: cells parted by tabs, rows by line breaks, and a cell that holds either of them
/// in quotes. Columns A to M as the sheet had them, read into lessons by <see cref="StandardMcqRows"/>. Every row that cannot be saved is named.
/// </summary>
internal static class PastedRows
{
    private const int Columns = 13;

    internal sealed record RowFault(int Row, string Fault);

    internal sealed record Lesson(string Code, McqContent Content);

    internal sealed record Result(IReadOnlyList<Lesson> Lessons, IReadOnlyList<RowFault> Faults);

    public static Result Read(string? text, McqLanguage language)
    {
        var rows = Parse(text ?? string.Empty);
        if (rows.All(IsBlank))
        {
            return new Result([], [new RowFault(1, "There are no rows")]);
        }

        var lessons = StandardMcqRows.Group(rows).Select(quiz => new Lesson(Code(quiz.Code), ContentOf(quiz))).ToList();
        return new Result(lessons, Faults(rows, language));
    }

    public static IReadOnlyList<IReadOnlyList<string>> Parse(string text)
    {
        var rows = new List<IReadOnlyList<string>>();
        var row = new List<string>();
        var at = 0;
        var clean = text.Replace("\0", string.Empty, StringComparison.Ordinal).Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        while (at < clean.Length)
        {
            var (cell, end) = Cell(clean, at);
            row.Add(cell);
            at = end + 1;
            if (end < clean.Length && clean[end] == '\t')
            {
                // A tab at the very end is one more, empty, cell: the row is closed below.
                if (at == clean.Length)
                {
                    row.Add(string.Empty);
                }

                continue;
            }

            rows.Add(row);
            row = [];
        }

        if (row.Count > 0)
        {
            rows.Add(row);
        }

        return rows;
    }

    // The cell that starts at this place, and where its tab or line break is.
    private static (string Cell, int End) Cell(string text, int at)
    {
        if (text[at] == '"' && Quoted(text, at) is { } quoted)
        {
            return quoted;
        }

        var end = text.AsSpan(at).IndexOfAny('\t', '\n');
        end = end < 0 ? text.Length : at + end;
        return (text[at..end], end);
    }

    // A cell is quoted only when its closing quote ends it: a sheet copies "Tawheed" means? as it stands.
    private static (string Cell, int End)? Quoted(string text, int at)
    {
        var cell = new StringBuilder();
        for (var i = at + 1; i < text.Length; i++)
        {
            if (text[i] != '"')
            {
                cell.Append(text[i]);
                continue;
            }

            if (i + 1 < text.Length && text[i + 1] == '"')
            {
                cell.Append('"');
                i++;
                continue;
            }

            return i + 1 == text.Length || text[i + 1] is '\t' or '\n' ? (cell.ToString(), i + 1) : null;
        }

        return null;
    }

    private static List<RowFault> Faults(IReadOnlyList<IReadOnlyList<string>> rows, McqLanguage language)
    {
        var faults = new List<RowFault>();
        var codeOfLesson = new Dictionary<string, string>(StringComparer.Ordinal);
        var lessonOfCode = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            if (IsBlank(row))
            {
                continue;
            }

            var lesson = StandardMcqRows.KeyOf(row);
            var code = Code(At(row, 0));
            var fault = RowFaultOf(row, language) ?? Clash(codeOfLesson, lessonOfCode, lesson, code);
            if (fault is not null)
            {
                faults.Add(new RowFault(index + 1, fault));
            }
        }

        return faults;
    }

    private static string? RowFaultOf(IReadOnlyList<string> row, McqLanguage language)
    {
        if (row.Skip(Columns).Any(cell => !string.IsNullOrWhiteSpace(cell)))
        {
            return "There are more than 13 columns";
        }

        var code = Code(At(row, 0));
        // The reader of the rows takes a topic of 0 for none.
        var topic = At(row, 1) == "0" ? string.Empty : At(row, 1);
        var heading = new McqContent(topic, At(row, 2), At(row, 3), At(row, 4), []);
        var question = new McqQuestion(At(row, 5), At(row, 6), At(row, 7), At(row, 8), At(row, 9), At(row, 10), At(row, 11), At(row, 12));
        var fault = McqField.Required("code", McqLanguage.TailOf(code), McqField.Code - 3) ?? heading.HeadingFault() ?? question.Missing() ?? question.Fault();
        if (fault is not null)
        {
            return fault;
        }

        return McqLanguage.OfCode(code) is { } of && of != language ? $"The code is for {of.Name}, not {language.Name}" : null;
    }

    private static string? Clash(Dictionary<string, string> codeOfLesson, Dictionary<string, string> lessonOfCode, string lesson, string code)
    {
        if (codeOfLesson.TryGetValue(lesson, out var first))
        {
            return string.Equals(first, code, StringComparison.OrdinalIgnoreCase) ? null : "The code differs from the other rows of this lesson";
        }

        codeOfLesson[lesson] = code;
        return lessonOfCode.TryAdd(McqLanguage.TailOf(code), lesson) ? null : "Another lesson in these rows has this code";
    }

    private static McqContent ContentOf(StandardMcqRows.Quiz quiz) => new McqContent(
        quiz.Topic,
        quiz.Subject,
        quiz.Lesson,
        quiz.Name,
        [.. quiz.Questions.Select(q => new McqQuestion(q.Text, q.Answer, q.Option1, q.Option2, q.Option3, q.Reason1, q.Reason2, q.Reason3))]).Cleaned();

    private static string Code(string? cell) => (cell ?? string.Empty).Trim();

    private static bool IsBlank(IReadOnlyList<string> row) => row.All(string.IsNullOrWhiteSpace);

    private static string At(IReadOnlyList<string> row, int index) => index < row.Count ? row[index] : string.Empty;
}
