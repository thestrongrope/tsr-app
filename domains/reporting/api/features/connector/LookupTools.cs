using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Tsr.Classes.Api;
using Tsr.Reporting.Api.Domain;

namespace Tsr.Reporting.Api.Features.Connector;

/// <summary>
/// The lookups of people, classes and MCQs (REP-R120 to R131). Who is found and what is shown of them is classes'; here are the arguments and the shape of the answer.
/// Nothing is kept of a lookup, and what was typed or found goes to no log and no record.
/// </summary>
internal static class LookupTools
{
    public const string FindPeople = "find_people";
    public const string FindClasses = "find_classes";
    public const string FindMcqs = "find_mcqs";

    private const string SayWho = "Say who to look for: name, number, email, phone, class, level, teacher, city, country or role";
    private const string SayWhich = "Say which classes to look for: code, level, teacher, gender, city, country, address, weekday, state or closing dates";
    private const string SayWhatMcq = "Say which MCQs to look for: subject, topic, lesson, level, language, name, class or publishing dates";
    private const string NoMcq = "No MCQ found among those you may see";
    private const string Nobody = "Nobody found among the people you may see";
    private const string BadGender = "The argument gender must be 1 (gents) or 2 (ladies)";
    private const int ShortestText = 2;
    private const int LongestText = 100;
    private const int MostRows = 200;

    private static readonly string[] Roles = ["student", "teacher", "none"];
    private static readonly string[] States = ["active", "closed", "all"];
    private static readonly string[] Weekdays = ["monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday"];
    private static readonly string[] Lacking = ["start_date", "language", "city"];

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

    public static async Task<ToolOutcome> McqsAsync(ToolCall call)
    {
        var (asked, offset, refusal) = McqArguments(call.Arguments);
        if (refusal is not null)
        {
            return ToolOutcome.Refused(refusal);
        }

        var result = await Lookups(call).FindMcqsAsync(call.Caller, asked, call.Ct);
        if (result.Refusal is { } refused)
        {
            return ToolOutcome.Refused(refused);
        }

        var found = result.Mcqs;
        if (found.Count == 0)
        {
            return Nothing(NoMcq);
        }

        var matched = new McqMatched(
            asked.Subject, asked.Topic, asked.Lesson, asked.Level, asked.Language, asked.Name, asked.ClassCode, Day(asked.PublishedFrom), Day(asked.PublishedTo));
        var answer = new McqsAnswer(matched, [.. found.Skip(offset).Take(MostRows).Select(Of)], found.Count, Next(offset, found.Count));
        return Found(JsonSerializer.Serialize(answer, ReportingJson.Answers.McqsAnswer), found.Count);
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
        var missing = read.OneOf("missing", Lacking, "The argument missing must be start_date, language or city");
        var offset = arguments.Offset();
        var closing = from is not null || to is not null;
        var nothing = gender is null && !closing && new[] { code, level, teacher, city, country, address, weekday, state, missing }.All(v => v is null);
        var day = weekday is null ? (int?)null : Array.IndexOf(Weekdays, weekday) + 1;
        var asked = new ClassAsk(code, level, teacher, gender, city, country, address, day, state ?? (closing ? "closed" : "active"), from, to, missing);
        var matched = new ClassMatched(code, level, teacher, gender, city, country, address, weekday, Day(from), Day(to), null, null);
        var unfit = missing is not null && (state is not (null or "active") || closing) ? "missing looks at active classes: leave state and the closing dates out" : Unfit(state, from, to);
        return (asked, matched, offset, arguments.Refusal ?? (nothing ? SayWhich : unfit));
    }

    private static (McqAsk Asked, int Offset, string? Refusal) McqArguments(ToolArguments arguments)
    {
        var read = new Read(arguments);
        var asked = new McqAsk(
            read.Text("subject"), read.Text("topic"), read.Text("lesson", shortest: 1), read.Text("level"), read.Text("language"), read.Text("name"), read.Text("class"),
            read.Date("publishedFrom"), read.Date("publishedTo"));
        var offset = arguments.Offset();
        return (asked, offset, arguments.Refusal ?? Unfit(asked));
    }

    private static string? Unfit(McqAsk ask)
    {
        var dated = ask.PublishedFrom is not null || ask.PublishedTo is not null;
        if (dated && ask.ClassCode is null)
        {
            return "Publishing dates go with a class: give one too";
        }

        if (!dated && new[] { ask.Subject, ask.Topic, ask.Lesson, ask.Level, ask.Language, ask.Name, ask.ClassCode }.All(v => v is null))
        {
            return SayWhatMcq;
        }

        return ask.PublishedFrom > ask.PublishedTo ? "publishedFrom must not be after publishedTo" : null;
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
        c.Closed is null ? null : new ToolClosing(c.Closed.On, c.Closed.How, c.Closed.Why), c.Details is { } d ? Of(d) : null);

    private static ToolClassDetails Of(ClassDetails d) =>
        new(d.ClassId, d.TeacherNumber, d.StartDate, d.Language, d.Format, d.Location, d.Address, d.Tags, d.Times);

    private static ToolMcq Of(FoundMcq m) =>
        new(m.Code, m.Topic, m.Subject, m.Lesson, m.Name, m.Level, m.Language, m.Own ? true : null, m.Published, Day(m.PublishedOn), m.Deactivated);

    // The arguments of a lookup, trimmed and checked; the first wrong one is kept in the arguments' refusal.
    private sealed class Read(ToolArguments arguments)
    {
        public string? Text(string name, int shortest = ShortestText)
        {
            var text = arguments.Text(name)?.Trim();
            if (text is not null && (text.Length < shortest || text.Length > LongestText || text.Any(char.IsControl)))
            {
                arguments.Refuse($"The argument {name} must be {shortest} to {LongestText} characters");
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
