using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Membership.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Membership.Api.Features.ReportRegistrationsRemoved;

// Slice: GET /reports/registrations/removed?gender -> {gender, complete, people[...]}: the people removed from a class who are in no active class, latest to leave first, at most 5000 (issue 391).
// Guard: the waiting list's (registrations:read for the gender; no row scope beyond the gender). Rules: domain/RemovedRegistrations.cs. Contract: spec/api.yaml.
internal static class ReportRegistrationsRemovedSlice
{
    internal sealed record Answer(int Gender, bool Complete, IReadOnlyList<RemovedRegistrations.Person> People);

    public static IEndpointRouteBuilder MapReportRegistrationsRemoved(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/reports/registrations/removed", HandleAsync).RequireMember(createsMember: true);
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

        var list = await RemovedRegistrations.LoadAsync(source, gender, ct);
        return Results.Json(new Answer(gender, list.Complete, list.Items), MembershipJson.Answers.ReportRegistrationsRemovedAnswer);
    }
}
