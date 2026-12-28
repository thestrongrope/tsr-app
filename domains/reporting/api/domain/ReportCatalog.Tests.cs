using NUnit.Framework;

namespace Tsr.Reporting.Api.Domain;

public sealed class ReportCatalogTests
{
    private static readonly string[] WeeklyCheck = ["forms-not-filled", "forms-late", "classes-not-held", "subjects-not-taught", "low-attendance", "pending-work"];

    [Test]
    public void TC_REP_R49_03_every_report_is_listed_once_with_a_name_and_a_line()
    {
        var listed = ReportCatalog.Shelves.SelectMany(s => s.Reports).ToList();

        Assert.That(listed.Select(r => r.Definition.Key), Is.Unique);
        Assert.That(listed.Select(r => r.Name), Is.Unique);
        Assert.That(listed.Select(r => r.Name), Has.All.Not.Empty);
        Assert.That(listed.Select(r => r.Line), Has.All.Not.Empty);
        Assert.That(ReportCatalog.Shelves.Select(s => s.Title), Is.Unique);
        Assert.That(listed.Select(r => ReportCatalog.Find(r.Definition.Key)), Is.EqualTo(listed.Select(r => r.Definition)));
    }

    [Test]
    public void TC_REP_R49_03_the_weekly_check_is_first_and_in_its_order()
    {
        var first = ReportCatalog.Shelves[0];

        Assert.That(first.Title, Is.EqualTo("Weekly check (new)"));
        Assert.That(first.Reports.Select(r => r.Definition.Key), Is.EqualTo(WeeklyCheck));
    }

    [Test]
    public void TC_REP_R49_07_the_class_lists_are_drawn_as_a_table_which_every_app_with_the_list_knows()
    {
        foreach (var key in new[] { "class-sessions", "subjects-taught", "active-teachers" })
        {
            Assert.That(ReportCatalog.Shelves[1].Reports.Select(r => r.Definition.Key), Does.Contain(key));
            Assert.That(ReportCatalog.Find(key)!.Layout, Is.EqualTo(ReportLayout.Table));
            Assert.That(ReportCatalog.Find(key)!.HasMessage, Is.False);
        }
    }

    [Test]
    public void TC_REP_R53_02_a_share_of_classes_held_says_what_it_is_a_share_of()
    {
        var shares = ReportCatalog.All.SelectMany(d => d.Columns).Where(c => c.Kind == ColumnKind.Percent && c.Key.StartsWith("held", StringComparison.Ordinal)).ToList();

        Assert.That(shares, Has.Count.EqualTo(4));
        Assert.That(shares.Select(c => c.Label), Has.All.Contain(", of "));
        Assert.That(ReportCatalog.All.SelectMany(d => d.Columns).Select(c => c.Label), Has.None.StartsWith("Conduction"));
    }
}
