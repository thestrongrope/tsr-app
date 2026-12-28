using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Tsr.Access.Api;
using Tsr.Shared.Api;

namespace Tsr.Identity.Api.Domain;

/// <summary>What the connector's routes and its gate share: off, the per-address limit, who may connect, and the address a sign-in returns to.</summary>
internal static class Connector
{
    /// <summary>The <c>reports</c> scope: the only one there is.</summary>
    public const string Scope = "reports";

    /// <summary>Who may allow a connected app to be given student data, and ask it about students.</summary>
    private const string StudentData = "student-attendance:connect";

    /// <summary>With no app switched on every route of the connector is 404, before any sign-in (REP-R97).</summary>
    public static IResult? Off(HttpContext context) =>
        context.RequestServices.GetRequiredService<ConnectorSettings>().On ? null : Problem.Detail(StatusCodes.Status404NotFound, "Not Found");

    /// <summary>Whether this caller's address may call a public route again within the minute; when not, the answer says when to.</summary>
    public static bool Allow(HttpContext context, string bucket, int perMinute)
    {
        var limit = context.RequestServices.GetRequiredService<MemberRateLimit>();
        var address = ClientAddress.RateKey(context);
        if (limit.Allow(bucket, address, perMinute, 60))
        {
            return true;
        }

        context.Response.Headers.RetryAfter = limit.RetryAfterSeconds(bucket, address, 60).ToString(CultureInfo.InvariantCulture);
        return false;
    }

    /// <summary>A member may connect when they may open reports and, during a pilot, are on the list.</summary>
    public static async Task<bool> MayConnectAsync(ConnectorSettings settings, Permissions permissions, Caller caller, CancellationToken ct) =>
        caller.Token != 0 && settings.MayUse(caller.UserId) && await permissions.CanAsync(caller, "reports:read", AccessTarget.None, ct);

    /// <summary>Whether student data is switched on and this member may have it in an app.</summary>
    public static async Task<bool> MayHaveStudentsAsync(ConnectorSettings settings, Permissions permissions, Caller caller, CancellationToken ct) =>
        settings.Students && await permissions.CanAsync(caller, StudentData, AccessTarget.None, ct);

    /// <summary>The app's return address with our answer on it; <c>state</c> as the app sent it and <c>iss</c>, our address (RFC 9207).</summary>
    public static string Back(string redirect, string name, string value, string? state, string issuer)
    {
        var address = redirect + "?" + name + "=" + Uri.EscapeDataString(value);
        if (state is not null)
        {
            address += "&state=" + Uri.EscapeDataString(state);
        }

        return address + "&iss=" + Uri.EscapeDataString(issuer);
    }
}
