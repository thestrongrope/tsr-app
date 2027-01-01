using Microsoft.AspNetCore.Http;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Domain;

/// <summary>
/// The limit on turning member numbers into names (issue 200): who runs a meeting is not HR and must not be able to browse the membership.
/// One count for the look up, the add by hand and each uninvited person of a record.
/// </summary>
internal static class MeetingLookups
{
    private const string TooMany = "Too many lookups. Please wait a minute and try again.";
    private const string TooManyToday = "Too many lookups today. Please try again tomorrow.";
    private const int PerMinute = 20;
    private const int PerDay = 100;

    public static Refusal? Refuse(MemberRateLimit limit, int token) =>
        !limit.Allow("meeting-lookup", token, PerMinute, 60) ? new Refusal(StatusCodes.Status429TooManyRequests, TooMany)
        : !limit.Allow("meeting-lookup-day", token, PerDay, 24 * 60 * 60) ? new Refusal(StatusCodes.Status429TooManyRequests, TooManyToday)
        : null;

    /// <summary>More numbers at once than a minute allows: refused before any of them is looked at or locked.</summary>
    public static Refusal? RefuseBatch(int numbers) => numbers > PerMinute ? new Refusal(StatusCodes.Status429TooManyRequests, TooMany) : null;
}
