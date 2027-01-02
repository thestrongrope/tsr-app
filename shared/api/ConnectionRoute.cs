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
        "gemini" => "Gemini",
        "grok" => "Grok",
        "meta-ai" => "Meta AI",
        "local-app" => "An app on your computer",
        _ => app,
    };
}

public static class ConnectionRouteExtensions
{
    private const string AppKey = "tsr.connected-app";
    private const string ChangesKey = "tsr.connected-app-changes";
    private const string FeedbackKey = "tsr.connected-app-feedback";
    private const string McqsKey = "tsr.connected-app-mcqs";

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

    public static void SetConnectionAllowsChanges(this HttpContext context) => context.Items[ChangesKey] = true;

    /// <summary>The person allowed this connection to make changes as them. Whether they may still is asked of access.</summary>
    public static bool ConnectionAllowsChanges(this HttpContext context) => context.Items.ContainsKey(ChangesKey);

    public static void SetConnectionAllowsFeedback(this HttpContext context) => context.Items[FeedbackKey] = true;

    /// <summary>The person allowed this connection to read members' feedback and answer it. Whether they may still is asked of access.</summary>
    public static bool ConnectionAllowsFeedback(this HttpContext context) => context.Items.ContainsKey(FeedbackKey);

    public static void SetConnectionAllowsMcqs(this HttpContext context) => context.Items[McqsKey] = true;

    /// <summary>The person allowed this connection to save draft translations of MCQs. Whether they may still is asked of assessment.</summary>
    public static bool ConnectionAllowsMcqs(this HttpContext context) => context.Items.ContainsKey(McqsKey);
}
