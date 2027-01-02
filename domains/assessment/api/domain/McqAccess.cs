using Microsoft.AspNetCore.Http;
using Tsr.Access.Api;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Domain;

/// <summary>Who may use the MCQ page: a member who holds <c>standard-mcqs:update</c>.</summary>
internal static class McqAccess
{
    /// <summary>401 or 403, else the caller.</summary>
    public static async Task<(Caller? Caller, IResult? Refusal)> GuardAsync(HttpContext context, Permissions permissions, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return (null, Problem.Unauthenticated());
        }

        return await permissions.CanAsync(caller, "standard-mcqs:update", AccessTarget.None, ct)
            ? (caller, null)
            : (null, Refusals.NotPermitted());
    }
}
