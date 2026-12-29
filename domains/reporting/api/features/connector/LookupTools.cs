using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Tsr.Classes.Api;
using Tsr.Reporting.Api.Domain;

namespace Tsr.Reporting.Api.Features.Connector;

/// <summary>
/// The lookups of people and classes (REP-R120 to R131). Who is found and what is shown of them is classes'; here are the arguments and the shape of the answer.
/// Nothing is kept of a lookup, and what was typed or found goes to no log and no record.
/// </summary>
internal static class LookupTools
{
    public const string FindPeople = "find_people";
    public const string FindClasses = "find_classes";

    private const string SayWho = "Say who to look for: name, number, email, phone, class, level, teacher, city, country or role";
    private const string SayWhich = "Say which classes to look for: code, level, teacher, gender, city, country, address, weekday, state or closing dates";
    private const string Nobody = "Nobody found among the people you may see";
    private const string BadGender = "The argument gender must be 1 (gents) or 2 (ladies)";
    private const int ShortestText = 2;
    private const int LongestText = 100;
    private const int MostRows = 200;

    private static readonly string[] Roles = ["student", "teacher", "none"];
    private static readonly string[] States = ["active", "closed", "all"];
    private static readonly string[] Weekdays = ["monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday"];

    public static async Task<ToolOutcome> PeopleAsync(ToolCall call)
    {
        var (asked, matched, offset, refusal) = PeopleArguments(call.Arguments);
        if (refusal is not null)
        {
            return ToolOutcome.Refused(refusal);
        }

        var result = await Lookups(call).FindPeopleAsync(call.Caller, asked, call.Ct);
        if (result.Refusal is { } refused)
        {
            return ToolOutcome.Refused(refused);
        }

        var found = result.People;
        if (found.Count == 0)
        {
            return Nothing(Nobody);
        }

        var spelt = matched with
        {
            Cities = asked.City is null ? null : Spellings(found.Select(p => p.City)),
            Countries = asked.Country is null ? null : Spellings(found.Select(p => p.Country)),
        };
        var answer = new PeopleAnswer(spelt, [.. found.Skip(offset).Take(MostRows).Select(Of)], found.Count, Next(offset, found.Count));
        return Found(JsonSerializer.Serialize(answer, ReportingJson.Answers.PeopleAnswer), found.Count);
    }

    public static async Task<ToolOutcome> ClassesAsync(ToolCall call)
    {
        var (asked, matched, offset, refusal) = ClassArguments(call.Arguments);
        if (refusal is not null)
        {
            return ToolOutcome.Refused(refusal);
        }

        var result = await Lookups(call).FindClassesAsync(call.Caller, asked, call.Ct);
        if (result.Refusal is { } refused)
        {
            return ToolOutcome.Refused(refused);
        }

        var found = result.Classes;
        if (found.Count == 0)
        {
            return Nothing($"No {(asked.State == "all" ? string.Empty : asked.State + " ")}class found among those you may see");
        }

        var spelt = matched with
        {
            Cities = asked.City is null ? null : Spellings(found.Select(c => c.City)),
            Countries = asked.Country is null ? null : Spellings(found.Select(c => c.Country)),
        };
        var answer = new ClassesAnswer(spelt, asked.State, [.. found.Skip(offset).Take(MostRows).Select(Of)], found.Count, Next(offset, found.Count));
        return Found(JsonSerializer.Serialize(answer, ReportingJson.Answers.ClassesAnswer), found.Count);
    }

    // What to ask classes (a phone as its digits), what the answer repeats of it (as typed), the offset, and why the arguments are refused.
    private static (PeopleAsk Asked, PeopleMatched Matched, int Offset, string? Refusal) PeopleArguments(ToolArguments arguments)
    {
        var read = new Read(arguments);
        var typed = new PeopleAsk(
            read.Text("name"), arguments.Whole("number", "The argument number must be a member number", 1), read.Text("email"), read.Text("phone"),
            read.Text("class"), read.Text("level"), read.Text("teacher"), read.Text("city"), read.Text("country"),
            arguments.Whole("gender", BadGender, 1, 2), read.OneOf("role", Roles, "The argument role must be student, teacher or none"));
        var offset = arguments.Offset();
        var digits = typed.Phone is null ? null : string.Concat(typed.Phone.Where(char.IsAsciiDigit));
        var matched = new PeopleMatched(
            typed.Name, typed.Number, typed.Email, typed.Phone, typed.ClassCode, typed.Level, typed.Teacher, typed.City, typed.Country, typed.Gender, typed.Role, null, null);
        return (typed with { Phone = digits }, matched, offset, arguments.Refusal ?? Unfit(typed, digits));
    }

