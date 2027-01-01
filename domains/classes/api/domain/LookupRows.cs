using Npgsql;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>What the lookups read. Nothing here decides who may see a row: <see cref="LookupReach"/> does.</summary>
internal static class LookupRows
{
    public const int MaxPeople = 100_000;
    private const int MaxLinks = 500_000;
    private const int MaxClasses = 20_000;
    private const int MaxMcqs = 20_000;
    private const int MaxQuizzes = 5_000;

    // A phone of this many digits or more may be given by its last digits, without the country code.
    private const int PhoneTail = 8;

    internal sealed record Class(
        int Id, string Code, string Level, int? TeacherToken, string? Teacher, int? Gender, bool Active, string? City, string? Country, string? Address, int Students, string? ExtraStudents, bool Opens);

    /// <summary>What a super admin is told of a class besides <see cref="Class"/> (whose <c>Address</c> is the class's location).</summary>
    internal sealed record Details(int Id, string? StartedOn, int? LanguageId, string? Format, string? Address, string[] Tags);

    public static async Task<Dictionary<int, Details>> DetailsAsync(NpgsqlDataSource db, int[] classIds, CancellationToken ct) =>
        (await db.ListAsync(
            $"""
            select c.id as "Id", to_char(c.started_on, 'YYYY-MM-DD') as "StartedOn", c.language_id as "LanguageId", c.format::text as "Format", c.address::text as "Address",
                   array(select t.name::text from classes.class_tags ct join classes.tags t on t.id = ct.tag_id
                         where ct.class_id = c.id and ct.deleted_at is null and t.deleted_at is null order by t.name, t.id) as "Tags"
            from classes.classes c
            where c.id = any({classIds})
            limit {MaxClasses}
            """,
            row => new Details(
                row.Int("Id"), row.TextOrNull("StartedOn"), row.IntOrNull("LanguageId"), row.TextOrNull("Format"), Decoded(row.TextOrNull("Address")),
                [.. row.TextArray("Tags").Select(t => PhpText.HtmlDecode(t))]),
            ct)).ToDictionary(d => d.Id);

    /// <summary>One member number: the profile of its first account, as the cards read it. <paramref name="Gender"/> is PHP's (int) cast, which the teacher page goes by.</summary>
    internal sealed record Person(int Token, string Name, string? Email, string? Phone, string? City, string? Country, int Gender, bool Teaches);

    /// <summary>A member's enrolment in one class: whether a row of it is live, whether it is on the class's roster, and whether it is among the manage screen's removed students.</summary>
    internal sealed record Link(int Token, int ClassId, bool Current, bool OnRoster, bool Removed);

    /// <summary>Every class, active and closed, by code and id. <c>Opens</c>: the class screens open it (it has a level, a gender and a teacher, as ClassGuards asks).</summary>
    public static Task<List<Class>> ClassesAsync(NpgsqlDataSource db, CancellationToken ct) =>
        db.ListAsync(
            $"""
            select c.id as "Id", c.code::text as "Code", coalesce(l.name::text, '') as "Level", c.teacher as "TeacherToken", t.name::text as "Teacher", c.gender as "Gender", c.status = 'A' as "Active",
                   c.city::text as "City", c.country::text as "Country", c.location::text as "Address", c.extra_students::text as "ExtraStudents",
                   (select count(*)::int from classes.class_students cs where cs.class_id = c.id and cs.removed_at is null) as "Students",
                   l.id is not null and t.user_id is not null and exists (select 1 from platform.v_genders g where g.id = c.gender) as "Opens"
            from classes.classes c
            left join classes.class_levels l on l.id = c.class_level_id
            left join lateral (select m.user_id, m.name from membership.v_members m where m.token = c.teacher order by m.user_id limit 1) t on true
            where c.status in ('A', 'I')
            order by c.code::text collate "C", c.id
            limit {MaxClasses}
            """,
            row => new Class(
                row.Int("Id"), row.Text("Code"), row.Text("Level"), row.IntOrNull("TeacherToken"), Decoded(row.TextOrNull("Teacher")), row.IntOrNull("Gender"), row.Bool("Active"),
                Decoded(row.TextOrNull("City")), Decoded(row.TextOrNull("Country")), Decoded(row.TextOrNull("Address")), row.Int("Students"), row.TextOrNull("ExtraStudents"), row.Bool("Opens")),
            ct);

