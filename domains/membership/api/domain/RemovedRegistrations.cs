using System.Globalization;
using Npgsql;
using Tsr.Shared.Api;

namespace Tsr.Membership.Api.Domain;

// "Removed from a class" (issue 391), for the screen and the download. A person of one gender is listed when they have a removal (classes.v_removals), are in no active class (an enrolment that is not removed
// in a class with status 'A', as the waiting list reads it), have no Rejected form, have an account, and are not on the organisation's own email domain. A person with no email IS listed here, unlike on the
// waiting list. No registration form is needed. One entry per class (its latest removal, then the newest row); the class left is the latest of them, the others are the earlier classes.
// Registration details are the waiting list's own per-column values over all forms (the same subquery as WaitingRegistrations.cs: a literal cannot be composed), so a person on both lists reads the same.

internal static class RemovedRegistrations
{
    /// <summary>One class a person was removed from. <c>Days</c> is null when the joined date is not recorded or is after the leaving date.</summary>
    internal sealed record Entry(string? ClassCode, string? TeacherName, string? JoinedOn, string LeftOn, int? Days, string? Reason);

    internal sealed record Person(int Token, string Name, string? Email, string? Mobile, string? City, string? Country, string? Zip, string? RequestedClass, string? ResidenceLocation, string? PreferredLocation,
        string? WorkLocation, int? BirthYear, string? ClassLevel, string? ClassNumber, string? Profession, string? IslamicStudyYears, string? Interests, string? RegisteredOn, string? ClassCode, string? TeacherName,
        string? JoinedOn, string LeftOn, int? Days, string? Reason, IReadOnlyList<Entry> EarlierClasses);

    private sealed record Earlier(int Token, Entry Entry);

    internal static int? Days(string? joinedOn, string leftOn)
    {
        if (joinedOn is null)
        {
            return null;
        }

        var days = Day(leftOn).DayNumber - Day(joinedOn).DayNumber;
        return days < 0 ? null : days;
    }

    internal static string TimeText(int? days) => days switch
    {
        null => "Unknown",
        1 => "1 day",
        _ => days.Value.ToString(CultureInfo.InvariantCulture) + " days",
    };

    /// <summary>The removed people of one gender, the latest to leave first.</summary>
    public static async Task<Capped<Person>> LoadAsync(NpgsqlDataSource source, int gender, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        var people = CategoryDownload.Cap(await PeopleAsync(source, gender, ct));
        var earlier = (await EarlierAsync(source, [.. people.Items.Select(p => p.Token)], ct)).ToLookup(e => e.Token, e => e.Entry);
        return new Capped<Person>([.. people.Items.Select(p => p with { EarlierClasses = [.. earlier[p.Token]] })], people.Complete);
    }

    private static DateOnly Day(string text) => DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static Task<List<Person>> PeopleAsync(NpgsqlDataSource source, int gender, CancellationToken ct)
    {
        var stored = gender.ToString(CultureInfo.InvariantCulture);
        return source.ListAsync(
            $"""
                with entry as (
                    select distinct on (token_no, class_id) token_no, class_id, id, joined_on, removed_at, removed_reason
                    from classes.v_removals
                    order by token_no, class_id, removed_at desc, id desc
                ),
                last_left as (
                    select distinct on (token_no) token_no, class_id, id, joined_on, removed_at, removed_reason
                    from entry
                    order by token_no, removed_at desc, id desc
                ),
                person as (
                    select distinct on (u.token) u.token, u.email, p.name, p.mobile, p.city, p.country, p.zip
                    from identity.v_users u
                    join membership.member_profiles p on p.user_id = u.id
                    where u.token in (select token_no from last_left)
                      and p.gender::text = {stored}
                      and (u.email is null or u.email not ilike '%@thestrongrope.com')
                    order by u.token, u.id
                ),
                forms as materialized (
                    select token, max(for_classid) as for_classid, max(created_at) as created_at,
                           -- a text column's greatest value as MariaDB's MAX gives it: compared without case, accents or trailing spaces, the first row among equals
                           (array_agg(residence_location::text order by rtrim(residence_location::text) collate "geo_ci_ai" desc nulls last, id))[1] as residence_location, (array_agg(work_location::text order by rtrim(work_location::text) collate "geo_ci_ai" desc nulls last, id))[1] as work_location, (array_agg(preferred_location::text order by rtrim(preferred_location::text) collate "geo_ci_ai" desc nulls last, id))[1] as preferred_location,
                           (array_agg(class_level::text order by rtrim(class_level::text) collate "geo_ci_ai" desc nulls last, id))[1] as class_level, (array_agg(class_number::text order by rtrim(class_number::text) collate "geo_ci_ai" desc nulls last, id))[1] as class_number, max(birth_year) as birth_year,
                           (array_agg(profession::text order by rtrim(profession::text) collate "geo_ci_ai" desc nulls last, id))[1] as profession, max(islamic_study_years) as islamic_study_years, (array_agg(interests::text order by rtrim(interests::text) collate "geo_ci_ai" desc nulls last, id))[1] as interests
                    from membership.class_registrations
                    where token in (select token_no from last_left)
                    group by token
                )
                select n.token as "Token", n.name::text as "Name", n.email::text as "Email", n.mobile::text as "Mobile", n.city::text as "City", n.country::text as "Country", n.zip::text as "Zip",
                       f.code::text as "ForClass", r.residence_location as "Residence", r.preferred_location as "Preferred", r.work_location as "Work", r.class_level as "ClassLevel", r.class_number as "ClassNumber",
                       r.profession as "Profession", r.birth_year as "BirthYear", r.islamic_study_years as "IslamicYears", r.interests as "Interests", to_char(r.created_at at time zone 'UTC', 'YYYY-MM-DD') as "RegisteredOn",
                       c.code::text as "ClassCode", t.name::text as "TeacherName", to_char(l.joined_on, 'YYYY-MM-DD') as "JoinedOn", to_char(l.removed_at at time zone 'UTC', 'YYYY-MM-DD') as "LeftOn",
                       l.removed_reason::text as "Reason"
                from person n
                join last_left l on l.token_no = n.token
                left join classes.v_classes c on c.id = l.class_id
                left join lateral (select m.name from membership.v_members m where m.token = c.teacher order by m.user_id limit 1) t on true
                left join forms r on r.token = n.token
                left join classes.v_classes f on f.id = r.for_classid and f.status = 'A'
                where not exists (select 1 from membership.class_registrations x where x.token = n.token and x.status = 'Rejected')
                  and not exists (
                      select 1 from classes.v_enrolments cs join classes.v_classes a on a.id = cs.class_id
                      where a.status = 'A' and cs.removed_at is null and cs.token_no = n.token)
                order by l.removed_at desc, l.id desc
                limit {CategoryDownload.MaxPeople + 1}
                """,
            ReadPerson,
            ct);
    }

