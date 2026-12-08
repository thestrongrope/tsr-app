using System.Globalization;

namespace Tsr.Classes.Api.Domain;

/// <summary>PHP <c>PendingNudgeModel::weeklyMessage</c> and its constants: the text of the weekly missing-conduction reminder, word for word.</summary>
internal static class ConductionReminder
{
    private const string Greeting = "Salaamun Alaikum";
    private const string Heading = "Pending C Form Reminder";
    private const string SignOff = "TSR CC Team";

    /// <summary>One class and the dates its teacher has not recorded.</summary>
    internal sealed record ClassDates(string Code, IReadOnlyList<DateOnly> Missing);

    /// <summary>The greeting, the heading, a block per class (its dates oldest first, as dd-MMM-yyyy), the link and the sign-off, a blank line between each.</summary>
    public static string Message(IReadOnlyList<ClassDates> classes, string link)
    {
        var parts = new List<string> { Greeting, Heading };
        parts.AddRange(classes.Select(Block));
        parts.Add("Link: " + link);
        parts.Add(SignOff);
        return string.Join("\n\n", parts);
    }

    private static string Block(ClassDates c)
    {
        var dates = c.Missing.Order().ToList();
        var lines = new List<string> { "Class Number: " + c.Code, string.Create(CultureInfo.InvariantCulture, $"Pending C Form(s): {dates.Count}"), "Date(s):" };
        for (var i = 0; i < dates.Count; i++)
        {
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"{i + 1}. ") + dates[i].ToString("dd-MMM-yyyy", CultureInfo.InvariantCulture));
        }

        return string.Join('\n', lines);
    }
}
