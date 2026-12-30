using System.Text.RegularExpressions;

namespace Tsr.Identity.Api.Domain;

/// <summary>
/// One AI app a member may connect: the name the database uses, the <c>client_id</c> it publishes (a web address: compared, never opened) if it has one,
/// and the return addresses a sign-in of it may go to. What proves an app is that address, never the name it gives itself.
/// </summary>
internal sealed record ConnectedApp(string Name, string? ClientId, Predicate<string> Allows)
{
    /// <summary>The app keeps one renewal key for as long as the connection lives, so ours does not change on use.</summary>
    public bool KeepsRenewalKey { get; init; }
}

/// <summary>The list of apps the owner keeps (REP-R84, REP-R147). To add one: its line here, its title in <c>ConnectedAppTitles</c>.</summary>
internal static partial class ConnectedApps
{
    // Named only by its published client_id: another program that returns to this computer must not be taken for it.
    private static readonly ConnectedApp ClaudeCode =
        new("claude-code", "https://claude.ai/oauth/claude-code-client-metadata", address => Loopback().Match(address) is { Success: true } own && own.Groups["path"].Value == "/callback");

    public static readonly IReadOnlyList<ConnectedApp> All =
    [
        ClaudeCode,
        new("claude", "https://claude.ai/oauth/mcp-oauth-client-metadata", Only("https://claude.ai/api/mcp/auth_callback")),
        new("chatgpt", "https://chatgpt.com/oauth/client.json", Only("https://chatgpt.com/connector_platform_oauth_redirect")),

        // developers.google.com/connected-apps/mcp/oauth: the addresses, and the renewal key that must stay the same.
        new("gemini", null, address => Gemini().IsMatch(address)) { KeepsRenewalKey = true },
        new("grok", null, Only("https://grok.com/connectors-oauth-exchange-code/")),
        new("meta-ai", null, Only("https://agent.meta.ai/api/hatch/oauth/callback")),

        // Any program on the person's own computer.
        new("local-app", null, address => Loopback().IsMatch(address)),
    ];

    /// <summary>The app a sign-in names: by its published <c>client_id</c>, or by the name a registration gave it.</summary>
    public static ConnectedApp? ByClientId(string clientId) => All.FirstOrDefault(a => a.ClientId == clientId || a.Name == clientId);

    /// <summary>The app that all these addresses belong to, or null.</summary>
    public static ConnectedApp? ByReturnAddresses(IReadOnlyCollection<string> addresses) =>
        addresses.Count == 0 ? null : All.FirstOrDefault(a => a != ClaudeCode && addresses.All(address => a.Allows(address)));

    public static bool IsListed(string name) => All.Any(a => a.Name == name);

    private static Predicate<string> Only(string listed) => address => string.Equals(address, listed, StringComparison.Ordinal);

    // The port is the program's choice at each sign-in (RFC 8252 7.3).
    [GeneratedRegex(@"^http://(?:localhost|127\.0\.0\.1|\[::1\])(?::[0-9]{1,5})?(?<path>/[A-Za-z0-9._~/-]*)\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex Loopback();

    // Every Google developer has an address on this site; user_bound_custom-mcp- marks the ones of Gemini's custom apps.
    [GeneratedRegex(@"^https://oauth-redirect(?:-sandbox|-test)?\.googleusercontent\.com/[ar]/user_bound_custom-mcp-[A-Za-z0-9_-]+\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex Gemini();
}
