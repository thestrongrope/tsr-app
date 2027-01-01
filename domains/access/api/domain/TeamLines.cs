using System.Globalization;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Domain;

/// <summary>The teams and groups this list of changes has opened: they get another number when it is made again, so their lines say none.</summary>
internal sealed record OpenedHere(HashSet<int> Teams, HashSet<int> Groups);

/// <summary>
/// What a change did, said by comparing the teams, groups and meetings before and after it, so that what follows from it is said too. A team or group is always said with its side
/// and number, as two may have one name. A line holds no number that the change itself generates and no time of writing: the same change on the same teams gives the same lines again.
/// </summary>
internal static class TeamLines
{
    public static IEnumerable<ChangeLine> Between(TeamSnapshot before, TeamSnapshot after, OpenedHere opened) =>
    [
        .. before.Teams.Keys.Union(after.Teams.Keys).Order().SelectMany(id => Team(before.Teams.GetValueOrDefault(id), after.Teams.GetValueOrDefault(id), opened)),
        .. before.Groups.Keys.Union(after.Groups.Keys).Order().SelectMany(id => Group(before.Groups.GetValueOrDefault(id), after.Groups.GetValueOrDefault(id), opened)),
        .. Cancelled(before, after, opened),
    ];

    private static IEnumerable<ChangeLine> Team(TeamView? was, TeamView? now, OpenedHere opened)
    {
        var name = now?.Name ?? was!.Name;
        if (was is null)
        {
            opened.Teams.Add(now!.Id);
        }

        // As it was: a rename or a change of side is said of the team the person knows.
        var known = was ?? now!;
        var label = TeamLabel(known.Id, known.Name, known.Gender, opened);
        if (was is null)
        {
            yield return new($"Open {label}", null, name, []);
        }
        else if (now is null)
        {
            yield return new($"Close {label}", null, null, []);
        }
        else
        {
            if (was.Name != now.Name)
            {
                yield return new($"Rename {label} to {now.Name}", was.Name, now.Name, []);
            }

            if (was.Gender != now.Gender)
            {
                yield return new($"Move {TeamLabel(now.Id, now.Name, was.Gender, opened)} from {Side(was.Gender)} to {Side(now.Gender)}", Side(was.Gender), Side(now.Gender), []);
            }

            if (was.Rhythm != now.Rhythm)
            {
                yield return Rhythm(label, was.Rhythm, now.Rhythm!);
            }
        }

        var current = now ?? was!;
        foreach (var line in Members(TeamLabel(current.Id, current.Name, current.Gender, opened), was?.Members ?? [], now?.Members ?? []))
        {
            yield return line;
        }
    }

    private static IEnumerable<ChangeLine> Members(string team, IReadOnlyList<TeamMemberView> was, IReadOnlyList<TeamMemberView> now)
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

    private static IEnumerable<ChangeLine> Group(GroupView? was, GroupView? now, OpenedHere opened)
    {
        var name = now?.Name ?? was!.Name;
        if (was is null)
        {
            opened.Groups.Add(now!.Id);
        }

        var known = was ?? now!;
        var label = GroupLabel(known.Id, known.Name, known.Gender, opened);
        var current = now ?? was!;
        var group = GroupLabel(current.Id, current.Name, current.Gender, opened);
        if (was is null)
        {
            yield return new($"Open {label}", null, name, []);
        }
        else if (now is null)
        {
            yield return new($"Close {label}", null, null, []);
        }
        else
        {
            if (was.Name != now.Name)
            {
                yield return new($"Rename {label} to {now.Name}", was.Name, now.Name, []);
            }

            if (was.Rhythm != now.Rhythm)
            {
                yield return Rhythm(label, was.Rhythm, now.Rhythm!);
            }
        }

        var (heldBefore, heldNow) = (was?.Teams ?? [], now?.Teams ?? []);
        foreach (var team in heldNow.Where(t => heldBefore.All(b => b.Id != t.Id)))
        {
            yield return new($"Put {TeamLabel(team.Id, team.Name, current.Gender, opened)} in {group}", null, team.Name, []);
        }

        foreach (var team in heldBefore.Where(t => heldNow.All(a => a.Id != t.Id)))
        {
            yield return new($"Take {TeamLabel(team.Id, team.Name, current.Gender, opened)} out of {group}", team.Name, null, []);
        }

        foreach (var line in People(group, was?.People ?? [], now?.People ?? []))
        {
            yield return line;
        }
    }

