using Tsr.Shared.Api;

namespace Tsr.Platform.Api.Domain;

/// <summary>
/// The lock on one user's feedback, held until the transaction ends. Recording a request for a member and erasing an account both take it, so a request recorded while a deletion completes cannot outlive it.
/// An advisory lock (class 7400003, next to the two in <see cref="ReportMessages"/>): the user's row belongs to identity and is read through a view only.
/// </summary>
internal static class FeedbackLock
{
    private const int LockClass = 7_400_003;

    public static Task TakeAsync(DbTx tx, int userId, CancellationToken ct) => tx.ExecuteAsync($"select pg_advisory_xact_lock({LockClass}, {userId})", ct);
}
