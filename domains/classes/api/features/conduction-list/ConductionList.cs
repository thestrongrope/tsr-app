using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Features.ConductionList;

// Slice: GET /classes/{class_id}/conduction?page&pageSize&from&to&conducted -> the class's conduction records for the teacher's screen, newest day first. Contract: spec/api.yaml.
// PHP: routes/conduction.php route_conduction_list (:235). Guards: active class (404), sessions:create on it (403, "manage this class"); no gender check.
// conductedRecords (added for the app, issue 402, not in PHP) counts the conducted ones of all totalRecords, so the screen's figures do not depend on the page.
// from, to and conducted (added for the app, issue 402): from and to (YYYY-MM-DD, inclusive, either alone) narrow the list and the counts; conducted (1 or 0) narrows the list and totalPages only, never totalRecords or
// conductedRecords, and listedRecords (sent with it alone) says how many the list holds. A bad value is 422, after the guards. Without the three the answer is as before.
// Copied quirks: no deleted_at filter, not-held sessions included; page = max(1, (int)), pageSize = min(100, max(1, (int))) default 20; totalPages is PHP's ceil() so JSON 3.0; editable is the ten-day window.

internal static class ConductionListSlice
{
    private const int DefaultPageSize = 20;
    private const int MaxPageSize = 100;
    private const long MaxPage = 1_000_000_000;

    private const string NotAFlag = "conducted must be 1 or 0";

    internal sealed record Listing(
        ConductionData.ClassPayload Class, IReadOnlyList<ConductionData.SessionItem> Sessions, long TotalRecords, PhpFloat TotalPages, long Page, long ConductedRecords,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? ListedRecords);

    /// <summary>The days the answer covers (an open end is the first or last day there is) and, for the list alone, the sessions held (1) or not (0).</summary>
    internal sealed record Narrowing(DateOnly First, DateOnly Last, int? Conducted);

    /// <summary>The three parameters as sent (null when absent): the narrowing, or why it is refused.</summary>
    internal static (Narrowing? Value, string? Refusal) Narrow(string? from, string? to, string? conducted)
    {
        var first = from is null ? DateOnly.MinValue : ReportDates.ParseDay(from);
        var last = to is null ? DateOnly.MaxValue : ReportDates.ParseDay(to);
        if (first is not { } start || last is not { } end || start > end)
        {
            return (null, ReportDates.NotDates);
        }

        return conducted switch
        {
            null => (new Narrowing(start, end, null), null),
            "1" => (new Narrowing(start, end, 1), null),
            "0" => (new Narrowing(start, end, 0), null),
            _ => (null, NotAFlag),
        };
    }

    public static IEndpointRouteBuilder MapConductionList(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/classes/{class_id}/conduction", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(string class_id, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        var (head, refusal) = await ConductionData.OpenAsync(source, permissions, caller, class_id, "sessions:create", ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var (narrowing, invalid) = Narrow(ReportMonths.Param(context, "from"), ReportMonths.Param(context, "to"), ReportMonths.Param(context, "conducted"));
        if (narrowing is not { } asked)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, invalid!);
        }

        var page = Math.Min(MaxPage, Math.Max(1, ClassGuards.QueryInt(context, "page", 1)));
        var pageSize = Math.Min(MaxPageSize, Math.Max(1, ClassGuards.QueryInt(context, "pageSize", DefaultPageSize)));
        var offset = (page - 1) * pageSize;
        var classId = head!.Id;
        var (first, last, flag) = asked;
        var ids = await source.ListAsync(
            $"""
                select id::bigint as "Value" from classes.class_sessions
                where class_id = {classId} and conducted_on between {first} and {last} and ({flag}::int is null or (conducted = 1) = ({flag}::int = 1))
                order by conducted_on desc, id limit {pageSize} offset {offset}
                """,
            row => row.Long("Value"),
            ct);
        var (total, conducted) = (await source.ListAsync(
            $"""select count(*) as "Total", count(*) filter (where conducted = 1) as "Conducted" from classes.class_sessions where class_id = {classId} and conducted_on between {first} and {last}""",
            row => (row.Long("Total"), row.Long("Conducted")),
            ct)).Single();
        var listed = flag switch
        {
            1 => conducted,
            0 => total - conducted,
            _ => total,
        };
        var now = clock.GetUtcNow();
        var sessions = (await ConductionData.GetSessionsAsync(source, ids.ToArray(), ct)).Select(row => ConductionData.ToItem(row, now)).ToList();

        var header = await ConductionData.HeaderAsync(source, classId, ct);
        return Results.Json(new Listing(header, sessions, total, new PhpFloat(Math.Ceiling(listed / (double)pageSize)), page, conducted, flag is null ? null : listed), ClassesJson.Answers.ConductionListing);
    }
}