    /// <summary>
    /// The members that the name, number, email, phone, city, country and gender match, whoever may see them. Text is matched by strpos, never as a pattern. With <paramref name="classIds"/>, only who attends or teaches one of them.
    /// </summary>
    public static Task<List<Person>> PeopleAsync(NpgsqlDataSource db, PeopleAsk ask, int[]? classIds, CancellationToken ct)
    {
        var byClass = classIds is not null;
        int[] ids = classIds ?? [];
        return db.ListAsync(
            $"""
            with teaching as (select token from classes.teachers union select teacher from classes.classes),
            members as (
                select distinct on (u.token) u.token, u.email::text as email, m.name::text as name, m.gender::text as gender, m.mobile::text as mobile, m.city::text as city, m.country::text as country
                from identity.v_users u
                left join membership.v_members m on m.user_id = u.id
                where u.token > 0
                order by u.token, u.id)
            select p.token as "Token", p.name as "Name", p.email as "Email", p.mobile as "Phone", p.city as "City", p.country as "Country", p.gender as "Gender",
                   exists (select 1 from teaching t where t.token = p.token) as "Teaches"
            from members p
            where ({ask.Number}::int is null or p.token = {ask.Number})
              and ({ask.Name}::text is null or strpos(lower(p.name collate "default"), lower({ask.Name}::text)) > 0)
              and ({ask.Email}::text is null or lower(p.email collate "default") = lower({ask.Email}::text))
              and ({ask.Phone}::text is null
                   or case when length({ask.Phone}::text) >= {PhoneTail} then right(regexp_replace(p.mobile, '[^0-9]', '', 'g'), length({ask.Phone}::text)) = {ask.Phone}::text
                           else regexp_replace(p.mobile, '[^0-9]', '', 'g') = {ask.Phone}::text end)
              and ({ask.City}::text is null or strpos(lower(p.city collate "default"), lower({ask.City}::text)) > 0)
              and ({ask.Country}::text is null or strpos(lower(p.country collate "default"), lower({ask.Country}::text)) > 0)
              and ({ask.Gender}::int is null or p.gender = any(case when {ask.Gender}::int = 2 then array['2', 'Female'] else array['1', 'Male'] end))
              and (not {byClass}
                   or p.token in (select cs.token_no from classes.class_students cs where cs.class_id = any({ids}) and cs.removed_at is null)
                   or p.token in (select c.teacher from classes.classes c where c.id = any({ids})))
            limit {MaxPeople}
            """,
            row => new Person(
                row.Int("Token"), Decoded(row.TextOrNull("Name")) ?? string.Empty, Filled(row.TextOrNull("Email")), Filled(row.TextOrNull("Phone")), Decoded(row.TextOrNull("City")),
                Decoded(row.TextOrNull("Country")), (int)PhpValue.IntOfText(row.TextOrNull("Gender") ?? string.Empty), row.Bool("Teaches")),
            ct);
    }

    public static Task<List<Link>> LinksAsync(NpgsqlDataSource db, int[] tokens, CancellationToken ct) =>
        db.ListAsync(
            $"""
            select cs.token_no as "Token", cs.class_id as "ClassId", bool_or(cs.removed_at is null) as "Current", coalesce(bool_or(cs.removed_at is null and cs.status = 'A'), false) as "OnRoster",
                   (array_agg(cs.removed_at is not null and not (coalesce(cs.removed_reason, '') like any({ClassRoster.MoveReasons})) order by cs.id desc))[1] as "Removed"
            from classes.class_students cs
            where cs.token_no = any({tokens})
            group by cs.token_no, cs.class_id
            limit {MaxLinks}
            """,
            row => new Link(row.Int("Token"), row.Int("ClassId"), row.Bool("Current"), row.Bool("OnRoster"), row.Bool("Removed")),
            ct);

    internal sealed record Quiz(string? McqCode, string Name, string? Topic, DateTimeOffset? PublishedAt, DateTimeOffset? DeactivatedAt);

    /// <summary>
    /// The standard MCQs of the levels and languages of these classes, one for each code of a level and language. Where several rows share a code, the first of the sheet (the lowest sort order, which is the order of the ids ManageStandard goes by).
    /// </summary>
    public static Task<List<FoundMcq>> StandardMcqsAsync(NpgsqlDataSource db, int[] classIds, int[] reported, CancellationToken ct) =>
        db.ListAsync(
            $"""
            select distinct on (l.sort_order, m.level_id, m.language_id, m.code)
                   m.code::text as "Code", m.topic::text as "Topic", m.subject::text as "Subject", m.lesson::text as "Lesson", m.name::text as "Name", l.name::text as "Level", g.name::text as "Language"
            from classes.classes c
            join classes.class_levels l on l.id = c.class_level_id
            join assessment.v_standard_mcqs m on m.level_id = c.class_level_id and m.language_id = coalesce(c.language_id, 1)
            left join platform.v_languages g on g.id = m.language_id
            where c.id = any({classIds}) and (m.question_count > 0 or c.id = any({reported}))
            order by l.sort_order, m.level_id, m.language_id, m.code, m.sort_order nulls first
            limit {MaxMcqs}
            """,
            row => new FoundMcq(
                row.Text("Code"), row.Text("Topic"), row.Text("Subject"), row.Text("Lesson"), row.Text("Name"), row.Text("Level"), row.TextOrNull("Language"), Own: false, null, null, null),
            ct);

    /// <summary>A class's quizzes, deactivated ones too, newest first.</summary>
    public static Task<List<Quiz>> QuizzesAsync(NpgsqlDataSource db, int classId, CancellationToken ct) =>
        db.ListAsync(
            $"""
            select mcq_code::text as "McqCode", coalesce(name::text, '') as "Name", topic::text as "Topic", published_at as "PublishedAt", deactivated_at as "DeactivatedAt"
            from assessment.v_quizzes
            where class_id = {classId}
            order by quiz_id desc
            limit {MaxQuizzes}
            """,
            row => new Quiz(row.TextOrNull("McqCode"), row.Text("Name"), Filled(row.TextOrNull("Topic")), row.InstantOrNull("PublishedAt"), row.InstantOrNull("DeactivatedAt")),
            ct);

    private static string? Filled(string? value) => string.IsNullOrEmpty(value) ? null : value;

    private static string? Decoded(string? value) => Filled(value) is { } text ? PhpText.HtmlDecode(text) : null;
}
