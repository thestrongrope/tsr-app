using System.Globalization;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>
/// The words of the changes of classes asked for through an AI app. A class is named by its code, level and teacher, never by its name; a member a line names is listed with it, which is what
/// an account deletion looks for; and what people typed cannot break a line. The short text after each line is what the app sends back to make it.
/// </summary>
internal static class ClassChangeLines
{
    internal sealed record Difference(string Label, string Old, string New);

    /// <summary>What people typed, inside a line of classes: its quotation marks are made single, so that it cannot end the quotes around it and pass for another detail.</summary>
    public static string Typed(string text) => text.Replace('"', '\'');

    /// <summary>A slot as a change takes it; <paramref name="day"/> is 1 (Monday) to 7.</summary>
    public static ClassTime TimeOf(int day, int hour, int minute, string? timezone) => new(
        ((DayOfWeek)(day % 7)).ToString().ToLowerInvariant(), string.Create(CultureInfo.InvariantCulture, $"{hour:00}:{minute:00}"), timezone ?? string.Empty);

    public static string Words(ClassTime t) =>
        t.Day.Length == 0 ? $"{t.Time} {t.Timezone}" : $"{char.ToUpperInvariant(t.Day[0])}{t.Day[1..]} {t.Time} {t.Timezone}";

    public static string Person(int token, string name) =>
        string.Create(CultureInfo.InvariantCulture, $"{(name.Length == 0 ? "a member" : Typed(name))} ({token})");

    public static string Class(string code, string level, int? teacher, string name) =>
        $"class {code} ({Typed(level)}, {(teacher is int token ? Person(token, name) : "no teacher")})";

    public static ChangeLine Opened(
        string code, string level, ClassWrites.NewClass opened, string teacher, IEnumerable<ClassTime> times, ClassWrites.Optional more, IEnumerable<string> tags)
    {
        var who = Person(opened.Teacher, teacher);
        var language = ClassWrites.LanguageName(more.LanguageId);
        var named = Typed(string.Join(", ", tags));
        var text = $"Open class {code}: {(opened.Gender == 1 ? "gents" : "ladies")}, {level}, teacher {who}, location \"{Typed(opened.Location)}\", city \"{Typed(opened.City)}\", country \"{Typed(opened.Country)}\", "
            + $"times {string.Join(", ", times.Select(Words))}. "
            + (more.StartedOn is null ? "No start date. " : $"Start date {more.StartedOn}. ")
            + (language is null ? "No language. " : $"Language {language}. ")
            + $"{more.Format}. "
            + (more.Address is null ? "No address. " : $"Address \"{Typed(more.Address)}\". ")
            + (named.Length == 0 ? "No tags." : $"Tags {named}.");
        return Line(text, null, null, [opened.Teacher], $"Open class {code} ({level}, {who}).");
    }

    public static ChangeLine Changed(string head, int? teacher, IReadOnlyList<Difference> differences, (int From, string FromWords, int To, string ToWords)? teachers)
    {
        var text = $"Change {head}: {string.Join("; ", differences.Select(d => $"{d.Label} from {d.Old} to {d.New}"))}.";
        var members = Teacher(teacher);
        if (teachers is { } t)
        {
            text += $" {t.FromWords} loses the class and {t.ToWords} gets it.";
            members.Add(t.To);
        }

        return Line(
            text, string.Join("; ", differences.Select(d => $"{d.Label} {d.Old}")), string.Join("; ", differences.Select(d => $"{d.Label} {d.New}")), members,
            $"Change {head}: {string.Join("; ", differences.Select(d => d.Label == "teacher" ? $"teacher from {d.Old} to {d.New}" : $"{d.Label} to {d.New}"))}.");
    }

    public static ChangeLine Times(string head, int? teacher, IReadOnlyList<string> was, IReadOnlyList<string> will, IReadOnlyList<(ClassTime Time, int Reminders)> stopped, bool topics)
    {
        var (old, next) = (Week(was), Week(will));
        var text = $"Change the times of {head} from {old} to {next}."
            + string.Concat(stopped.Select(s => string.Create(
                CultureInfo.InvariantCulture, $" This stops {s.Reminders} {(s.Reminders == 1 ? "reminder" : "reminders")} set for {Words(s.Time)}.")))
            + (topics ? " Its topics go with it." : string.Empty);
        return Line(text, old, next, Teacher(teacher), $"Change the times of {head} to {next}.");
    }

    public static ChangeLine Closed(string head, int? teacher, DeactivationRules.Input input, int students, int reminders)
    {
        var how = input.Type == "completed" ? "completed" : "shut down";
        var leave = string.Create(CultureInfo.InvariantCulture, $"{students} {(students == 1 ? "student leaves" : "students leave")} the class");
        var stop = string.Create(CultureInfo.InvariantCulture, $"{reminders} {(reminders == 1 ? "reminder stops" : "reminders stop")}");
        var text = string.Create(
            CultureInfo.InvariantCulture,
            $"Close {head} as {how} on {input.EffectiveDate:yyyy-MM-dd}, reason \"{Typed(input.Reason)}\". {leave}. Its days and times are removed. {stop}. TSR cannot reopen it.");
        return Line(text, "open", how, Teacher(teacher), $"Close {head} as {how}: {leave}. TSR cannot reopen it.");
    }

    private static string Week(IReadOnlyList<string> times) => times.Count == 0 ? "no times" : string.Join(", ", times);

    private static List<int> Teacher(int? teacher) => teacher is int token ? [token] : [];

    private static ChangeLine Line(string text, string? old, string? next, IReadOnlyList<int> members, string confirm) =>
        new(ChangeLine.Plain(text), old is null ? null : ChangeLine.Plain(old), next is null ? null : ChangeLine.Plain(next), members, ChangeLine.Plain(confirm));
}
