namespace Tsr.Access.Api.Domain;

/// <summary>
/// What is known of a caller and one meeting. <paramref name="Position"/> is their present position in the meeting's team; <paramref name="GroupOpen"/> that its group is not closed; <paramref name="InGroup"/> that they are among the present people of its group;
/// <paramref name="LeadsMeeting"/> that they are named to lead this one; <paramref name="Row"/> what is written about them on it (by_team, by_hand, uninvited, taken_off), if anything.
/// </summary>
internal sealed record MeetingFacts(string Status, bool OfTeam, string? Position, bool GroupOpen, bool InGroup, bool LeadsGroup, bool LeadsMeeting, string? Row);

/// <summary>What the caller may do with it: see it; they are invited; change it and its people; record or cancel it.</summary>
internal sealed record MeetingRight(bool Sees, bool Invited, bool Changes, bool Records);

/// <summary>The one rule of who may see and do what with a meeting (issue 200, TEAM R27, R38, R54), with no database. <see cref="MeetingStore"/> gathers the facts inside the caller's transaction.</summary>
internal static class MeetingRights
{
    public const string Planned = "planned";
    public const string ByHand = "by_hand";
    public const string TakenOff = "taken_off";

    public static MeetingRight Of(MeetingFacts facts)
    {
        var present = facts.OfTeam ? facts.Position is not null : facts.InGroup;
        var invited = Invited(facts, present);
        var runsTeam = facts.OfTeam && facts.Position is "coordinator" or "data_administrator";
        var changes = runsTeam || (!facts.OfTeam && facts.LeadsGroup);
        // Recorded once, only somebody still of the group corrects it.
        var leads = facts.GroupOpen && facts.LeadsMeeting && invited && (facts.Status == Planned || facts.InGroup);
        var records = changes || leads;
        return new MeetingRight(present || invited || records, invited, changes, records);
    }

    // A planned meeting follows the team or group, with the hand changes; one held or cancelled is what was written down then.
    private static bool Invited(MeetingFacts facts, bool present)
    {
        if (facts.Status != Planned)
        {
            return facts.Row is not null && facts.Row != TakenOff;
        }

        return facts.Row == ByHand || (present && facts.Row != TakenOff);
    }
}
