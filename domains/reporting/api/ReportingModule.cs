using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Tsr.Reporting.Api.Domain;
using Tsr.Reporting.Api.Features.Connector;
using Tsr.Reporting.Api.Features.ReportDetail;
using Tsr.Reporting.Api.Features.ReportDownload;
using Tsr.Reporting.Api.Features.ReportHistory;
using Tsr.Reporting.Api.Features.ReportList;
using Tsr.Reporting.Api.Features.ReportMake;
using Tsr.Reporting.Api.Features.ReportMessage;
using Tsr.Reporting.Api.Features.ReportPreview;
using Tsr.Reporting.Api.Features.ReportQuestions;
using Tsr.Reporting.Api.Features.ReportRun;

namespace Tsr.Reporting.Api;

/// <summary>
/// reporting: runs saved reports, ready-made and made by staff. No tables: platform keeps the made ones (<c>MadeReports</c>), so that account deletion reaches them. The domain that owns a question publishes its data, already limited to the reader (classes: <c>ClassReports</c>);
/// this one filters, counts, orders and downloads. It never reads another domain's data with SQL.
/// </summary>
public static class ReportingModule
{
    /// <summary>Other domain modules this one may use (domains/CLAUDE.md rule 7). assessment (the connector's drafts of MCQ translations), classes (the data), platform (the downloads, the run log and the made reports), access (who may share a report; classes asks it for the rest).</summary>
    public static readonly IReadOnlyList<string> Dependencies = ["access", "assessment", "classes", "platform"];

    public static IServiceCollection AddReporting(this IServiceCollection services)
    {
        services.TryAddSingleton(ReportLimits.Default);
        services.AddConnector();
        return services;
    }

    public static IEndpointRouteBuilder MapReporting(this IEndpointRouteBuilder routes)
    {
        routes.MapReportList();
        routes.MapReportRun();
        routes.MapReportDetail();
        routes.MapReportDownload();
        routes.MapReportMessage();
        routes.MapReportPreview();
        routes.MapReportMake();
        routes.MapReportQuestions();
        routes.MapReportHistory();
        routes.MapConnector();
        return routes;
    }
}
