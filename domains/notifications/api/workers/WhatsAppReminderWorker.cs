using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using Tsr.Notifications.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Notifications.Api.Workers;

/// <summary>
/// The WhatsApp reminder worker on its timer: one <see cref="WhatsAppReminders"/> tick a minute (PHP's scheduler ran every minute), started only by the run mode <c>--workers</c> with <c>whatsapp-reminders</c> in <c>TSR_WORKERS</c>.
/// It SENDS: it talks to the WhatsApp gateway (<c>TSR_NOTIFIER_URL</c>), so it is never named on a stack whose database holds real numbers unless that is meant.
/// </summary>
internal sealed class WhatsAppReminderWorker(IServiceScopeFactory scopes, ILogger<WhatsAppReminderWorker> log) : PeriodicWorker(scopes, log)
{
    public const string WorkerName = "whatsapp-reminders";

    /// <summary>weekly-job.js SEND_DELAY_MS (:7): the wait after each message that went out.</summary>
    public static readonly TimeSpan SendPause = TimeSpan.FromSeconds(2);

    private static readonly TimeSpan TickEvery = TimeSpan.FromMinutes(1);

    public override string Name => WorkerName;

    protected override TimeSpan Interval => TickEvery;

    protected override async Task TickAsync(IServiceProvider services, CancellationToken ct) =>
        await WhatsAppReminders.TickAsync(
            new ReminderDeps(
                services.GetRequiredService<NpgsqlDataSource>(),
                services.GetRequiredService<INotifier>(),
                services.GetRequiredService<IConductionReport>(),
                services.GetRequiredService<TimeProvider>(),
                services.GetRequiredService<IOptions<NotifierSettings>>().Value.TimeZone,
                SendPause,
                Log),
            ct);
}
