using NUnit.Framework;

namespace Tsr.Reporting.Api.Domain;

public sealed class ReportLimitsTests
{
    [TestCase(10_000, true)]
    [TestCase(10_001, false)]
    public void TC_REP_R11_01_a_screen_takes_10000_rows(int rows, bool allowed) =>
        Assert.That(ReportLimits.Default.AllowsScreen(rows, complete: true), Is.EqualTo(allowed));

    [TestCase(50_000, true)]
    [TestCase(50_001, false)]
    public void TC_REP_R11_01_a_file_takes_50000_rows(int rows, bool allowed) =>
        Assert.That(ReportLimits.Default.AllowsFile(rows, complete: true), Is.EqualTo(allowed));

    [Test]
    public void TC_REP_R11_01_an_incomplete_dataset_is_refused()
    {
        Assert.That(ReportLimits.Default.AllowsScreen(1, complete: false), Is.False);
        Assert.That(ReportLimits.Default.AllowsFile(1, complete: false), Is.False);
    }

    [Test]
    public void A_run_has_ten_seconds() => Assert.That(ReportLimits.Default.Time, Is.EqualTo(TimeSpan.FromSeconds(10)));
}
