using System.Text.Json;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Domain;

/// <summary>The fields the team routes send, each refused with 422 and a plain sentence.</summary>
internal static class TeamInput
{
    private const string BadName = "The name must be 1 to 100 characters.";
    private const string BadGender = "Choose Gents or Ladies.";
    private const string BadParent = "parent_id must be a team or empty.";
    private const string BadPosition = "The position must be Coordinator, Data administrator or Member.";
    private const string BadToken = "token must be a member number.";
    private const string GuestToken = "The guest number is shared and cannot be in a team.";

    public static Outcome<string> Name(JsonBody body)
    {
        var value = body.Get("name");
        var name = value.ValueKind == JsonValueKind.String ? TeamRules.NameOf(value.GetString()!) : null;
        return name is null ? Invalid<string>(BadName) : Outcome<string>.Ok(name);
    }

    public static Outcome<int> Gender(JsonBody body) =>
        Number(body, "gender") is int gender and (AccessEngine.GenderGents or AccessEngine.GenderLadies) ? Outcome<int>.Ok(gender) : Invalid<int>(BadGender);

    /// <summary>The parent: null when the field is absent or null.</summary>
    public static Outcome<int?> Parent(JsonBody body)
    {
        if (body.Get("parent_id").ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return Outcome<int?>.Ok(null);
        }

        return Number(body, "parent_id") is int id ? Outcome<int?>.Ok(id) : Invalid<int?>(BadParent);
    }

    public static Outcome<string> Position(JsonBody body)
    {
        var value = body.Get("position");
        var position = value.ValueKind == JsonValueKind.String ? value.GetString()! : string.Empty;
        return TeamRules.IsPosition(position) ? Outcome<string>.Ok(position) : Invalid<string>(BadPosition);
    }

    public static Outcome<int> Token(JsonBody body) => Number(body, "token") switch
    {
        0 => Invalid<int>(GuestToken),
        int token and > 0 => Outcome<int>.Ok(token),
        _ => Invalid<int>(BadToken),
    };

    private static int? Number(JsonBody body, string field)
    {
        var value = body.Get(field);
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : null;
    }

    private static Outcome<T> Invalid<T>(string detail) => Outcome<T>.Fail(422, detail);
}
