using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Membership.Api.Domain;
using Tsr.Platform.Api;
using Tsr.Shared.Api;

namespace Tsr.Membership.Api.Features.ReportRegistrationsNewDownload;

// Slice: GET /reports/registrations/newly-registered/download?format=xlsx|pdf&gender -> the newly registered as a file, with every column the screen shows (issue 391). Order: format (422, before the sign-in),
// sign-in, registrations:read for the gender (403), then the same people as the screen. A PDF of more than 1000 people is 422; limits and file: domain/CategoryDownload.cs.
internal static class ReportRegistrationsNewDownloadSlice
{
    private static readonly string[] Headers =
    [
        "Token", "Name", "Status", "Registered On", "For Class", "Email", "Mobile", "Residence", "Location", "Work", "Birth Year", "Level", "Class Number", "Profession", "Islamic Study", "Interests", "City", "Country", "Pincode",
    ];

    public static IEndpointRouteBuilder MapReportRegistrationsNewDownload(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/reports/registrations/newly-registered/download", HandleAsync).RequireMember(createsMember: true, precheck: ReportExport.FormatRefusal);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, NpgsqlDataSource source, Permissions permissions, ReportExport export, TimeProvider clock, CancellationToken ct)
    {
        if (!ReportExport.TryGetFormat(context, out var format))
        {
            return ReportExport.FormatRefusal(context)!;
        }

        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        var (gender, _, refusal) = await WaitingRegistrations.GuardAsync(context, permissions, caller, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var list = await WaitingRegistrations.LoadNewlyAsync(source, gender, ct);
        var file = new CategoryFile("Newly registered", "Registrations-new", gender, Headers, [.. list.Items.Select(Row)], list.Complete);
        return await CategoryDownload.AsFileAsync(export, file, format, clock, ct);
    }

    private static IReadOnlyList<object?> Row(WaitingRegistrations.Item p) =>
    [
        p.Token, p.Name, p.Status, p.RegisteredOn, p.RequestedClass, p.Email, p.Mobile, p.ResidenceLocation, p.PreferredLocation, p.WorkLocation, p.BirthYear, p.ClassLevel, p.ClassNumber, p.Profession,
        p.IslamicStudyYears, p.Interests, p.City, p.Country, p.Zip,
    ];
}
