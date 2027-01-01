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
    private const string Bucket = "meeting-lookup";
    private const int PerMinute = 20;

    public static Refusal? Refuse(MemberRateLimit limit, int token) =>
        limit.Allow(Bucket, token, PerMinute, 60) ? null : new Refusal(StatusCodes.Status429TooManyRequests, TooMany);
}
