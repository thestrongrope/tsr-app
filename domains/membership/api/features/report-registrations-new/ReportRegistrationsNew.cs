using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Membership.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Membership.Api.Features.ReportRegistrationsNew;

// Slice: GET /reports/registrations/newly-registered?gender -> {gender, complete, registrants[...]}: the people on the waiting list who have never been in a class, newest registration first, at most 5000 (issue 391).
// Each item is the waiting list's own. Guard: the waiting list's (registrations:read for the gender; no row scope beyond the gender). Rules: domain/WaitingRegistrations.cs. Contract: spec/api.yaml.
internal static class ReportRegistrationsNewSlice
{
    internal sealed record Answer(int Gender, bool Complete, IReadOnlyList<WaitingRegistrations.Item> Registrants);

    public static IEndpointRouteBuilder MapReportRegistrationsNew(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/reports/registrations/newly-registered", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, NpgsqlDataSource source, Permissions permissions, CancellationToken ct)
    {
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
        return Results.Json(new Answer(gender, list.Complete, list.Items), MembershipJson.Answers.ReportRegistrationsNewAnswer);
    }
}
