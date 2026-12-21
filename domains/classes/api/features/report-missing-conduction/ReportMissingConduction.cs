using System.Globalization;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Npgsql;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Features.ReportMissingConduction;

// Slice: GET /reports/missing-conduction?gender&lang&levels&from_date&to_date&leeway&city&country -> {date_range{start,end}, filters{gender,lang,city,country,levels}, messages[{teacher_name,teacher_mobile,total_classes,total_missing,message}],
// summary{total_classes,classes_with_missing_data,classes_up_to_date,teachers_to_contact}}: the source of the notifier's weekly "missing conduction" WhatsApp reminder (type cform_missing). Contract: capabilities/missing-conduction-reminder.md.
// PHP: web/api_conduction_report.php (the rule is MissingConductionRules, the text ConductionReminder), web/api/auth_helpers.php checkApiKey, models/phonenumber.php dialable (DialableNumber).
// Auth: the key only, header X-API-Key against the setting TSR_REPORT_API_KEY (ReportApiKey), checked before any database work; no member signs in (PHP's session path served a web page that no longer exists). So the route is "public" in the catalog.
// Left out of PHP's answer on purpose: classes[] (the teacher's email and the raw records), levels, format=md and since_inception; the notifier reads none of them.
// Queries: the levels, the classes (with the teacher's name, mobile and country from membership's view), their schedule days, their sessions of the window: one each, never one per class.
// Deviations: a date that is not a real day, a leeway outside 0 to 3650 or a window over 366 days is 422 (PHP throws or has no bound); "today" is the UTC day (as the other reports); a class's start is started_on, else its creation day (PHP keeps the time of day, so a class
// created during the end day does not expect that day there; here it does); an answer with no classes has the whole shape with zeros; the demo class AYD1 is not left out (PHP's page does not either).

internal static class ReportMissingConductionSlice
{
    /// <summary>The member-facing page the reminder links to (PHP's <c>$portalLink</c> was the account host, which goes off at the cut-over). This address opens the app at its Classes tab, or the home page without the app. Not a setting.</summary>
    internal const string PortalLink = "https://thestrongrope.com/classes";

    private const int MaxClasses = 20000;
    private const int MaxSchedules = MaxClasses * 21;
    private const int MaxSessions = 1_000_000;

    internal sealed record Span([property: JsonPropertyName("start")] string Start, [property: JsonPropertyName("end")] string End);

    internal sealed record Filters(
        [property: JsonPropertyName("gender")] string Gender,
        [property: JsonPropertyName("lang")] string Lang,
        [property: JsonPropertyName("city")] string? City,
        [property: JsonPropertyName("country")] string? Country,
        [property: JsonPropertyName("levels")] string? Levels);

    internal sealed record Reminder(
        [property: JsonPropertyName("teacher_name")] string TeacherName,
        [property: JsonPropertyName("teacher_mobile")] string TeacherMobile,
        [property: JsonPropertyName("total_classes")] int TotalClasses,
        [property: JsonPropertyName("total_missing")] int TotalMissing,
        [property: JsonPropertyName("message")] string Message,
        [property: JsonIgnore] int TeacherToken);

    internal sealed record Summary(
        [property: JsonPropertyName("total_classes")] int TotalClasses,
        [property: JsonPropertyName("classes_with_missing_data")] int ClassesWithMissingData,
        [property: JsonPropertyName("classes_up_to_date")] int ClassesUpToDate,
        [property: JsonPropertyName("teachers_to_contact")] int TeachersToContact);

    internal sealed record Answer(
        [property: JsonPropertyName("date_range")] Span DateRange,
        [property: JsonPropertyName("filters")] Filters Filters,
        [property: JsonPropertyName("messages")] IReadOnlyList<Reminder> Messages,
        [property: JsonPropertyName("summary")] Summary Summary);

    private sealed record LevelRow(string Name, int Id);

    private sealed record ClassRow(int Id, string Code, int Teacher, string TeacherName, string? Mobile, string? Country, DateOnly Start);

    private sealed record ScheduleRow(int ClassId, int Day);