    // A change of lead is said as one; anybody else who comes to be in the group or no longer is, as joining or leaving it.
    private static IEnumerable<ChangeLine> People(string group, IReadOnlyList<GroupPerson> was, IReadOnlyList<GroupPerson> now)
    {
        var (oldLead, newLead) = (was.FirstOrDefault(p => p.Lead), now.FirstOrDefault(p => p.Lead));
        int[] leads = [];
        if (oldLead?.Token != newLead?.Token)
        {
            leads = [.. new[] { oldLead?.Token, newLead?.Token }.OfType<int>()];
            if (oldLead is not null)
            {
                var person = Person(oldLead.Name, oldLead.Token);
                yield return new($"{person} no longer leads {group}", person, null, [oldLead.Token]);
            }

            if (newLead is not null)
            {
                var person = Person(newLead.Name, newLead.Token);
                yield return new($"Make {person} lead of {group}", null, person, [newLead.Token]);
            }
        }

        foreach (var joined in now.Where(p => !leads.Contains(p.Token) && was.All(b => b.Token != p.Token)))
        {
            yield return new($"{Person(joined.Name, joined.Token)} joins {group}", null, null, [joined.Token]);
        }

        foreach (var left in was.Where(p => !leads.Contains(p.Token) && now.All(a => a.Token != p.Token)))
        {
            yield return new($"{Person(left.Name, left.Token)} leaves {group}", null, null, [left.Token]);
        }
    }

    private static IEnumerable<ChangeLine> Cancelled(TeamSnapshot before, TeamSnapshot after, OpenedHere opened)
    {
        var still = after.Meetings.Select(m => m.Id).ToHashSet();
        foreach (var meeting in before.Meetings.Where(m => !still.Contains(m.Id)))
        {
            var owner = meeting.TeamId is int team
                ? TeamLabel(team, before.Teams[team].Name, before.Teams[team].Gender, opened)
                : GroupLabel(meeting.GroupId!.Value, before.Groups[meeting.GroupId.Value].Name, before.Groups[meeting.GroupId.Value].Gender, opened);
            var at = MeetingViews.LocalOf(meeting.StartsAt, meeting.Timezone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            yield return new($"Cancel the meeting of {owner} on {at} ({meeting.Timezone})", "planned", "cancelled", []);
        }
    }

    private static ChangeLine Rhythm(string label, string? was, string now) =>
        new($"Set how often {label} should meet to {Words(now)} (was {(was is null ? "not set" : Words(was))})", was is null ? null : Words(was), Words(now), []);

    private static string Words(string value) => value.Replace('_', ' ');

    private static string TeamLabel(int id, string name, int gender, OpenedHere opened) => Label("team", id, name, gender, opened.Teams);

    private static string GroupLabel(int id, string name, int gender, OpenedHere opened) => Label("group", id, name, gender, opened.Groups);

    private static string Label(string kind, int id, string name, int gender, HashSet<int> opened) => opened.Contains(id)
        ? $"the {kind} {name} ({Side(gender)})"
        : string.Create(CultureInfo.InvariantCulture, $"the {kind} {name} ({Side(gender)}, no. {id})");

    private static string Person(string name, int token) => string.Create(CultureInfo.InvariantCulture, $"{name} ({token})");

    private static string Side(int gender) => gender == AccessEngine.GenderGents ? "gents" : "ladies";

    private static string Position(string position) => Words(position);
}
