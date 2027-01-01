using System.Text.Json;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Domain;

/// <summary>"This one, or this and all after it", asked at each change and cancellation of a repeated meeting.</summary>
internal static class ScopeInput
{
    private const string BadScope = "scope must be one or following.";

    public static Outcome<bool> Following(JsonBody body)
    {
        var value = body.Get("scope");
        if (value.ValueKind == JsonValueKind.Undefined)
        {
            return Outcome<bool>.Ok(false);
        }

        return value.ValueKind == JsonValueKind.String && value.GetString() is "one" or "following"
            ? Outcome<bool>.Ok(value.GetString() == "following")
            : MeetingInput.Invalid<bool>(BadScope);
    }
}
