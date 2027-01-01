using System.Text.Json;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Domain;

/// <summary>The fields the team routes send, each refused with 422 and a plain sentence.</summary>
internal static class TeamInput
{
    private const string BadName = "The name must be 1 to 100 characters.";
    private const string BadGender = "Choose Gents or Ladies.";
    private const string BadTeams = "team_ids must be a list of teams.";
    private const string BadPosition = "The position must be Coordinator, Data administrator or Member.";
    private const string BadRhythm = "Choose weekly, fortnightly, monthly, when needed or does not meet.";
    private const string GuestToken = "The guest number is shared and cannot be in a team.";

    public static Outcome<string> Name(JsonBody body)
    {
        var value = body.Get("name");
        var name = value.ValueKind == JsonValueKind.String ? TeamRules.NameOf(value.GetString()!) : null;
        return name is null ? Invalid<string>(BadName) : Outcome<string>.Ok(name);
    }

    public static Outcome<int> Gender(JsonBody body) =>
        Number(body, "gender") is int gender and (AccessEngine.GenderGents or AccessEngine.GenderLadies) ? Outcome<int>.Ok(gender) : Invalid<int>(BadGender);

    /// <summary>A group's teams, each once.</summary>
    public static Outcome<int[]> TeamIds(JsonBody body)
    {
        var value = body.Get("team_ids");
        if (value.ValueKind != JsonValueKind.Array)
        {
            return Invalid<int[]>(BadTeams);
        }

        var ids = new HashSet<int>();
        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Number || !item.TryGetInt32(out var id))
            {
                return Invalid<int[]>(BadTeams);
            }

            ids.Add(id);
        }

        return Outcome<int[]>.Ok([.. ids.Order()]);
    }

    public static Outcome<string> Position(JsonBody body)
    {
        var value = body.Get("position");
        var position = value.ValueKind == JsonValueKind.String ? value.GetString()! : string.Empty;
        return TeamRules.IsPosition(position) ? Outcome<string>.Ok(position) : Invalid<string>(BadPosition);
    }

    public static Outcome<string> Rhythm(JsonBody body)
    {
        var value = body.Get("rhythm");
        var rhythm = value.ValueKind == JsonValueKind.String ? value.GetString()! : string.Empty;
        return TeamRules.IsRhythm(rhythm) ? Outcome<string>.Ok(rhythm) : Invalid<string>(BadRhythm);
    }

    public static Outcome<int> Token(JsonBody body, string field = "token") => Number(body, field) switch
    {
        0 => Invalid<int>(GuestToken),
        int token and > 0 => Outcome<int>.Ok(token),
        _ => Invalid<int>($"{field} must be a member number."),
    };

    private static int? Number(JsonBody body, string field)
    {
        var value = body.Get(field);
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : null;
    }

    private static Outcome<T> Invalid<T>(string detail) => Outcome<T>.Fail(422, detail);
}
