using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.AdminQuizStatsMembers;

// Slice: GET /admin/quiz/stats/members?city&only_winners&only_students&page&pageSize -> the members behind one city of the statistics, or the winners (city=winners). Contract: spec/api.yaml.
// PHP: web/score/stats.php get_quiz_stats with ?filter=<city> (the member table of the page). Order: quiz:admin (401, 403), city (422 when missing), then the read. Reads only.
// The members of a city are the distinct members who took part, under the same filters and the same city key as the figures (domain/QuizStats.cs); city=winners lists the winners of the winners document whatever only_winners says.
// Columns: exactly what the page shows: token, name, email, mobile, language, gender, age_range, zip, city, country, class (the page's header order), and episode and prize first for the winners list.
// PHP also selects id and lastloginip, which the page does not show: they are not returned. email comes from identity.v_users, name, mobile, gender, age range, language, zip, city and country from membership.v_members (the member's own profile, not the scoreboard text),
// the class code from classes.v_enrolments and classes.v_classes (an active class, not removed; a member in two classes appears once per class, as PHP's join). gender, language and age_range are labels as PHP's gender_name, language_name and age_range_name
// (platform.v_genders and platform.v_languages; the four age range labels are fixed in code); a value that is not an id gives "Not specified", where PHP's typed call would fail on a gender such as "Male".
// Order: by name (PHP: u.name; here case-insensitive, then token). The winners list is sorted by episode and prize as text (PHP strcmp), a member who won twice shows the last prize. only_students keeps members with a class.
// No gender scope: PHP applies none. Deviations: an unknown city answers 200 and an empty list (PHP fails); the list is paged (PHP has none): page and pageSize as the domain's lists (size 20, at most 100); the winners are read whole (a winners document is small).

internal static class AdminQuizStatsMembersSlice
{
    private const int WinnersLimit = 5000;

    private sealed record Row(
        int Token, string? Name, string? Email, string? Mobile, string? Gender, string? AgeRange, int? Language, string? Zip, string? City, string? Country, string? ClassCode);

    public static IEndpointRouteBuilder MapAdminQuizStatsMembers(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/admin/quiz/stats/members", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, NpgsqlDataSource source, Permissions permissions, CancellationToken ct)
    {
        var (_, refusal) = await QuizAdmin.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var city = context.Request.Query["city"].LastOrDefault();
        if (string.IsNullOrEmpty(city))
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, "city is required");
        }

