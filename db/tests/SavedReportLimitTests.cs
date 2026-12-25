using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NUnit.Framework;
using Tsr.Reporting.Api.Domain;

namespace Tsr.Db.Tests;

/// <summary>The limits of a saved report, the rows behind a figure and the refusals, over HTTP on the seed of <see cref="SavedReportTests"/>.</summary>
public sealed partial class SavedReportTests
{
    private const string TooLarge = "This report is too large to show. Choose a level or search for a class.";

    private static MembershipTestKit KitWith(ReportLimits limits) => new(services => services.AddSingleton(limits));

    private static async Task AssertTooLargeAsync(MembershipTestKit limited, string url)
    {
        var reply = await limited.SendAsync(Super, HttpMethod.Get, url);

        Assert.That((reply.Status, reply.Detail), Is.EqualTo((HttpStatusCode.UnprocessableEntity, TooLarge)), url + " " + reply.Body);
        Assert.That(reply.Body, Does.Not.Contain("rows"));
    }

    [TestCase(Route)]
    [TestCase(Route + "/rows/98501?figure=expected")]
    [TestCase(Route + "/download?format=xlsx")]
    public async Task TC_REP_R11_02_a_run_out_of_time_gives_the_message_and_no_figures(string url)
    {
        using var limited = KitWith(ReportLimits.Default with { Time = TimeSpan.Zero });

        await AssertTooLargeAsync(limited, url);
        Assert.That(await MembershipTestKit.CountAsync("platform.report_runs"), Is.Zero);
    }

    [Test]
    public async Task More_rows_than_the_screen_or_the_file_takes_gives_no_figures()
    {
        using var screen = KitWith(ReportLimits.Default with { ScreenRows = 1 });
        using var file = KitWith(ReportLimits.Default with { FileRows = 6 });

        await AssertTooLargeAsync(screen, Route);
        await AssertTooLargeAsync(screen, Route + "/rows/98501?figure=expected");
        // Six classes fit; their MCQs beside them in the Excel file do not.
        await AssertTooLargeAsync(file, Route + "/download?format=xlsx");
        Assert.That((await file.SendAsync(Super, HttpMethod.Get, Route)).Status, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task A_query_that_runs_into_its_timeout_gives_the_message()
    {
        await using var blocker = new NpgsqlConnection(TestDatabase.OwnerConnection);
        await blocker.OpenAsync();
        await using var transaction = await blocker.BeginTransactionAsync();
        await using (var hold = new NpgsqlCommand("lock table assessment.standard_mcqs in access exclusive mode", blocker, transaction))
        {
            await hold.ExecuteNonQueryAsync();
        }

        await AssertTooLargeAsync(kit, Route);
    }

    [TestCase("expected", "Miqdad two,Miqdad one")]
    [TestCase("conducted", "Miqdad one")]
    [TestCase("pending", "Miqdad two")]
    [TestCase("skipped", "")]
    [TestCase("adherence", "Miqdad two,Miqdad one")]
    public async Task The_rows_behind_a_figure_are_the_MCQs_it_counts(string figure, string names)
    {
        var detail = await GetAsync(Super, Route + "/rows/98501?figure=" + figure);

        Assert.That(Cell(detail["title"]), Is.EqualTo("\"T9-G-1\""));
        Assert.That(string.Join(',', detail["rows"]!.AsArray().Select(r => r!["cells"]![3]!.GetValue<string>())), Is.EqualTo(names));
    }

    [TestCase("/rows/98504?figure=expected", HttpStatusCode.NotFound, "Class not found")]
    [TestCase("/rows/98508?figure=expected", HttpStatusCode.NotFound, "Class not found")]
    [TestCase("/rows/abc?figure=expected", HttpStatusCode.NotFound, "Class not found")]
    [TestCase("/rows/98501?figure=teacher", HttpStatusCode.UnprocessableEntity, "Unknown figure")]
    [TestCase("/rows/98501", HttpStatusCode.UnprocessableEntity, "Unknown figure")]
    [TestCase("/download?format=csv", HttpStatusCode.UnprocessableEntity, "format must be xlsx or pdf")]
    public async Task A_row_or_figure_that_is_not_in_the_readers_report_is_refused(string path, HttpStatusCode status, string detail)
    {
        var reply = await kit.SendAsync(Super, HttpMethod.Get, Route + path);

        Assert.That((reply.Status, reply.Detail), Is.EqualTo((status, detail)), reply.Body);
    }

    [TestCase("")]
    [TestCase("/rows/98501?figure=expected")]
    [TestCase("/download?format=xlsx")]
    public async Task A_member_without_reports_is_refused_with_the_reason_and_nobody_is_401(string path)
    {
        var plain = await kit.SendAsync(Plain, HttpMethod.Get, Route + path);
        var teacher = await kit.SendAsync(TeacherAlif, HttpMethod.Get, Route + path);
        var nobody = await kit.SendUnsignedAsync(HttpMethod.Get, Route + path);

        Assert.That((plain.Status, plain.Detail), Is.EqualTo((HttpStatusCode.Forbidden, "You do not have permission to do that")));
        Assert.That(teacher.Status, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(nobody.Status, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task Query_parameters_that_are_not_filters_change_nothing()
    {
        var plain = await GetAsync(Super, Route);
        var asked = await GetAsync(Super, Route + "?columns=class&order=teacher&version=9");

        Assert.That(asked.ToJsonString(), Is.EqualTo(plain.ToJsonString()));
    }
}
