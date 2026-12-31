using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Tsr.Access.Api;
using Tsr.Content.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Content.Api.Features.VideoGuides;

// Slice: GET /video-guides -> the guides meant for the caller. Any signed-in member; a first sign-in creates the member's row. Contract: spec/api.yaml.

internal static class VideoGuidesSlice
{
    internal sealed record VideoGuideItem(string Title, string Description, string Url);

    public static IEndpointRouteBuilder MapVideoGuides(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/video-guides", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, Permissions permissions, VideoGuideList list, CancellationToken ct)
    {
        if (context.GetCaller() is not { } caller)
        {
            return Problem.Unauthenticated();
        }

        var access = await permissions.ForUserAsync(caller, ct);
        var roleId = await permissions.RoleIdAsync(caller, ct);
        List<VideoGuideItem> items = [.. list.For(caller.Token, roleId, access.Scopes).Select(g => new VideoGuideItem(g.Title, g.Description, g.Url))];
        return Results.Json(items, ContentJson.Answers.VideoGuideAnswer);
    }
}
