using Npgsql;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>
/// The recent MCQs a class's current students have not all attempted, for Home's reminder (issue 329, HOME-R12, HOME-R13).
/// A quiz counts when it is live and was published from the start of the day <see cref="LookbackDays"/> days before today until now.
/// Current students are the roster's: an enrolment not removed, status A, of a member with a profile (a member enrolled twice counts once).
/// A student has attempted when <c>assessment.v_quiz_takings</c> has a row for them and the quiz (a submission or a response). Reads assessment only through <c>v_quizzes</c> and <c>v_quiz_takings</c>.
/// </summary>
internal static class PendingMcqs
{
    /// <summary>How far back Home's reminder looks for a published MCQ.</summary>
    internal const int LookbackDays = 7;

    /// <summary>The most MCQs one answer lists.</summary>
    internal const int MaxItems = 50;

    internal sealed record Row(int ClassId, string Code, int QuizId, string Name, int NotAttempted);

    /// <summary>Only MCQs with at least one student not attempted, newest published first, at most <see cref="MaxItems"/>. One query.</summary>
    public static async Task<List<Row>> RecentAsync(NpgsqlDataSource db, int[] ids, DateOnly today, DateTimeOffset now, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(ids);
        var from = new DateTimeOffset(today.AddDays(-LookbackDays).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        return await db.ListAsync(
            $"""
            with students as (
              select distinct cs.class_id, cs.token_no
              from classes.class_students cs
              join membership.v_members m on m.token = cs.token_no
              where cs.class_id = any({ids}) and cs.removed_at is null and cs.status = 'A')
            select c.id as "ClassId", c.code::text as "Code", q.quiz_id as "QuizId", coalesce(q.name::text, 'MCQ') as "Name", count(*)::int as "NotAttempted"
            from assessment.v_quizzes q
            join classes.classes c on c.id = q.class_id and c.status = 'A'
            join students s on s.class_id = q.class_id
            where q.deactivated_at is null and q.published_at >= {from} and q.published_at <= {now}
              and not exists (select 1 from assessment.v_quiz_takings t where t.quiz_id = q.quiz_id and t.token = s.token_no)
            group by c.id, c.code, q.quiz_id, q.name, q.published_at
            order by q.published_at desc, q.quiz_id desc
            limit {MaxItems}
            """,
            r => new Row(r.Int("ClassId"), r.Text("Code"), r.Int("QuizId"), r.Text("Name"), r.Int("NotAttempted")),
            ct);
    }
}
