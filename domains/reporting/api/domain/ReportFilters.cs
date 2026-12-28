using Microsoft.AspNetCore.Http;

namespace Tsr.Reporting.Api.Domain;

/// <summary>What a reader asks of a run besides the definition, each as it was sent; null when not sent. A route reads them from its query, a tool of the connector from its arguments.</summary>
internal sealed record ReportFilters(string? Gender, string? From, string? To, string? Level, string? Country, string? City, string? Search)
{
    public static ReportFilters None { get; } = new(null, null, null, null, null, null, null);

    public static ReportFilters Of(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return new(
            ReportOpening.Query(context, "gender"), ReportOpening.Query(context, "from"), ReportOpening.Query(context, "to"), ReportOpening.Query(context, "level"),
            ReportOpening.Query(context, "country"), ReportOpening.Query(context, "city"), ReportOpening.Query(context, "search"));
    }
}
