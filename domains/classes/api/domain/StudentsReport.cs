using System.Globalization;
using Microsoft.AspNetCore.Http;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

// The student performance report as data, for the screen (GET /reports/students?gender&from&to, days YYYY-MM-DD, default the last 30 days) and the download (its /download) -> {gender, from, to, levels, classes[{class, level}], students[{token, name, level, class, sessions, attendance, totalMcqs, mcqAttempted, mcqPerformance,
// recitation, recitationAvg, tsrScore, classId, recitationOpens}]}: every student of every class the caller reaches who has an attendance mark in the range, best score first. Level, class and search narrow it in the app.
// One student's rows in one class (GET /reports/students/{token}/rows) are here too, each row query under the count it opens (FIG-R1); recitationOpens is true when the figure is above 0 and every mark behind it is in a class in reach.
// PHP: routes/reports.php api_require_students_report (:508), mis.php studentPerformanceReport (:1354), studentPerformance (:1213), withRecitation, quranrecitation.php getLeaderboardData (:17).
// Queries: the class ids of the scope, the level order, the students with their attendance and quiz figures (PHP: five derived tables), the recitation leaderboard, the class ids of the whole reach and the students whose marks all lie in it: 6.
// Copied: only students with an attendance mark of a held session in the range are listed (a student of a class with none is dropped), one row per enrolment not removed (a student in two classes is listed twice, each with that class's figures);
// only live standard MCQs count (issue 371: `mcq_code` set, not deactivated; PHP counted every quiz), by their publish time as a time (one published after midnight of the `to` day is not in the range); the figures are decimals at four places and the score their mean at eight; percentages are whole numbers, half away from zero.
// THE RECITATION is PHP's global leaderboard, not the class's own marks: every attendance mark of the range (held or not, any class, any gender) is summed per token and ranked, THEN limited to enrolments with status 'A' (not removed_at) in an
// active class, to the members whose own gender is the asked one (the stored text), and, for a caller whose reach is assigned classes only, to those classes; only the first 1000 such rows (by rank) count, so a student ranked after them has recitation 0
// (a student with two enrolments takes two rows). Ties at the cut are decided by token here (PHP: by the database). Deviation: at most 20000 student rows (PHP has none).

internal static class StudentsReport
{
    private const int DefaultDays = 30;

    // A student's whole time with TSR (issue 434). PHP allows a year.
    private const int MostYears = 10;

    private const int LeaderboardRows = 1000;
    public const int MaxStudents = 20000;
    private const int MostAccounts = 20;

    internal sealed record Student(
        string Token, string Name, string Level, string Class, int Sessions, int Attendance, int TotalMcqs, int McqAttempted, int McqPerformance, int Recitation, PhpFloat RecitationAvg, int TsrScore, int ClassId, bool RecitationOpens);

    internal sealed record Loaded(int Gender, string From, string To, IReadOnlyList<Student> Students);

    internal sealed record StudentRow(
        long Token, string? Name, string Level, int ClassId, string Class, int Sessions, long Present, int Quizzes, long Questions, int Responded, long Correct, bool Matches);

    internal sealed record Member(string Name, string Class, string Level);

    /// <summary>One student of one class, as the reader may see them: the reach, the gender asked and the period, with the student's marks already read.</summary>
    internal sealed record RowsAsk(Reach Reach, int Gender, DateRange Range, int Token, int ClassId, Member Member, List<Mark> Marks);

    /// <summary>The rows behind one student's figures, and the recitation total of the report.</summary>
    internal sealed record Rows(StudentRows.Answer Answer, int Recitation);

    internal sealed record Mark(DateOnly Day, short Present, int Recitation);

    // Which roster rows are read: those with a mark (the report), or all of them, saying which the name matches (a connected AI app).
    private sealed record Roster(int[] Ids, DateRange Range, string? Name, bool Unmarked);

    /// <summary>The report's period: the days asked for, else the last 30, at most ten years.</summary>
    public static (DateRange? Range, string? Invalid) PeriodOf(string? from, string? to, DateOnly today) => ReportDates.Check(from, to, today, DefaultDays, MostYears);

    /// <summary>
    /// The report's rows for these classes with the students of no mark kept (sessions 0), each saying whether <paramref name="name"/> (null: every one) is part of one of the names of its member number,
    /// whatever the case; no pattern is read from it.
    /// </summary>
    public static Task<List<StudentRow>> RosterAsync(NpgsqlDataSource db, int[] ids, DateRange range, string? name, CancellationToken ct) =>
        StudentsAsync(db, new Roster(ids, range, name, Unmarked: true), ct);

