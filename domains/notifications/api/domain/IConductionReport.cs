using Tsr.Shared.Api;

namespace Tsr.Notifications.Api.Domain;

/// <summary>What the missing-conduction report is asked for (<c>TeacherToken</c>: only that teacher's classes, for the re-read just before a send): the reminder's filters (an unset city or country is null, never "null": Node <c>reminder-types.js</c> cformMissing :10) and the window of the run.</summary>
public sealed record ConductionQuery(string Gender, string Lang, string Levels, int LeewayDays, string? City, string? Country, DateOnly From, DateOnly To, int? TeacherToken = null);

/// <summary>One teacher's message of the report: <c>teacher_name, teacher_mobile (with the country code), total_missing, message</c> (the route's answer, classes' <c>GET /reports/missing-conduction</c>).</summary>
public sealed record ConductionMessage(string TeacherName, string TeacherMobile, int TotalMissing, string Message, int TeacherToken = 0);

/// <summary>
/// The seam to the missing-conduction report, which the classes domain owns (<c>domains/classes/api/features/report-missing-conduction</c>). Notifications cannot reference classes (classes already lists notifications:
/// a project cycle), so this port lives here and classes supplies it, as it supplies access's <c>IClassScopes</c>. Without a supplier the default <see cref="NoConductionReport"/> fails the run with a clear text.
/// </summary>
public interface IConductionReport
{
    /// <summary>The messages of the window, or the reason the report cannot be read (a text fit to show an admin: no number, name or member data). Never throws for a refusal.</summary>
    Task<Result<IReadOnlyList<ConductionMessage>>> ReadAsync(ConductionQuery query, CancellationToken ct);
}

/// <summary>The default when no domain supplies the report: a run fails with this text rather than sending nothing in silence.</summary>
internal sealed class NoConductionReport : IConductionReport
{
    public Task<Result<IReadOnlyList<ConductionMessage>>> ReadAsync(ConductionQuery query, CancellationToken ct) =>
        Task.FromResult(Result.Fail<IReadOnlyList<ConductionMessage>>("The missing-conduction report is not supplied to this process."));
}