        var onlyWinners = QuizStatsQuery.Flag(context, "only_winners");
        var onlyStudents = QuizStatsQuery.Flag(context, "only_students");
        var paging = Paging.From(context);
        await using var tx = await source.BeginAsync(ct);
        var state = await QuizStatsQuery.LoadAsync(tx, ct);
        var students = onlyStudents ? await QuizAdmin.StudentsAsync(tx, ct) : null;
        var isWinners = city == "winners";
        var info = isWinners ? QuizStats.WinnerInfo(state.Winners) : [];
        var tokens = isWinners ? info.Keys.ToArray() : QuizStats.CityTokens(state.Scoreboard, state.QuizDay, students, onlyWinners, city).ToArray();
        var genders = await GendersAsync(tx, ct);
        var languages = await LanguagesAsync(tx, ct);
        var body = isWinners
            ? await WinnersAsync(tx, tokens, onlyStudents, info, paging, genders, languages, ct)
            : await CityAsync(tx, tokens, onlyStudents, paging, genders, languages, ct);
        return Results.Json(body, AssessmentJson.Answers.JsonObject);
    }

    private static async Task<JsonObject> CityAsync(
        DbTx tx, int[] tokens, bool onlyStudents, Paging paging, IReadOnlyDictionary<int, string> genders, IReadOnlyDictionary<int, string> languages, CancellationToken ct)
    {
        var total = (await tx.ListAsync(
            $"""
            select count(*)::int as "Value"
            from membership.v_members m
            left join (select c.code, e.token_no from classes.v_enrolments e join classes.v_classes c on c.id = e.class_id where c.status = 'A' and e.removed_at is null) s on s.token_no = m.token
            where m.token = any({tokens}) and ({onlyStudents} = false or s.code is not null)
            """,
            row => row.Int("Value"),
            ct)).Single();
        var rows = await RowsAsync(tx, tokens, onlyStudents, paging.PageSize, paging.Offset, ct);
        return Body(total, paging, rows.Select(r => Item(r, null, genders, languages)));
    }

    private static async Task<JsonObject> WinnersAsync(
        DbTx tx, int[] tokens, bool onlyStudents, Dictionary<int, (string Episode, string Prize)> info, Paging paging,
        IReadOnlyDictionary<int, string> genders, IReadOnlyDictionary<int, string> languages, CancellationToken ct)
    {
        var rows = await RowsAsync(tx, tokens, onlyStudents, WinnersLimit, 0, ct);
        var sorted = QuizStats.SortWinners(rows, r => info[r.Token]);
        var page = sorted.Skip((int)Math.Min(paging.Offset, int.MaxValue)).Take(paging.PageSize);
        return Body(sorted.Count, paging, page.Select(r => Item(r, info[r.Token], genders, languages)));
    }

    private static Task<List<Row>> RowsAsync(DbTx tx, int[] tokens, bool onlyStudents, int limit, long offset, CancellationToken ct) =>
        tx.ListAsync(
            $"""
            select m.token as "Token", m.name::text as "Name", u.email::text as "Email", m.mobile::text as "Mobile", m.gender::text as "Gender", m.age_range::text as "AgeRange",
                   m.language as "Language", m.zip::text as "Zip", m.city::text as "City", m.country::text as "Country", s.code::text as "ClassCode"
            from membership.v_members m
            join identity.v_users u on u.id = m.user_id
            left join (select c.code, e.token_no from classes.v_enrolments e join classes.v_classes c on c.id = e.class_id where c.status = 'A' and e.removed_at is null) s on s.token_no = m.token
            where m.token = any({tokens}) and ({onlyStudents} = false or s.code is not null)
            order by lower(m.name::text), m.token, s.code
            limit {limit} offset {offset}
            """,
            row => new Row(
                row.Int("Token"), row.TextOrNull("Name"), row.TextOrNull("Email"), row.TextOrNull("Mobile"), row.TextOrNull("Gender"), row.TextOrNull("AgeRange"),
                row.IntOrNull("Language"), row.TextOrNull("Zip"), row.TextOrNull("City"), row.TextOrNull("Country"), row.TextOrNull("ClassCode")),
            ct);

    private static JsonObject Body(int total, Paging paging, IEnumerable<JsonObject> items)
    {
        var list = new JsonArray();
        foreach (var item in items)
        {
            list.Add((JsonNode)item);
        }

        var hasNext = (decimal)(paging.Page - 1) * paging.PageSize + list.Count < total;
        return new JsonObject { ["total"] = total, ["page"] = paging.Page, ["pageSize"] = paging.PageSize, ["hasNext"] = hasNext, ["items"] = list };
    }

    private static JsonObject Item(Row row, (string Episode, string Prize)? win, IReadOnlyDictionary<int, string> genders, IReadOnlyDictionary<int, string> languages)
    {
        var item = new JsonObject();
        if (win is { } won)
        {
            item["episode"] = won.Episode;
            item["prize"] = won.Prize;
        }

        item["token"] = row.Token;
        item["name"] = row.Name;
        item["email"] = row.Email;
        item["mobile"] = row.Mobile;
        item["language"] = Label(languages, (row.Language ?? 0).ToString(CultureInfo.InvariantCulture));
        item["gender"] = Label(genders, row.Gender);
        item["age_range"] = QuizStats.AgeRangeLabel(row.AgeRange);
        item["zip"] = row.Zip;
        item["city"] = row.City;
        item["country"] = row.Country;
        item["class"] = row.ClassCode;
        return item;
    }

    /// <summary>PHP reference_list lookup: the name of the id, "Not specified" for 0 and for an id the list does not have.</summary>
    private static string Label(IReadOnlyDictionary<int, string> labels, string? stored) =>
        labels.TryGetValue((int)Math.Clamp(PhpValue.IntOfText(stored ?? string.Empty), int.MinValue, int.MaxValue), out var name) ? name : QuizStats.NotSpecifiedLabel;

    private static async Task<IReadOnlyDictionary<int, string>> GendersAsync(DbTx tx, CancellationToken ct) =>
        (await tx.ListAsync($"""select id as "Id", name::text as "Name" from platform.v_genders order by id limit 1000""", row => (Id: row.Int("Id"), Name: row.Text("Name")), ct))
            .ToDictionary(r => r.Id, r => r.Name);

    private static async Task<IReadOnlyDictionary<int, string>> LanguagesAsync(DbTx tx, CancellationToken ct) =>
        (await tx.ListAsync($"""select id as "Id", name::text as "Name" from platform.v_languages order by id limit 1000""", row => (Id: row.Int("Id"), Name: row.Text("Name")), ct))
            .ToDictionary(r => r.Id, r => r.Name);
}
