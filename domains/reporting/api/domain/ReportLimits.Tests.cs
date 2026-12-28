using NUnit.Framework;

namespace Tsr.Reporting.Api.Domain;

public sealed class ReportLimitsTests
{
    [TestCase(10_000, true)]
    [TestCase(10_001, false)]
    public void TC_REP_R11_01_a_screen_takes_10000_rows(int rows, bool allowed) =>
        Assert.That(ReportLimits.Default.AllowsScreen(ReportCatalog.McqAdherence, rows), Is.EqualTo(allowed));

    [TestCase(3_000, true)]
    [TestCase(3_001, false)]
    public void TC_REP_R55_04_a_screen_takes_3000_weeks_of_subjects_because_the_app_draws_every_row(int rows, bool allowed) =>
        Assert.That(ReportLimits.Default.AllowsScreen(ReportCatalog.Find("subjects-taught")!, rows), Is.EqualTo(allowed));

    [TestCase(50_000, true)]
    [TestCase(50_001, false)]
    public void TC_REP_R11_01_a_file_takes_50000_rows(int rows, bool allowed) =>
        Assert.That(ReportLimits.Default.AllowsFile(rows), Is.EqualTo(allowed));

    [Test]
    public void A_run_has_ten_seconds() => Assert.That(ReportLimits.Default.Time, Is.EqualTo(TimeSpan.FromSeconds(10)));
}
