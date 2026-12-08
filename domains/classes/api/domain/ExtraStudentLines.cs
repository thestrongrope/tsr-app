using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>
/// PHP <c>ClassesModel::migrateExtraStudents</c>'s reading of <c>classes.extra_students</c> (classes.php:1517-1546): split on newline, trim each line, drop the lines PHP's <c>empty()</c> calls empty (blank, or the text "0"),
/// then each remaining line is "name" or "name, mobile" (split on commas, each part trimmed). The position counts every kept line, including one whose name is empty (such a line is skipped with the error
/// "Empty name skipped" but its position is used up). Attendance of an extra student is stored under that position (<c>class_attendance.token</c> with <c>extra_student = 1</c>).
/// </summary>
internal static class ExtraStudentLines
{
    /// <summary>Most lines one migration takes; PHP has none, but the text column holds 3000 characters and each name is a member, a profile and an enrolment in one transaction.</summary>
    public const int MaxLines = 200;

    public const string EmptyNameError = "Empty name skipped";

    internal sealed record Line(int Position, string Name, string Mobile);

    internal sealed record Parsed(IReadOnlyList<Line> Lines, IReadOnlyList<string> Errors, int KeptLines);

    public static Parsed Parse(string? text)
    {
        var lines = new List<Line>();
        var errors = new List<string>();
        var position = 0;
        foreach (var raw in (text ?? string.Empty).Split('\n'))
        {
            var line = PhpText.Trim(raw);
            if (IsPhpEmpty(line))
            {
                continue;
            }

            position++;
            var parts = line.Split(',').Select(PhpText.Trim).ToArray();
            if (IsPhpEmpty(parts[0]))
            {
                errors.Add(EmptyNameError);
                continue;
            }

            lines.Add(new Line(position, parts[0], parts.Length > 1 ? parts[1] : string.Empty));
        }

        return new Parsed(lines, errors, position);
    }

    // PHP empty(): the empty text and "0".
    private static bool IsPhpEmpty(string value) => value.Length == 0 || value == "0";
}
