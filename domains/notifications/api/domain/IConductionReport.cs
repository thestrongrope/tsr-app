namespace Tsr.Notifications.Api.Domain;

/// <summary>What the missing-conduction report is asked for: the reminder's filters (an unset city or country is null, never "null": Node <c>reminder-types.js</c> cformMissing :10) and the window of the run.</summary>
internal sealed record ConductionQuery(string Gender, string Lang, string Levels, int LeewayDays, string? City, string? Country, DateOnly From, DateOnly To);

/// <summary>One teacher's message of the report: <c>teacher_name, teacher_mobile (with the country code), total_missing, message</c> (the route's answer, classes' <c>GET /reports/missing-conduction</c>).</summary>
internal sealed record ConductionMessage(string TeacherName, string TeacherMobile, int TotalMissing, string Message);

/// <summary>
/// The seam to the missing-conduction report, which the classes domain owns (<c>domains/classes/api/features/report-missing-conduction</c>). Notifications cannot reference classes (classes already lists notifications:
/// a project cycle), so this port lives here and is to be supplied by classes, as access's <c>IClassScopes</c> is. Until classes supplies it the default <see cref="NoConductionReport"/> fails the run with a clear text.
/// </summary>
internal interface IConductionReport
{
    /// <exception cref="RunProblem">The report cannot be read, with a text fit to show an admin.</exception>
    Task<IReadOnlyList<ConductionMessage>> ReadAsync(ConductionQuery query, CancellationToken ct);
}

/// <summary>The default: no domain supplies the report yet, so a run fails with this text rather than sending nothing in silence.</summary>
internal sealed class NoConductionReport : IConductionReport
{
    public Task<IReadOnlyList<ConductionMessage>> ReadAsync(ConductionQuery query, CancellationToken ct) =>
        throw new RunProblem("The missing-conduction report is not supplied to this process.");
}
