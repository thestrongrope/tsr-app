using System.Globalization;
using Microsoft.Extensions.Configuration;
using Tsr.Identity.Api.Domain;

namespace Tsr.Identity.Api;

/// <summary>
/// The connector's three settings, all empty by default. Nobody named: the connector is off and every route of it answers 404. People named without both
/// addresses, or a mistyped value, stops the start. Which apps may connect is in <see cref="ConnectedApps"/>.
/// </summary>
internal sealed record ConnectorSettings(string Url, string WebUrl, IReadOnlySet<int>? Users)
{
    private const string UrlKey = "TSR_CONNECTOR_URL";
    private const string WebKey = "TSR_CONNECTOR_WEB_URL";
    private const string UsersKey = "TSR_CONNECTOR_USERS";
    private const string Everyone = "all";

    public bool On => Users is not { Count: 0 };

    /// <summary>The address of the connector itself: what an AI app is given, and what its <c>resource</c> must name.</summary>
    public string Resource => Url + "/mcp";

    /// <summary>The pilot list; without one (<c>all</c>) every member who may open reports may connect.</summary>
    public bool MayUse(int userId) => Users is null || Users.Contains(userId);

    public static ConnectorSettings Create(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var users = PilotList(configuration[UsersKey]);
        var on = users is not { Count: 0 };
        return new ConnectorSettings(Address(configuration, UrlKey, on), Address(configuration, WebKey, on), users);
    }

    private static string[] Parts(string? value) => (value ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    // https, or http on this computer only; no query, fragment or trailing slash, because paths are appended to it and apps compare it exactly.
    private static string Address(IConfiguration configuration, string key, bool required)
    {
        var value = configuration[key]?.Trim() ?? string.Empty;
        if (value.Length == 0)
        {
            return required ? throw new InvalidOperationException(key + " is not set, and " + UsersKey + " switches the connector on.") : value;
        }

        var fine = Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback))
            && uri.Query.Length == 0 && uri.Fragment.Length == 0 && !value.EndsWith('/');
        return fine ? value : throw new InvalidOperationException(key + " must be an https address without a query or a trailing slash (http only for localhost).");
    }

    // Null for everyone. That is said in a word, so that a list left out or lost closes the connector and does not open it to all.
    private static HashSet<int>? PilotList(string? value)
    {
        var parts = Parts(value);
        return parts is [Everyone] ? null : [.. parts.Select(UserId)];
    }

    private static int UserId(string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0
            ? id
            : throw new InvalidOperationException(UsersKey + " must be user ids separated by commas, or '" + Everyone + "' alone.");
}