    private static (ClassAsk Asked, ClassMatched Matched, int Offset, string? Refusal) ClassArguments(ToolArguments arguments)
    {
        var read = new Read(arguments);
        var (code, level, teacher) = (read.Text("code"), read.Text("level"), read.Text("teacher"));
        var (city, country, address) = (read.Text("city"), read.Text("country"), read.Text("address"));
        var gender = arguments.Whole("gender", BadGender, 1, 2);
        var weekday = read.OneOf("weekday", Weekdays, "The argument weekday must be a day of the week, such as monday");
        var state = read.OneOf("state", States, "The argument state must be active, closed or all");
        var (from, to) = (read.Date("closedFrom"), read.Date("closedTo"));
        var offset = arguments.Offset();
        var closing = from is not null || to is not null;
        var nothing = gender is null && !closing && new[] { code, level, teacher, city, country, address, weekday, state }.All(v => v is null);
        var day = weekday is null ? (int?)null : Array.IndexOf(Weekdays, weekday) + 1;
        var asked = new ClassAsk(code, level, teacher, gender, city, country, address, day, state ?? (closing ? "closed" : "active"), from, to);
        var matched = new ClassMatched(code, level, teacher, gender, city, country, address, weekday, Day(from), Day(to), null, null);
        return (asked, matched, offset, arguments.Refusal ?? (nothing ? SayWhich : Unfit(state, from, to)));
    }

    private static ClassLookups Lookups(ToolCall call) => call.Context.RequestServices.GetRequiredService<ClassLookups>();

    private static string? Unfit(PeopleAsk ask, string? digits)
    {
        if (new object?[] { ask.Name, ask.Number, ask.Email, ask.Phone, ask.ClassCode, ask.Level, ask.Teacher, ask.City, ask.Country, ask.Role }.All(v => v is null))
        {
            return SayWho;
        }

        return digits is { Length: 0 } ? "The argument phone must hold digits" : null;
    }

    private static string? Unfit(string? state, DateOnly? from, DateOnly? to)
    {
        if (state == "active" && (from is not null || to is not null))
        {
            return "Closing dates go with closed classes: leave state out, or give closed";
        }

        return from > to ? "closedFrom must not be after closedTo" : null;
    }

    private static ToolOutcome Nothing(string words) => new(words, false, Searched: true);

    private static ToolOutcome Found(string text, int rows) => new(text, false, Searched: true, Rows: rows);

    private static List<string> Spellings(IEnumerable<string?> places) => [.. places.OfType<string>().Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    private static int? Next(int offset, int total) => (long)offset + MostRows < total ? offset + MostRows : null;

    private static string? Day(DateOnly? day) => day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static ToolPerson Of(FoundPerson p) =>
        new(p.Name, p.Number, p.Roles, p.City, p.Country, p.Email, p.Phone, [.. p.Classes.Select(Of)], [.. p.ClassesBefore.Select(Of)]);

    private static ToolPersonClass Of(PersonClass c) => new(c.Code, c.Level, c.Teacher, c.As);

    private static ToolClass Of(FoundClass c) => new(
        c.Code, c.Level, c.Teacher, c.City, c.Country, c.Times, c.Students, c.Closed is null ? "active" : "closed",
        c.Closed is null ? null : new ToolClosing(c.Closed.On, c.Closed.How, c.Closed.Why));

    // The arguments of a lookup, trimmed and checked; the first wrong one is kept in the arguments' refusal.
    private sealed class Read(ToolArguments arguments)
    {
        public string? Text(string name)
        {
            var text = arguments.Text(name)?.Trim();
            if (text is not null && (text.Length is < ShortestText or > LongestText || text.Any(char.IsControl)))
            {
                arguments.Refuse($"The argument {name} must be {ShortestText} to {LongestText} characters");
                return null;
            }

            return text;
        }

        public string? OneOf(string name, string[] choices, string refused)
        {
            var text = arguments.Text(name);
            if (text is not null && !choices.Contains(text, StringComparer.Ordinal))
            {
                arguments.Refuse(refused);
                return null;
            }

            return text;
        }

        public DateOnly? Date(string name)
        {
            var text = arguments.Text(name);
            if (text is null)
            {
                return null;
            }

            if (DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            {
                return date;
            }

            arguments.Refuse($"The argument {name} must be a date, YYYY-MM-DD");
            return null;
        }
    }
}