    private sealed record SessionRow(int ClassId, DateOnly On, bool Conducted, string? Reason);

    internal sealed record Query(int Gender, string GenderText, string Lang, string? Levels, string? City, string? Country, int? Teacher = null);

    private sealed class Teacher(int token, string name, string mobile)
    {
        public int Token { get; } = token;

        public string Name { get; } = name;

        public string Mobile { get; } = mobile;

        public List<ConductionReminder.ClassDates> Classes { get; } = [];
    }

    public static IEndpointRouteBuilder MapReportMissingConduction(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/reports/missing-conduction", HandleAsync);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, NpgsqlDataSource db, IOptions<ReportApiKey> key, TimeProvider clock, CancellationToken ct)
    {
        var outcome = ReportApiKey.Check(key.Value.Value, context.Request.Headers["X-API-Key"].ToString());
        if (outcome == ReportApiKey.Outcome.NotConfigured)
        {
            return Problem.Detail(StatusCodes.Status500InternalServerError, "API key authentication is not configured.");
        }

        if (outcome == ReportApiKey.Outcome.Refused)
        {
            return Problem.Detail(StatusCodes.Status401Unauthorized, "Invalid API key.");
        }

        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var leeway = MissingConductionRules.LeewayOf(Param(context, "leeway"));
        var (window, refusal) = MissingConductionRules.Window(today, leeway, Param(context, "from_date"), Param(context, "to_date"));
        if (refusal is not null)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, refusal);
        }

