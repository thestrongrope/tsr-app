using System.Globalization;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>The reminder of the class forms and MCQs a teacher has pending: sent by the pending report's nudge and shown by the saved reports' WhatsApp button.</summary>
internal static class PendingMessage
{
    private const int BodyLimit = 500;
    private const string Title = "Pending C Form Reminder";

    /// <summary>The greeting and the sign-off every message to a teacher has, around its own lines.</summary>
    public static string Around(string lines) => "Salaamun Alaikum\n\n" + lines + "\n\nTSR CC Team";

    /// <summary>
    /// PHP PendingNudgeModel::message: the wording every pending C-form reminder shares (English, no name, no form of address). One block per class with its pending dates under the count, the body at most 500
    /// characters: the first class that does not fit gives as many dates as do and "and N more", then "…and N more classes (M forms)" for the rest. A date of another year than <paramref name="periodEnd"/>'s carries its year. The heading is the title.
    /// </summary>
    public static (string Title, string Body) Of(PendingRules.PendingTeacher teacher, DateOnly periodEnd)
    {
        ArgumentNullException.ThrowIfNull(teacher);
        var classes = teacher.Classes;
        var all = classes.Select(c => Block(c, periodEnd, c.Dates.Count)).ToList();
        var whole = Render(all);
        if (Fits(whole))
        {
            return (Title, whole);
        }

        var shown = 0;
        while (shown < classes.Count && Fits(Render(WithRest(all.Take(shown + 1), classes.Skip(shown + 1)))))
        {
            shown++;
        }

        return (Title, Render(Cut(all.Take(shown), classes.Skip(shown).ToList(), periodEnd)));
    }

    // The blocks already shown, then the next class with as many dates as fit (at least one), then the line of the classes left out.
    private static List<string> Cut(IEnumerable<string> shown, List<PendingRules.PendingClass> left, DateOnly periodEnd)
    {
        var blocks = shown.ToList();
        if (left.Count > 0)
        {
            for (var dates = left[0].Dates.Count - 1; dates > 0; dates--)
            {
                var candidate = WithRest(blocks.Append(Block(left[0], periodEnd, dates)), left.Skip(1));
                if (Fits(Render(candidate)))
                {
                    return candidate;
                }
            }
        }

        return WithRest(blocks, left);
    }

    private static List<string> WithRest(IEnumerable<string> blocks, IEnumerable<PendingRules.PendingClass> rest)
    {
        var shown = blocks.ToList();
        var left = rest.ToList();
        if (left.Count == 0)
        {
            return shown;
        }

        var forms = left.Sum(c => c.NotFilled);
        var counted = forms == 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" ({forms} {(forms == 1 ? "form" : "forms")})");
        shown.Add(string.Create(CultureInfo.InvariantCulture, $"…and {left.Count} more {(left.Count == 1 ? "class" : "classes")}{counted}"));
        return shown;
    }

    private static string Render(IEnumerable<string> blocks) => Around(string.Join("\n\n", blocks));

    private static bool Fits(string body) => PhpText.CodePointCount(body) <= BodyLimit;

    private static string Block(PendingRules.PendingClass c, DateOnly periodEnd, int dates)
    {
        var lines = new List<string> { "Class Number: " + c.Class };
        if (c.NotFilled > 0)
        {
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"Pending C Form(s): {c.NotFilled}"));
            var listed = string.Join(", ", c.Dates.Take(dates).Select(d => Short(d, periodEnd)));
            var more = c.Dates.Count - dates;
            lines.Add(more == 0 ? listed : string.Create(CultureInfo.InvariantCulture, $"{listed} and {more} more"));
        }

        if (c.McqPending > 0)
        {
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"Pending MCQ(s): {c.McqPending}"));
        }

        return string.Join('\n', lines);
    }

    private static string Short(string date, DateOnly periodEnd)
    {
        var day = DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        return day.ToString(day.Year == periodEnd.Year ? "d MMM" : "d MMM yyyy", CultureInfo.InvariantCulture);
    }
}
