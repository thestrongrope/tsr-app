using System.Globalization;
using Npgsql;
using Tsr.Classes.Api.Domain;
using Tsr.Notifications.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Features.ReportMissingConduction;

/// <summary>
/// Classes' supply of notifications' <see cref="IConductionReport"/> (the WhatsApp reminder runs): the SAME report the HTTP route answers, through the same window rule (<see cref="MissingConductionRules.Window"/>)
/// and the same build (<see cref="ReportMissingConductionSlice.BuildAsync"/>), never a second copy. The run passes its window explicitly; one the rule refuses (leeway out of range, over 366 days) is a failure with the rule's own text.
/// </summary>
internal sealed class ConductionReportSupply(NpgsqlDataSource db) : IConductionReport
{
    public async Task<Result<IReadOnlyList<ConductionMessage>>> ReadAsync(ConductionQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var (window, refusal) = MissingConductionRules.Window(query.To, query.LeewayDays, Day(query.From), Day(query.To));
        if (refusal is not null)
        {
            return Result.Fail<IReadOnlyList<ConductionMessage>>(refusal);
        }

        var asked = ReportMissingConductionSlice.QueryOf(query.Gender, query.Lang, query.Levels, query.City, query.Country, query.TeacherToken);
        var answer = await ReportMissingConductionSlice.BuildAsync(db, asked, window!, ct);
        IReadOnlyList<ConductionMessage> messages = [.. answer.Messages.Select(m => new ConductionMessage(m.TeacherName, m.TeacherMobile, m.TotalMissing, m.Message, m.TeacherToken))];
        return Result.Ok(messages);
    }

    private static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