    public static async Task<(Loaded? Report, IResult? Refusal)> OpenAsync(HttpContext context, NpgsqlDataSource db, Permissions permissions, Caller caller, DateOnly today, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        var (scope, refusal) = await ReportScope.OpenAsync(context, permissions, caller, ct);
        if (refusal is not null)
        {
            return (null, refusal);
        }

        var (range, invalid) = PeriodOf(ReportMonths.Param(context, "from"), ReportMonths.Param(context, "to"), today);
        if (invalid is not null)
        {
            return (null, Problem.Detail(StatusCodes.Status422UnprocessableEntity, invalid));
        }

        var ids = await scope!.ClassIdsAsync(db, 0, ct);
        var rows = await StudentsAsync(db, new Roster(ids, range!, Name: null, Unmarked: false), ct);
        var reach = await permissions.ReachAsync(caller, "reports:read", ct);
        if (rows.Count == 0)
        {
            return (new Loaded(scope.Gender, range!.From, range.To, []), null);
        }

        var recited = await RecitationAsync(db, scope.Gender, reach.AssignedOnlyIds, range!, ct);
        var history = await ReportScope.Of(reach, 0).ClassIdsAsync(db, 0, ct);
        var open = await QuranLeaderboard.AllInReachAsync(db, [.. rows.Select(r => (int)r.Token).Distinct()], range!, history, ct);
        return (new Loaded(scope.Gender, range!.From, range.To, Rank(rows, recited, open)), null);
    }

    /// <summary>GET /reports/students/{token}/rows: the report's guard (401 is the slice's, then 403), the class and the dates (422), then the student on that class's roster (404 whether missing or out of reach).</summary>
    public static async Task<(StudentRows.Answer? Rows, IResult? Refusal)> OpenRowsAsync(
        HttpContext context, NpgsqlDataSource db, Permissions permissions, Caller caller, int token, DateOnly today, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        var (scope, refusal) = await ReportScope.OpenAsync(context, permissions, caller, ct);
        if (refusal is not null)
        {
            return (null, refusal);
        }

        var classId = ClassGuards.QueryInt(context, "class_id", 0);
        if (classId <= 0)
        {
            return (null, StudentRows.Invalid(StudentRows.NoClass));
        }

        var (range, invalid) = PeriodOf(ReportMonths.Param(context, "from"), ReportMonths.Param(context, "to"), today);
        if (invalid is not null)
        {
            return (null, StudentRows.Invalid(invalid));
        }

        var ids = await scope!.ClassIdsAsync(db, classId, ct);
        var member = token <= 0 || ids.Length == 0 ? null : await MemberAsync(db, ids[0], token, ct);
        if (member is null)
        {
            return (null, StudentRows.Missing());
        }

        var marks = await MarksAsync(db, ids[0], token, range!, ct);
        if (marks.Count == 0)
        {
            // The report lists only students with an attendance mark in the period.
            return (null, StudentRows.Missing());
        }

        var reach = await permissions.ReachAsync(caller, "reports:read", ct);
        var rows = await RowsAsync(db, new RowsAsk(reach, scope.Gender, range!, token, ids[0], member, marks), ct);
        return rows is null ? (null, StudentRows.Invalid(StudentRows.TooMany)) : (rows.Answer, null);
    }

    /// <summary>What the page of one student shows, and the recitation total; null when a list is too long to show (<see cref="StudentRows.MaxRows"/>).</summary>
    public static async Task<Rows?> RowsAsync(NpgsqlDataSource db, RowsAsk ask, CancellationToken ct)
    {
        var (reach, gender, range, token, classId, member, marks) = ask;
        var mcqs = await McqRowsAsync(db, classId, token, range, ct);
        var total = (await RecitationAsync(db, gender, reach.AssignedOnlyIds, range, ct)).GetValueOrDefault(token);
        var recited = total == 0 ? [] : await QuranLeaderboard.MarksAsync(db, token, range, StudentRows.MaxRows + 1, ct);
        if (marks.Count > StudentRows.MaxRows || mcqs.Count > StudentRows.MaxRows || recited.Count > StudentRows.MaxRows)
        {
            return null;
        }

        var history = await ReportScope.Of(reach, 0).ClassIdsAsync(db, 0, ct);
        IReadOnlyList<StudentRows.Recited>? opened = recited.Count > 0 && StudentRows.AllInReach(recited.Select(m => m.ClassId), history)
            ? [.. recited.Select(m => new StudentRows.Recited(StudentRows.Day(m.Day), m.Class ?? string.Empty, m.Recitation))]
            : null;
        var answer = new StudentRows.Answer(
            token.ToString(CultureInfo.InvariantCulture), member.Name, classId, member.Class, member.Level, range.From, range.To, range.From, Summarise(marks, mcqs),
            [.. marks.Select(m => new StudentRows.Session(StudentRows.Day(m.Day), m.Present == 1, m.Recitation))], mcqs, opened, null);
        return new Rows(answer, (int)total);
    }