    /// <summary>Every class before the one left, for the people listed: bounded by their number and the classes there are.</summary>
    private static Task<List<Earlier>> EarlierAsync(NpgsqlDataSource source, int[] tokens, CancellationToken ct) =>
        source.ListAsync(
            $"""
                with entry as (
                    select distinct on (token_no, class_id) token_no, class_id, id, joined_on, removed_at, removed_reason
                    from classes.v_removals
                    where token_no = any({tokens})
                    order by token_no, class_id, removed_at desc, id desc
                ),
                numbered as (
                    select token_no, class_id, id, joined_on, removed_at, removed_reason, row_number() over (partition by token_no order by removed_at desc, id desc) as place
                    from entry
                )
                select e.token_no as "Token", c.code::text as "ClassCode", t.name::text as "TeacherName", to_char(e.joined_on, 'YYYY-MM-DD') as "JoinedOn", to_char(e.removed_at at time zone 'UTC', 'YYYY-MM-DD') as "LeftOn",
                       e.removed_reason::text as "Reason"
                from numbered e
                left join classes.v_classes c on c.id = e.class_id
                left join lateral (select m.name from membership.v_members m where m.token = c.teacher order by m.user_id limit 1) t on true
                where e.place > 1
                order by e.token_no, e.place
                """,
            row => new Earlier(row.Int("Token"), ReadEntry(row)),
            ct);

    private static Entry ReadEntry(DbRow row)
    {
        var joined = row.TextOrNull("JoinedOn");
        var left = row.Text("LeftOn");
        return new Entry(row.TextOrNull("ClassCode"), row.TextOrNull("TeacherName"), joined, left, Days(joined, left), row.TextOrNull("Reason"));
    }

    private static Person ReadPerson(DbRow row)
    {
        var entry = ReadEntry(row);
        return new Person(
            row.Int("Token"), row.TextOrNull("Name") ?? string.Empty, Short(row, "Email"), Short(row, "Mobile"), Short(row, "City"), Short(row, "Country"), Short(row, "Zip"), Short(row, "ForClass"),
            Free(row, "Residence"), Free(row, "Preferred"), Free(row, "Work"), row.IntOrNull("BirthYear"), Short(row, "ClassLevel"), Short(row, "ClassNumber"), Free(row, "Profession"),
            row.IntOrNull("IslamicYears")?.ToString(CultureInfo.InvariantCulture), Free(row, "Interests"), row.TextOrNull("RegisteredOn"),
            entry.ClassCode, entry.TeacherName, entry.JoinedOn, entry.LeftOn, entry.Days, entry.Reason, []);
    }

    private static string? Short(DbRow row, string column) => WaitingRegistrations.Short(row.TextOrNull(column));

    private static string? Free(DbRow row, string column) => WaitingRegistrations.Free(row.TextOrNull(column));
}
