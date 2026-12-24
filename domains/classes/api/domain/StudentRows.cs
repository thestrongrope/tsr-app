using System.Globalization;
using Microsoft.AspNetCore.Http;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>
/// The answer of the two "one student's rows" routes (GET /reports/students/{token}/rows and GET /reports/student-matrix/{token}/rows): the rows behind one student's figures in one class over a range of days.
/// The queries are beside the counts they open (StudentsReport, QuranLeaderboard, StudentMatrix). <c>Recited</c> is the performance route's, <c>Taught</c> the matrix route's; each is null on the other route, when a counted row is in a class
/// whose session history the caller may not open, and when there is no row, so that an empty list does not tell the two apart. <c>Attendance</c>, <c>McqAttempted</c> and <c>McqScore</c> follow the report they come from: the matrix is null when there is nothing to divide by, the performance report 0.
/// </summary>
internal static class StudentRows
{
    /// <summary>One student and one class: a list longer than this is refused, never cut.</summary>
    public const int MaxRows = 1000;

    public const string TooMany = "There are more than 1000 rows. Choose a shorter period";
    public const string NoStudent = "No record of this student in this class for these dates";
    public const string NoClass = "class_id must be a class";

    internal sealed record Summary(int Sessions, int Present, int? Attendance, int Mcqs, int McqsAnswered, int? McqAttempted, int Correct, int Questions, int? McqScore);

    internal sealed record Session(string Date, bool Present, int Recitation);

    internal sealed record Mcq(int QuizId, string Name, string Topic, string PublishedOn, bool Answered, int Correct, int Questions);

    internal sealed record Recited(string Date, string Class, int Recitation);

    internal sealed record Taught(string Date, string Class, bool Held, string? Reason);

    internal sealed record Answer(
        string Token, string Name, int ClassId, string Class, string Level, string From, string To, string CountedFrom, Summary Summary,
        IReadOnlyList<Session> Sessions, IReadOnlyList<Mcq> Mcqs, IReadOnlyList<Recited>? Recited, IReadOnlyList<Taught>? Taught);

    public static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static IResult Invalid(string detail) => Problem.Detail(StatusCodes.Status422UnprocessableEntity, detail);

    public static IResult Missing() => Problem.Detail(StatusCodes.Status404NotFound, NoStudent);

    /// <summary>A member number two accounts hold is listed by the reports under both names, so the page names both.</summary>
    public static string NameOf(IEnumerable<string?> names) => string.Join(", ", names.Where(n => !string.IsNullOrEmpty(n)).Distinct());

    /// <summary>Whether every class of the rows is among the classes in reach; a row of no class is not.</summary>
    public static bool AllInReach(IEnumerable<int?> classIds, int[] reach)
    {
        ArgumentNullException.ThrowIfNull(classIds);
        var held = reach.ToHashSet();
        return classIds.All(id => id is not null && held.Contains(id.Value));
    }
}
