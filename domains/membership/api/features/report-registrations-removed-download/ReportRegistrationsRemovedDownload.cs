using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Membership.Api.Domain;
using Tsr.Platform.Api;
using Tsr.Shared.Api;

namespace Tsr.Membership.Api.Features.ReportRegistrationsRemovedDownload;

// Slice: GET /reports/registrations/removed/download?format=xlsx|pdf&gender -> the removed people as a file, with what the screen shows; the earlier classes are one text cell (issue 391). Order: format (422,
// before the sign-in), sign-in, registrations:read for the gender (403), then the same people as the screen. A PDF of more than 1000 people is 422; limits and file: domain/CategoryDownload.cs.
internal static class ReportRegistrationsRemovedDownloadSlice
{
    private const string Unknown = "Unknown";
    private const string UnknownClass = "Unknown class";
    private const string NotRecorded = "Not recorded";

    private static readonly string[] Headers =
    [
        "Token", "Name", "Email", "Mobile", "City", "Country", "Pincode", "Registered On", "For Class", "Residence", "Location", "Work", "Birth Year", "Level", "Class Number", "Profession", "Islamic Study", "Interests",
        "Class Left", "Teacher", "Joined", "Left", "Time In Class", "Reason", "Earlier Classes",
    ];

    public static IEndpointRouteBuilder MapReportRegistrationsRemovedDownload(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/reports/registrations/removed/download", HandleAsync).RequireMember(createsMember: true, precheck: ReportExport.FormatRefusal);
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

        var list = await RemovedRegistrations.LoadAsync(source, gender, ct);
        var file = new CategoryFile("Removed from a class", "Registrations-removed", gender, Headers, [.. list.Items.Select(Row)], list.Complete);
        return await CategoryDownload.AsFileAsync(export, file, format, clock, ct);
    }

    private static IReadOnlyList<object?> Row(RemovedRegistrations.Person p) =>
    [
        p.Token, p.Name, p.Email, p.Mobile, p.City, p.Country, p.Zip, p.RegisteredOn, p.RequestedClass, p.ResidenceLocation, p.PreferredLocation, p.WorkLocation, p.BirthYear, p.ClassLevel, p.ClassNumber, p.Profession,
        p.IslamicStudyYears, p.Interests, p.ClassCode ?? UnknownClass, p.TeacherName, p.JoinedOn ?? Unknown, p.LeftOn, RemovedRegistrations.TimeText(p.Days), p.Reason ?? NotRecorded,
        string.Join("; ", p.EarlierClasses.Select(Sentence)),
    ];

    private static string Sentence(RemovedRegistrations.Entry e) =>
        $"{e.ClassCode ?? UnknownClass}, {e.TeacherName ?? "No teacher on record"}, {e.JoinedOn ?? Unknown} to {e.LeftOn}, {RemovedRegistrations.TimeText(e.Days)}, {e.Reason ?? NotRecorded}";
}
