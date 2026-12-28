using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Tsr.Shared.Api;

/// <summary>
/// Marks an endpoint that only a member's connected AI app may call. identity's middleware reads it: it verifies the connector key, refuses the request before the handler runs, and sets the caller and the app's name.
/// A <see cref="MemberRoute"/> never accepts a connector key, and this one never accepts a member's own sign-in.
/// </summary>
public sealed record ConnectionRoute;

public static class ConnectionRouteExtensions
{
    private const string AppKey = "tsr.connected-app";

    public static TBuilder RequireConnection<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Add(endpoint => endpoint.Metadata.Add(new ConnectionRoute()));
        return builder;
    }

    public static void SetConnectedApp(this HttpContext context, string app) => context.Items[AppKey] = app;

    /// <summary>The short name of the AI app that calls for the member (<c>claude-code</c>), or null when the member calls.</summary>
    public static string? GetConnectedApp(this HttpContext context) => context.Items.TryGetValue(AppKey, out var value) ? value as string : null;
}
