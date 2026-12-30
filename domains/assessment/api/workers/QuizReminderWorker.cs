using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Notifications.Api;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Workers;

/// <summary>
/// Tells the quiz admins, once for each episode and start, that an episode of a live quiz starts within a day and has no question (domain/CompetitionWarnings.cs). The mark and the notification go in one
/// transaction: a tick that fails sends nothing and is tried again. Started only by the run mode <c>--workers</c> with <c>quiz-reminders</c> in <c>TSR_WORKERS</c>.
/// </summary>
internal sealed class QuizReminderWorker(IServiceScopeFactory scopes, ILogger<QuizReminderWorker> log) : PeriodicWorker(scopes, log)
{
    public const string WorkerName = "quiz-reminders";

    private static readonly TimeSpan TickEvery = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan DayBefore = TimeSpan.FromHours(24);

    public override string Name => WorkerName;

    protected override TimeSpan Interval => TickEvery;

    protected override async Task TickAsync(IServiceProvider services, CancellationToken ct)
    {
        var clock = services.GetRequiredService<TimeProvider>();
        var source = services.GetRequiredService<NpgsqlDataSource>();
        // Asked before the transaction: access reads on its own connection, and a tick holds one at a time.
        var holders = await services.GetRequiredService<Permissions>().HoldersAsync("quiz:admin", ct);
        await using var tx = await source.BeginAsync(ct);
        var unready = await CompetitionWarnings.ClaimAsync(tx, DayBefore, clock, ct);
        if (unready.Count == 0)
        {
            return;
        }

        var tokens = await TokensAsync(tx, holders, ct);
        foreach (var episode in unready)
        {
            var title = episode.Title.Length > 0 ? episode.Title : CompetitionRules.KindName(episode.Kind) + " Quiz";
            var key = string.Create(CultureInfo.InvariantCulture, $"quiz-warning:{episode.EpisodeId}:{episode.StartsAt.ToUnixTimeSeconds()}");
            var body = CompetitionWarnings.Sentence(episode.Number, episode.StartsAt, clock.GetUtcNow());
            await NotificationsCommands.AnnounceAsync(tx, new Announcement(title, body, "/home/quiz", "quiz_warning", key, tokens), ct);
        }

        await tx.CommitAsync(ct);
    }

    private static Task<List<int>> TokensAsync(DbTx tx, IReadOnlyList<int> userIds, CancellationToken ct)
    {
        int[] ids = [.. userIds];
        return tx.ListAsync($"""select u.token as "Token" from identity.v_users u where u.id = any({ids}) and u.token <> 0""", row => row.Int("Token"), ct);
    }
}
