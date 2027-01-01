using System.Globalization;

namespace Tsr.Access.Api.Domain;

/// <summary>
/// What a change did, said by comparing the teams, groups and meetings before and after it, so that what follows from it is said too. A line holds no generated number and no time
/// of writing: the same change on the same teams gives the same lines again.
/// </summary>
internal static class TeamLines
{
    public static IEnumerable<TeamChangeLine> Between(TeamSnapshot before, TeamSnapshot after) =>
    [
        .. before.Teams.Keys.Union(after.Teams.Keys).Order().SelectMany(id => Team(before.Teams.GetValueOrDefault(id), after.Teams.GetValueOrDefault(id))),
        .. before.Groups.Keys.Union(after.Groups.Keys).Order().SelectMany(id => Group(before.Groups.GetValueOrDefault(id), after.Groups.GetValueOrDefault(id))),
        .. Cancelled(before, after),
    ];

    private static IEnumerable<TeamChangeLine> Team(TeamView? was, TeamView? now)
    {
        var name = now?.Name ?? was!.Name;
        if (was is null)
        {
            yield return new($"Open the {Side(now!.Gender)} team {name}", null, name, []);
        }
        else if (now is null)
        {
            yield return new($"Close the team {name}", null, null, []);
        }
        else
        {
            if (was.Name != now.Name)
            {
                yield return new($"Rename the team {was.Name} to {now.Name}", was.Name, now.Name, []);
            }

            if (was.Gender != now.Gender)
            {
                yield return new($"Move the team {name} from {Side(was.Gender)} to {Side(now.Gender)}", Side(was.Gender), Side(now.Gender), []);
            }
        }

        foreach (var line in Members(name, was?.Members ?? [], now?.Members ?? []))
        {
            yield return line;
        }
    }

    private static IEnumerable<TeamChangeLine> Members(string team, IReadOnlyList<TeamMemberView> was, IReadOnlyList<TeamMemberView> now)
    {
        var before = was.ToDictionary(m => m.Token);
        var after = now.ToDictionary(m => m.Token);
        foreach (var token in before.Keys.Union(after.Keys).Order())
        {
            var (old, next) = (before.GetValueOrDefault(token), after.GetValueOrDefault(token));
            var person = Person(next?.Name ?? old!.Name, token);
            if (old is null)
            {
                yield return new($"Add {person} to {team} as {Position(next!.Position)}", null, Position(next.Position), [token]);
            }
            else if (next is null)
            {
                yield return new($"Remove {person} from {team} (was {Position(old.Position)})", Position(old.Position), null, [token]);
            }
            else if (old.Position != next.Position)
            {
                yield return new($"Change {person} in {team} from {Position(old.Position)} to {Position(next.Position)}", Position(old.Position), Position(next.Position), [token]);
            }

            if (old?.StandIn?.Token == next?.StandIn?.Token)
            {
                continue;
            }

            if (old?.StandIn is { } ended)
            {
                var standIn = Person(ended.Name, ended.Token);
                yield return new($"End {standIn} standing in for {person} in {team}", standIn, null, [ended.Token, token]);
            }

            if (next?.StandIn is { } chosen)
            {
                var standIn = Person(chosen.Name, chosen.Token);
                yield return new($"Make {standIn} stand in for {person} in {team}", null, standIn, [chosen.Token, token]);
            }
        }
    }

    private static IEnumerable<TeamChangeLine> Group(GroupView? was, GroupView? now)
    {
        var name = now?.Name ?? was!.Name;
        if (was is null)
        {
            yield return new($"Open the {Side(now!.Gender)} group {name}", null, name, []);
        }
        else if (now is null)
        {
            yield return new($"Close the group {name}", null, null, []);
        }
        else if (was.Name != now.Name)
        {
            yield return new($"Rename the group {was.Name} to {now.Name}", was.Name, now.Name, []);
        }

        var (heldBefore, heldNow) = (was?.Teams ?? [], now?.Teams ?? []);
        foreach (var team in heldNow.Where(t => heldBefore.All(b => b.Id != t.Id)))
        {
            yield return new($"Put the team {team.Name} in the group {name}", null, team.Name, []);
        }

        foreach (var team in heldBefore.Where(t => heldNow.All(a => a.Id != t.Id)))
        {
            yield return new($"Take the team {team.Name} out of the group {name}", team.Name, null, []);
        }

        foreach (var line in People(name, was?.People ?? [], now?.People ?? []))
        {
            yield return line;
        }
    }

    // A change of lead is said as one; anybody else who comes to be in the group or no longer is, as joining or leaving it.
    private static IEnumerable<TeamChangeLine> People(string group, IReadOnlyList<GroupPerson> was, IReadOnlyList<GroupPerson> now)
    {
        var (oldLead, newLead) = (was.FirstOrDefault(p => p.Lead), now.FirstOrDefault(p => p.Lead));
        int[] leads = [];
        if (oldLead?.Token != newLead?.Token)
        {
            leads = [.. new[] { oldLead?.Token, newLead?.Token }.OfType<int>()];
            if (oldLead is not null)
            {
                var person = Person(oldLead.Name, oldLead.Token);
                yield return new($"{person} no longer leads the group {group}", person, null, [oldLead.Token]);
            }

            if (newLead is not null)
            {
                var person = Person(newLead.Name, newLead.Token);
                yield return new($"Make {person} lead of the group {group}", null, person, [newLead.Token]);
            }
        }

        foreach (var joined in now.Where(p => !leads.Contains(p.Token) && was.All(b => b.Token != p.Token)))
        {
            yield return new($"{Person(joined.Name, joined.Token)} joins the group {group}", null, null, [joined.Token]);
        }

        foreach (var left in was.Where(p => !leads.Contains(p.Token) && now.All(a => a.Token != p.Token)))
        {
            yield return new($"{Person(left.Name, left.Token)} leaves the group {group}", null, null, [left.Token]);
        }
    }

    private static IEnumerable<TeamChangeLine> Cancelled(TeamSnapshot before, TeamSnapshot after)
    {
        var still = after.Meetings.Select(m => m.Id).ToHashSet();
        foreach (var meeting in before.Meetings.Where(m => !still.Contains(m.Id)))
        {
            var owner = meeting.TeamId is int team
                ? "the team " + before.Teams.GetValueOrDefault(team)?.Name
                : "the group " + before.Groups.GetValueOrDefault(meeting.GroupId!.Value)?.Name;
            var at = MeetingViews.LocalOf(meeting.StartsAt, meeting.Timezone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            yield return new($"Cancel the meeting of {owner} on {at} ({meeting.Timezone})", "planned", "cancelled", []);
        }
    }

    private static string Person(string name, int token) => string.Create(CultureInfo.InvariantCulture, $"{name} ({token})");

    private static string Side(int gender) => gender == AccessEngine.GenderGents ? "gents" : "ladies";

    private static string Position(string position) => position.Replace('_', ' ');
}
