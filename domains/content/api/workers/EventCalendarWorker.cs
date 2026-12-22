using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tsr.Content.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Content.Api.Workers;

/// <summary>
/// The event calendar import on its timer: one read at start and then every hour, started only by the run mode <c>--workers</c> with <c>event-calendar-import</c> in <c>TSR_WORKERS</c>.
/// </summary>
internal sealed class EventCalendarWorker(IServiceScopeFactory scopes, ILogger<EventCalendarWorker> log) : PeriodicWorker(scopes, log)
{
    public const string WorkerName = "event-calendar-import";

    private static readonly TimeSpan TickEvery = TimeSpan.FromHours(1);

    public override string Name => WorkerName;

    protected override TimeSpan Interval => TickEvery;

    protected override Task TickAsync(IServiceProvider services, CancellationToken ct) =>
        EventCalendarImport.TickAsync(
            services.GetRequiredService<NpgsqlDataSource>(),
            services.GetRequiredService<IHttpClientFactory>(),
            services.GetRequiredService<IConfiguration>(),
            services.GetRequiredService<TimeProvider>(),
            Log,
            ct);
}