        var query = ReadQuery(context);
        return Results.Json(await BuildAsync(db, query, window!, ct), ClassesJson.Answers.ReportMissingConduction);
    }

    private static string? Param(HttpContext context, string name)
    {
        var values = context.Request.Query[name];
        return values.Count == 0 ? null : values[^1];
    }

    private static string? NonEmpty(string? text) => string.IsNullOrEmpty(text) ? null : text;

    private static Query ReadQuery(HttpContext context) =>
        QueryOf(Param(context, "gender"), Param(context, "lang"), Param(context, "levels"), Param(context, "city"), Param(context, "country"));

    /// <summary>The filters as PHP reads them from text: shared by the route and by the reminder runs (<see cref="ConductionReportSupply"/>), so the two cannot disagree.</summary>
    internal static Query QueryOf(string? gender, string? lang, string? levels, string? city, string? country, int? teacher = null)
    {
        string[] languages = ["english", "hinglish", "gujarati", "swahili"];
        return new Query(
            MissingConductionRules.GenderOf(gender),
            gender ?? "gents",
            lang is not null && languages.Contains(lang) ? lang : "hinglish",
            levels,
            NonEmpty(city),
            NonEmpty(country),
            teacher);
    }

    internal static async Task<Answer> BuildAsync(NpgsqlDataSource db, Query query, MissingConductionRules.DateWindow window, CancellationToken ct)
    {
        var span = new Span(Day(window.Start), Day(window.End));
        var filters = new Filters(query.GenderText, query.Lang, query.City, query.Country, query.Levels);
        var classes = await ClassesAsync(db, query, ct);
        if (classes.Count == 0)
        {
            return new Answer(span, filters, [], new Summary(0, 0, 0, 0));
        }

        var ids = classes.Select(c => c.Id).ToArray();
        var schedules = (await SchedulesAsync(db, ids, ct)).ToLookup(s => s.ClassId, s => s.Day);
        var sessions = (await SessionsAsync(db, ids, window, ct)).ToLookup(s => s.ClassId, s => new MissingConductionRules.Session(s.On, s.Conducted, s.Reason));

        var teachers = new Dictionary<int, Teacher>();
        var withMissing = 0;
        foreach (var c in classes)
        {
            var missing = MissingConductionRules.MissingDates([.. schedules[c.Id]], window.Start, window.End, c.Start, [.. sessions[c.Id]]);
            if (missing.Count == 0)
            {
                continue;
            }

            withMissing++;
            if (!teachers.TryGetValue(c.Teacher, out var teacher))
            {
                teacher = new Teacher(c.Teacher, c.TeacherName, DialableNumber.Of(c.Mobile, c.Country));
                teachers[c.Teacher] = teacher;
            }

            teacher.Classes.Add(new ConductionReminder.ClassDates(c.Code, missing));
        }

        var messages = teachers.Values.Select(ToReminder).OrderByDescending(m => m.TotalMissing).ToList();
        return new Answer(span, filters, messages, new Summary(classes.Count, withMissing, classes.Count - withMissing, messages.Count));
    }

    private static Reminder ToReminder(Teacher teacher) =>
        new(teacher.Name, teacher.Mobile, teacher.Classes.Count, teacher.Classes.Sum(c => c.Missing.Count), ConductionReminder.Message(teacher.Classes, PortalLink), teacher.Token);

    private static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    // PHP: the level names upper-cased to their ids (the filter), then the active classes of the gender and levels that have a level and a teacher, by level then code.
    private static async Task<List<ClassRow>> ClassesAsync(NpgsqlDataSource db, Query query, CancellationToken ct)
    {
        var levels = await db.ListAsync(
            $"""
            select upper(name::text) as "Name", id as "Id" from classes.class_levels order by sort_order limit 1000
            """,
            r => new LevelRow(r.Text("Name"), r.Int("Id")),
            ct);
        var byName = new Dictionary<string, int>();
        foreach (var level in levels)
        {
            byName[level.Name] = level.Id;
        }

        var levelIds = MissingConductionRules.LevelIds(byName, query.Levels).ToArray();
        var gender = query.Gender;
        var city = query.City;
        var country = query.Country;
        var teacher = query.Teacher;
        return await db.ListAsync(
            $"""
            select c.id as "Id", c.code::text as "Code", c.teacher as "Teacher", coalesce(u.name::text, '') as "TeacherName", u.mobile::text as "Mobile", u.country::text as "Country",
                   coalesce(c.started_on, (c.created_at at time zone 'UTC')::date) as "Start"
            from classes.classes c
            join classes.class_levels cl on cl.id = c.class_level_id
            join membership.v_members u on u.token = c.teacher
            where c.status = 'A' and c.gender = {gender} and c.class_level_id = any({levelIds})
              and ({city} is null or c.city = {city}) and ({country} is null or c.country = {country})
              and ({teacher}::int is null or c.teacher = {teacher})
            order by c.class_level_id, c.code
            limit {MaxClasses}
            """,
            r => new ClassRow(r.Int("Id"), r.Text("Code"), r.Int("Teacher"), r.Text("TeacherName"), r.TextOrNull("Mobile"), r.TextOrNull("Country"), r.Date("Start")),
            ct);
    }

    private static async Task<List<ScheduleRow>> SchedulesAsync(NpgsqlDataSource db, int[] ids, CancellationToken ct) =>
        await db.ListAsync(
            $"""
            select class_id as "ClassId", day as "Day" from classes.class_schedules
            where class_id = any({ids}) and deleted_at is null and day is not null
            limit {MaxSchedules}
            """,
            r => new ScheduleRow(r.Int("ClassId"), r.Int("Day")),
            ct);

    // The records of the window only: PHP's query. Several on one day all count (the rule asks only whether a day has one). Bound: a million rows, far beyond a year of 20000 classes.
    private static async Task<List<SessionRow>> SessionsAsync(NpgsqlDataSource db, int[] ids, MissingConductionRules.DateWindow window, CancellationToken ct)
    {
        var start = window.Start;
        var end = window.End;
        return await db.ListAsync(
            $"""
            select class_id as "ClassId", conducted_on as "On", conducted <> 0 as "Conducted", non_conduction_reason::text as "Reason"
            from classes.class_sessions
            where class_id = any({ids}) and conducted_on >= {start} and conducted_on <= {end} and deleted_at is null
            order by id
            limit {MaxSessions}
            """,
            r => new SessionRow(r.Int("ClassId"), r.Date("On"), r.Bool("Conducted"), r.TextOrNull("Reason")),
            ct);
    }
}
