using Microsoft.AspNetCore.Http;
using Tsr.Classes.Api;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Domain;

/// <summary>What opening a figure produced, before it is recorded and written: the <paramref name="Answer"/>, the figure, and the filters and data behind it.</summary>
internal sealed record Ran(ReportDefinition Definition, ClassReportData Data, ReportNarrowing By, ReportColumn Figure, RowsAnswer Answer)
{
    public Task RecordAsync(HttpContext context, Caller caller, CancellationToken ct) =>
        ReportOpening.RecordAsync(context, caller, Definition, "detail", Data.Gender, By.Level, By.Search is not null, Answer.Rows.Count, ct);

    /// <summary>Records the opening and writes the answer, as a route does.</summary>
    public static async Task<IResult> AnswerAsync(HttpContext context, Caller caller, (Ran? Opened, IResult? Refusal) figure, CancellationToken ct)
    {
        if (figure.Opened is not { } opened)
        {
            return figure.Refusal!;
        }

        await opened.RecordAsync(context, caller, ct);
        return Results.Json(opened.Answer, ReportingJson.Answers.DetailAnswer);
    }
}
