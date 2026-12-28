using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Tsr.Shared.Api;

/// <summary>
/// Marks an endpoint that only a member's connected AI app may call. identity's middleware reads it: it verifies the connector key, refuses the request before the handler runs, and sets the caller and the app's name.
/// A <see cref="MemberRoute"/> never accepts a connector key, and this one never accepts a member's own sign-in.
/// </summary>
public sealed record ConnectionRoute;

/// <summary>The name a person reads of a connected AI app. identity keeps the list of apps; reporting names the one a saved or asked question came through.</summary>
public static class ConnectedAppTitles
{
    /// <summary>An app since taken off the list keeps its stored name.</summary>
    public static string Of(string app) => app switch
    {
        "claude-code" => "Claude Code",
        "claude" => "Claude",
        "chatgpt" => "ChatGPT",
        _ => app,
    };
}

/// <summary>Student data for the connected AI app of this request: whether it is switched on, and whether the member has allowed it to this connection.</summary>
public sealed record StudentData(bool Offered, bool Allowed);

public static class ConnectionRouteExtensions
{
    private const string AppKey = "tsr.connected-app";
    private const string StudentKey = "tsr.connected-app-students";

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

    public static void SetStudentData(this HttpContext context, StudentData data) => context.Items[StudentKey] = data;

    /// <summary>Neither offered nor allowed unless identity has said so for this request.</summary>
    public static StudentData GetStudentData(this HttpContext context) =>
        context.Items.TryGetValue(StudentKey, out var value) && value is StudentData data ? data : new StudentData(false, false);
}
