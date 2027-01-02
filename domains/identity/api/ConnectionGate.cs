using Microsoft.AspNetCore.Http;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Identity.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Identity.Api;

/// <summary>
/// Who calls an endpoint marked <see cref="ConnectionRoute"/>. Every request reads the state: the connection live, its app still on the list, the <c>users</c> row there,
/// no live deletion, and the member still allowed to connect (to open reports, or to translate MCQs). Only our access key opens it; the key is never logged.
/// </summary>
internal sealed class ConnectionGate(
    ConnectorSettings settings, NpgsqlDataSource source, MemberDirectory members, Permissions permissions, TimeProvider clock)
{
    private const string Scheme = "Bearer ";

    /// <summary>Null when the request may go on (caller and app are then set); otherwise the refusal to send.</summary>
    public async Task<IResult?> RefuseAsync(HttpContext context, CancellationToken ct)
    {
        if (Connector.Off(context) is { } off)
        {
            return off;
        }

        var header = context.Request.Headers.Authorization.ToString();
        var key = header.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase) ? header[Scheme.Length..].Trim() : null;
        var now = clock.GetUtcNow();
        var connection = ConnectorKeys.IsKey(key) ? await AppConnections.FindAsync(source, key!, now, ct) : null;
        if (connection is null || !ConnectedApps.IsListed(connection.App))
        {
            return Unknown(context);
        }

        var caller = new Caller(connection.UserId, connection.Token);
        if (await members.LiveDeletionStatusAsync(caller.Token, ct) is not null || !await Connector.MayConnectAsync(settings, permissions, caller, ct))
        {
            return Problem.Forbidden();
        }

        await AppConnections.TouchAsync(source, connection.Id, now, ct);
        context.SetCaller(caller);
        context.SetConnectedApp(connection.App);
        if (connection.Changes)
        {
            context.SetConnectionAllowsChanges();
        }

        if (connection.Feedback)
        {
            context.SetConnectionAllowsFeedback();
        }

        if (connection.Mcqs)
        {
            context.SetConnectionAllowsMcqs();
        }

        return null;
    }

    // RFC 9728: the refusal tells the app where to learn how to sign in.
    private IResult Unknown(HttpContext context)
    {
        context.Response.Headers.WWWAuthenticate =
            $"Bearer resource_metadata=\"{settings.Url}/.well-known/oauth-protected-resource/mcp\", scope=\"{Connector.Scope}\"";
        return Problem.Detail(StatusCodes.Status401Unauthorized, "Not authenticated");
    }
}
