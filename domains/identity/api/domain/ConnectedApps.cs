using System.Text.RegularExpressions;

namespace Tsr.Identity.Api.Domain;

/// <summary>
/// One AI app a member may connect: the name the setting and the database use, the <c>client_id</c> it sends
/// (a web address it publishes: compared, never opened) and the only addresses a sign-in may return to. No <c>client_id</c> means the app cannot be switched on.
/// </summary>
internal sealed partial record ConnectedApp(string Name, string? ClientId, IReadOnlyList<string> Redirects)
{
    /// <summary>True when the address is one of the app's: compared exactly, except that the port of a loopback address is not looked at (RFC 8252 7.3).</summary>
    public bool Allows(string redirect)
    {
        var loopback = Loopback().Match(redirect);
        var compared = loopback.Success ? loopback.Groups["host"].Value + loopback.Groups["path"].Value : redirect;
        return Redirects.Contains(compared, StringComparer.Ordinal);
    }

    [GeneratedRegex(@"^(?<host>http://(?:localhost|127\.0\.0\.1))(?::[0-9]{1,5})?(?<path>/[^?#]*)\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex Loopback();
}

/// <summary>The list of apps the owner keeps (REP-R84). TSR_CONNECTOR_APPS chooses which of them are on.</summary>
internal static class ConnectedApps
{
    // Claude on the web, desktop and phone: its client_id is not documented. A refused client_id is logged, so the first try shows it; put it here and "claude" can be switched on.
    private const string? ClaudeWebClientId = null;

    public static readonly IReadOnlyList<ConnectedApp> All =
    [
        new("claude-code", "https://claude.ai/oauth/claude-code-client-metadata", ["http://localhost/callback", "http://127.0.0.1/callback"]),
        new("claude", ClaudeWebClientId, ["https://claude.ai/api/mcp/auth_callback"]),
        new("chatgpt", "https://chatgpt.com/oauth/client.json", ["https://chatgpt.com/connector_platform_oauth_redirect"]),
    ];
}
