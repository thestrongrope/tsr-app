using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.AdminCompetitionCopy;

// Slice: POST /admin/competitions/{id}/copy -> a new quiz of the same kind with the settings, the series and rules text, both pictures and as many episodes, but no date and no question; answered as it reads. Contract: spec/api.yaml.
// Order: quiz:admin (401, 403), the quiz (404). One transaction. Event assessment.competition_changed {competitionId (the new one), action: copied}.

internal static class AdminCompetitionCopySlice
{
    public static IEndpointRouteBuilder MapAdminCompetitionCopy(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/admin/competitions/{id}/copy", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(
        string id, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var (caller, refusal) = await QuizAdmin.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        await using var tx = await source.BeginAsync(ct);
        var from = int.TryParse(id, CultureInfo.InvariantCulture, out var number) ? await CompetitionStore.FindAsync(tx, number, ct) : null;
        if (from is null)
        {
            return Refusals.QuizNotFound();
        }

        var settings = from.Settings with { RegistrationAt = null, EndsAt = null, LeavesHomeAt = null };
        var copy = await CompetitionStore.InsertAsync(tx, settings, from.Episodes.Count, caller!.Token, clock, ct);
        await CompetitionPictureStore.CopyAsync(tx, from.Id, copy, caller.Token, clock, ct);
        await CompetitionStore.EventAsync(tx, copy, "copied", clock, ct);
        var created = await CompetitionStore.FindAsync(tx, copy, ct);
        await tx.CommitAsync(ct);
        return Results.Json(CompetitionBody.From(created!), AssessmentJson.Competitions.CompetitionBody);
    }
}
