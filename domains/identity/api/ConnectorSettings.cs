using System.Globalization;
using Microsoft.Extensions.Configuration;
using Tsr.Identity.Api.Domain;

namespace Tsr.Identity.Api;

/// <summary>
/// The connector's five settings, all empty by default. <see cref="Students"/> offers student attendance to connected apps: <c>on</c>, or empty. No apps: the connector is off and every route of it answers 404. Apps on without both
/// addresses or the list of who may connect, an unknown app, an app without a client_id or a mistyped value stops the start.
/// </summary>
internal sealed record ConnectorSettings(IReadOnlyList<ConnectedApp> Apps, string Url, string WebUrl, IReadOnlySet<int>? Users, bool Students)
{
    private const string AppsKey = "TSR_CONNECTOR_APPS";
    private const string UrlKey = "TSR_CONNECTOR_URL";
    private const string WebKey = "TSR_CONNECTOR_WEB_URL";
    private const string UsersKey = "TSR_CONNECTOR_USERS";
    private const string StudentsKey = "TSR_CONNECTOR_STUDENTS";
    private const string Everyone = "all";

    public bool On => Apps.Count > 0;

    /// <summary>The address of the connector itself: what an AI app is given, and what its <c>resource</c> must name.</summary>
    public string Resource => Url + "/mcp";

    /// <summary>The pilot list; without one (<c>all</c>) every member who may open reports may connect.</summary>
    public bool MayUse(int userId) => Users is null || Users.Contains(userId);

    public ConnectedApp? ByClientId(string clientId) => Apps.FirstOrDefault(a => a.ClientId == clientId);

    public bool IsOn(string name) => Apps.Any(a => a.Name == name);

    public static ConnectorSettings Create(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var apps = Parts(configuration[AppsKey]).Distinct().Select(Named).ToList();
        var url = Address(configuration, UrlKey, required: apps.Count > 0);
        var web = Address(configuration, WebKey, required: apps.Count > 0);
        return new ConnectorSettings(apps, url, web, PilotList(configuration[UsersKey], required: apps.Count > 0), StudentsOn(configuration[StudentsKey]));
    }

    private static bool StudentsOn(string? value) => value?.Trim() switch
    {
        null or "" => false,
        "on" => true,
        _ => throw new InvalidOperationException(StudentsKey + " must be 'on' or empty."),
    };

    private static string[] Parts(string? value) => (value ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static ConnectedApp Named(string name)
    {
        var app = ConnectedApps.All.FirstOrDefault(a => a.Name == name)
            ?? throw new InvalidOperationException(AppsKey + " names '" + name + "', which is not on the list: " + string.Join(", ", ConnectedApps.All.Select(a => a.Name)) + ".");
        return app.ClientId is not null
            ? app
            : throw new InvalidOperationException(AppsKey + " names '" + name + "', which has no client_id yet (domain/ConnectedApps.cs) and cannot be switched on.");
    }

    // https, or http on this computer only; no query, fragment or trailing slash, because paths are appended to it and apps compare it exactly.
    private static string Address(IConfiguration configuration, string key, bool required)
    {
        var value = configuration[key]?.Trim() ?? string.Empty;
        if (value.Length == 0)
        {
            return required ? throw new InvalidOperationException(key + " is not set, and " + AppsKey + " switches the connector on.") : value;
        }

        var fine = Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback))
            && uri.Query.Length == 0 && uri.Fragment.Length == 0 && !value.EndsWith('/');
        return fine ? value : throw new InvalidOperationException(key + " must be an https address without a query or a trailing slash (http only for localhost).");
    }

    // Null for everyone. That is said in a word, so that a list left out or lost does not open the connector to all.
    private static HashSet<int>? PilotList(string? value, bool required)
    {
        var parts = Parts(value);
        if (parts is [Everyone])
        {
            return null;
        }

        return parts.Length > 0 || !required
            ? [.. parts.Select(UserId)]
            : throw new InvalidOperationException(UsersKey + " is not set, and " + AppsKey + " switches the connector on: name user ids, or '" + Everyone + "'.");
    }

    private static int UserId(string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0
            ? id
            : throw new InvalidOperationException(UsersKey + " must be user ids separated by commas, or '" + Everyone + "' alone.");
}