    // The report's own arithmetic over the rows themselves.
    private static StudentRows.Summary Summarise(List<Mark> marks, List<StudentRows.Mcq> mcqs)
    {
        var present = marks.Sum(m => m.Present);
        var answered = mcqs.Count(q => q.Answered);
        var correct = mcqs.Sum(q => q.Correct);
        var questions = mcqs.Sum(q => q.Questions);
        var f = StudentRules.Of(new StudentRules.Sums(marks.Count, present, mcqs.Count, questions, answered, correct));
        return new StudentRows.Summary(marks.Count, present, f.Attendance, mcqs.Count, answered, f.Attempted, correct, questions, f.QuizPercent);
    }

    // The roster rows the report would list the student from: one per account that holds the number.
    public static async Task<Member?> MemberAsync(NpgsqlDataSource db, int classId, int token, CancellationToken ct)
    {
        var rows = await db.ListAsync(
            $"""
            select u.name::text as "Name", c.code::text as "Class", cl.name::text as "Level"
            from classes.class_students cs
            join classes.classes c on c.id = cs.class_id
            join classes.class_levels cl on cl.id = c.class_level_id
            join membership.v_members u on u.token = cs.token_no
            where c.id = {classId} and c.status = 'A' and cs.removed_at is null and cs.token_no = {token}
            order by u.user_id
            limit {MostAccounts}
            """,
            r => new Member(r.TextOrNull("Name") ?? string.Empty, r.Text("Class"), r.Text("Level")),
            ct);
        return rows.Count == 0 ? null : rows[0] with { Name = StudentRows.NameOf(rows.Select(m => m.Name)) };
    }

    private static List<Student> Rank(List<StudentRow> rows, Dictionary<long, long> recited, HashSet<int> open)
    {
        var scored = rows.Select(r =>
        {
            var f = StudentRules.Of(new StudentRules.Sums(r.Sessions, r.Present, r.Quizzes, r.Questions, r.Responded, r.Correct));
            var total = recited.GetValueOrDefault(r.Token);
            var student = new Student(
                r.Token.ToString(CultureInfo.InvariantCulture), r.Name ?? string.Empty, r.Level, r.Class, r.Sessions, f.Attendance, r.Quizzes, f.Attempted, f.QuizPercent, (int)total,
                StudentRules.AverageRecitation(total, r.Sessions), f.Performance, r.ClassId, total > 0 && open.Contains((int)r.Token));
            return (Student: student, f.PerformanceExact);
        });
        return [.. scored.OrderByDescending(s => s.PerformanceExact).ThenBy(s => s.Student.Class, StringComparer.Ordinal).ThenBy(s => s.Student.Token, StringComparer.Ordinal).Select(s => s.Student)];
    }

    // PHP ClassesModel::getLevels (array_flip of the names in order): the levels' names by sort order.
    public static async Task<List<string>> LevelNamesAsync(NpgsqlDataSource db, CancellationToken ct) =>
        await db.ListAsync($"""select name::text as "Name" from classes.class_levels order by sort_order, id limit 1000""", r => r.Text("Name"), ct);

