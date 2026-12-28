using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Tsr.Identity.Api.Domain;

/// <summary>The connector's keys (request ids, codes, access and renewal keys): 32 random bytes as text, stored only as SHA-256, never logged. And PKCE S256.</summary>
internal static partial class ConnectorKeys
{
    private const int LoggedLength = 200;

    public static string New() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    /// <summary>True for text of the shape <see cref="New"/> makes; anything else is refused before the database is asked.</summary>
    public static bool IsKey(string? text) => text is not null && Shape().IsMatch(text);

    /// <summary>SHA-256 as hex text: what is stored and compared. Hex, so a case-blind column compares it exactly.</summary>
    public static string Hash(string key) => Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(key)));

    /// <summary>The challenge of a verifier, or null when the verifier is not 43 to 128 unreserved characters (RFC 7636 4.1).</summary>
    public static string? Challenge(string? verifier) => verifier is not null && Verifier().IsMatch(verifier) ? Hash(verifier) : null;

    /// <summary>A sent code_challenge (the base64url of a SHA-256) as hex, as <see cref="Challenge"/> writes it; null when it is not one.</summary>
    public static string? SentChallenge(string? challenge) =>
        IsKey(challenge) && Base64Url.IsValid(challenge) ? Convert.ToHexStringLower(Base64Url.DecodeFromChars(challenge)) : null;

    /// <summary>A stranger's text made safe for one log line: no control characters or line separators, at most 200 characters.</summary>
    public static string ForLog(string text) =>
        new([.. text.Where(c => !char.IsControl(c) && c is not ('\u2028' or '\u2029')).Take(LoggedLength)]);

    [GeneratedRegex(@"^[A-Za-z0-9_-]{43}\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex Shape();

    [GeneratedRegex(@"^[A-Za-z0-9._~-]{43,128}\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex Verifier();
}
