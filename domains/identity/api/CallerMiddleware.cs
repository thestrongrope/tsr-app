using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Tsr.Shared.Api;

namespace Tsr.Identity.Api;

/// <summary>
/// Runs once per request, before the endpoint. For a member route (<see cref="MemberRoute"/>) it
/// reproduces PHP's api_authenticate() in PHP's order, with PHP's status and detail for every refusal
/// (phase-2-identity-recon.md, section 3): token, email, recently deleted (create routes), member row,
/// guest, live deletion; then it records the sign-in and sets the caller. A connector route goes to <see cref="ConnectionGate"/>. Other routes pass untouched.
/// </summary>
internal sealed class CallerMiddleware(RequestDelegate next, ICallerVerifier verifier)
{
    // The directory is scoped, so it arrives per request here, never in the (singleton) constructor.
    public async Task InvokeAsync(HttpContext context, MemberDirectory members)
    {
        // A connected AI app (/mcp): its own key and its own checks; a member's sign-in is never looked at here.
        if (context.GetEndpoint()?.Metadata.GetMetadata<ConnectionRoute>() is not null)
        {
            await ConnectedAsync(context);
            return;
        }

        var route = context.GetEndpoint()?.Metadata.GetMetadata<MemberRoute>();
        if (route is null)
        {
            await next(context);
            return;
        }

        var early = route.Precheck?.Invoke(context);
        if (early is not null)
        {
            await early.ExecuteAsync(context);
            return;
        }

        var (refusal, caller) = route.Optional
            ? await AuthenticateOptionalAsync(context, members)
            : await AuthenticateAsync(context, members, route.CreatesMember);
        if (refusal is not null)
        {
            await refusal.ExecuteAsync(context);
            return;
        }

        if (caller is not null)
        {
            context.SetCaller(caller);
        }

        await next(context);
    }

    private async Task ConnectedAsync(HttpContext context)
    {
        // Resolved here, not injected: only these requests need it, and with it access.
        var refusal = await context.RequestServices.GetRequiredService<ConnectionGate>().RefuseAsync(context, context.RequestAborted);
        if (refusal is null)
        {
            await next(context);
            return;
        }

        await refusal.ExecuteAsync(context);
    }

    /// <summary>An optional sign-in (<see cref="MemberRoute.Optional"/>): no credentials is no caller; any other failure is 401 "Authentication failed", as PHP's quiz_info.php.</summary>
    private async Task<(IResult? Refusal, Caller? Caller)> AuthenticateOptionalAsync(HttpContext context, MemberDirectory members)
    {
        var ct = context.RequestAborted;
        var verification = await verifier.VerifyAsync(context.Request, ct);
        if (verification.Status == VerifyStatus.NoCredentials)
        {
            return (null, null);
        }

        var user = verification.Status == VerifyStatus.Verified ? await members.FindAsync(verification.Identity!, false, ct) : null;
        return user is null || user.Token == 0
            ? (Problem.Detail(StatusCodes.Status401Unauthorized, "Authentication failed"), null)
            : (null, new Caller(user.Id, user.Token));
    }

    private async Task<(IResult? Refusal, Caller? Caller)> AuthenticateAsync(HttpContext context, MemberDirectory members, bool create)
    {
        var ct = context.RequestAborted;
        var verification = await verifier.VerifyAsync(context.Request, ct);
        var who = verification.Identity;
        switch (verification.Status)
        {
            case VerifyStatus.NoCredentials:
                return (Problem.Detail(StatusCodes.Status401Unauthorized, "Not authenticated"), null);
            case VerifyStatus.InvalidToken:
                return (Problem.Detail(StatusCodes.Status401Unauthorized, "Invalid auth token"), null);
            case VerifyStatus.NoEmail:
                return (Problem.Detail(StatusCodes.Status401Unauthorized, "Email not present in token"), null);
        }

        if (create && await members.RecentlyDeletedAsync(who!.Email, ct))
        {
            return (Problem.Detail(
                StatusCodes.Status403Forbidden,
                "This account has been deleted. Please sign out and sign in again to start afresh.",
                "completed"), null);
        }

        var user = await members.FindAsync(who!, create, ct);
        if (user is null)
        {
            return (Problem.Detail(StatusCodes.Status404NotFound, "User not found"), null);
        }

        if (user.Token == 0)
        {
            return (Problem.Detail(StatusCodes.Status403Forbidden, "Registration incomplete"), null);
        }

        var deletion = await members.LiveDeletionStatusAsync(user.Token, ct);
        if (deletion is not null && !DeletionGate.Allows(RoutePattern(context), context.Request.Method))
        {
            return (Problem.Detail(StatusCodes.Status403Forbidden, "Account deletion pending", deletion), null);
        }

        await members.RecordSignInAsync(user, LoginTracking.From(context.Request), ct);
        return (null, new Caller(user.Id, user.Token));
    }

    private static string RoutePattern(HttpContext context) =>
        (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? string.Empty;
}