    // PHP studentPerformance: the roster (not removed) of the classes in reach joined to the attendance of the held sessions in the range (inner join: no mark, no row) and to the class's quizzes and the student's answers.
    private static async Task<List<StudentRow>> StudentsAsync(NpgsqlDataSource db, Roster roster, CancellationToken ct)
    {
        var (ids, range, name, unmarked) = roster;
        var from = range.FromDay;
        var to = range.ToDay;
        var fromTime = new DateTimeOffset(range.FromDay.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        var toTime = new DateTimeOffset(range.ToDay.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        return await db.ListAsync(
            $"""
                with att as (
                    select s.class_id, ca.token, count(ca.id)::int as sessions, coalesce(sum(ca.present), 0)::bigint as present
                    from classes.class_sessions s
                    join classes.class_attendance ca on ca.session_id = s.id
                    where s.class_id = any({ids}) and s.conducted = 1 and s.conducted_on >= {from} and s.conducted_on <= {to}
                    group by s.class_id, ca.token),
                qc as (
                    select q.class_id, count(*)::int as quizzes, coalesce(sum(q.max_marks), 0)::bigint as questions
                    from assessment.v_quizzes q
                    where q.class_id = any({ids}) and q.published_at >= {fromTime} and q.published_at <= {toTime} and q.mcq_code is not null and q.deactivated_at is null
                    group by q.class_id),
                qr as (
                    select r.class_id, r.token, count(*)::int as responded, coalesce(sum(r.correct), 0)::bigint as correct
                    from assessment.v_quiz_results r
                    where r.class_id = any({ids}) and r.published_at >= {fromTime} and r.published_at <= {toTime} and r.mcq_code is not null and r.deactivated_at is null
                    group by r.class_id, r.token)
                select u.token::bigint as "Token", u.name::text as "Name", cl.name::text as "Level", c.id as "ClassId", c.code::text as "Class", coalesce(att.sessions, 0) as "Sessions", coalesce(att.present, 0)::bigint as "Present",
                       coalesce(qc.quizzes, 0) as "Quizzes", coalesce(qc.questions, 0)::bigint as "Questions", coalesce(qr.responded, 0) as "Responded", coalesce(qr.correct, 0)::bigint as "Correct",
                       ({name}::text is null or exists (select 1 from membership.v_members n where n.token = cs.token_no and strpos(lower(n.name::text), lower({name}::text)) > 0)) as "Matches"
                from classes.class_students cs
                join classes.classes c on c.id = cs.class_id
                join classes.class_levels cl on cl.id = c.class_level_id
                join membership.v_members u on u.token = cs.token_no
                left join att on att.class_id = c.id and att.token = cs.token_no
                left join qc on qc.class_id = c.id
                left join qr on qr.class_id = c.id and qr.token = cs.token_no
                where c.id = any({ids}) and c.status = 'A' and cs.removed_at is null and (att.class_id is not null or {unmarked})
                order by c.id, u.token
                limit {MaxStudents}
                """,
            r => new StudentRow(
                r.Long("Token"), r.TextOrNull("Name"), r.Text("Level"), r.Int("ClassId"), r.Text("Class"), r.Int("Sessions"), r.Long("Present"), r.Int("Quizzes"), r.Long("Questions"), r.Int("Responded"), r.Long("Correct"), r.Bool("Matches")),
            ct);
    }

    // The rows of att above: one per attendance mark of a held session in the range, deleted sessions included.
    public static Task<List<Mark>> MarksAsync(NpgsqlDataSource db, int classId, int token, DateRange range, CancellationToken ct)
    {
        var from = range.FromDay;
        var to = range.ToDay;
        return db.ListAsync(
            $"""
            select s.conducted_on as "Day", ca.present as "Present", ca.recitation as "Recitation"
            from classes.class_sessions s
            join classes.class_attendance ca on ca.session_id = s.id
            where s.class_id = {classId} and ca.token = {token} and s.conducted = 1 and s.conducted_on >= {from} and s.conducted_on <= {to}
            order by s.conducted_on desc, s.id desc, ca.id desc
            limit {StudentRows.MaxRows + 1}
            """,
            r => new Mark(r.Date("Day"), r.Short("Present"), r.Int("Recitation")),
            ct);
    }

    // The rows of qc and qr above: the class's live standard MCQs of the range, with the student's result when there is one.
    private static Task<List<StudentRows.Mcq>> McqRowsAsync(NpgsqlDataSource db, int classId, int token, DateRange range, CancellationToken ct)
    {
        var fromTime = new DateTimeOffset(range.FromDay.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        var toTime = new DateTimeOffset(range.ToDay.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        return db.ListAsync(
            $"""
            select q.quiz_id as "QuizId", q.name::text as "Name", q.topic::text as "Topic", (q.published_at at time zone 'UTC')::date as "PublishedOn",
                   r.quiz_id is not null as "Answered", coalesce(r.correct, 0)::int as "Correct", q.max_marks::int as "Questions"
            from assessment.v_quizzes q
            left join assessment.v_quiz_results r on r.quiz_id = q.quiz_id and r.class_id = q.class_id and r.token = {token}
            where q.class_id = {classId} and q.published_at >= {fromTime} and q.published_at <= {toTime} and q.mcq_code is not null and q.deactivated_at is null
            order by q.published_at desc, q.quiz_id desc
            limit {StudentRows.MaxRows + 1}
            """,
            r => new StudentRows.Mcq(
                r.Int("QuizId"), r.TextOrNull("Name") ?? string.Empty, r.TextOrNull("Topic") ?? string.Empty, StudentRows.Day(r.Date("PublishedOn")), r.Bool("Answered"), r.Int("Correct"), r.Int("Questions")),
            ct);
    }

    // PHP getLeaderboardData(1000, 0, from, to, level 0, gender, minimum 0): the shared leaderboard query (domain/QuranLeaderboard.cs) with no level, minimum 0 and the first 1000 rows.
    private static async Task<Dictionary<long, long>> RecitationAsync(NpgsqlDataSource db, int gender, IReadOnlyList<int>? assigned, DateRange range, CancellationToken ct)
    {
        var rows = await QuranLeaderboard.RankedAsync(db, gender, assigned, range, 0, 0, LeaderboardRows, ct);
        return rows.GroupBy(r => r.Token).ToDictionary(g => g.Key, g => g.Last().Total);
    }
}
