using System.Text.Json;
using NUnit.Framework;
using Tsr.Reporting.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Features.Connector;

/// <summary>Each tool's answer is written without reflection, as in the native build (this project switches reflection off).</summary>
internal sealed class ToolAnswersTests
{
    private static readonly ToolColumn Column = new("held", "Held", "number", "Classes held.", true);

    [Test]
    public void TC_REP_R92_01_each_answer_is_written_with_every_kind_of_cell_and_its_empty_values()
    {
        object?[] cells = ["WK-1", 3, new PhpFloat(50), null];
        var filters = new ToolFilters(1, [1, 2], null, ["MIQDAD"], null, [], null, [], null);
        var table = JsonSerializer.Serialize(new TableAnswer("T", "D", null, filters, "C", [Column], [new ToolRow(7, cells)], 1, null), ReportingJson.Answers.TableAnswer);
        var figure = JsonSerializer.Serialize(
            new FigureRowsAnswer("WK-1", "T", new ToolFigure("held", "Held", "M"), null, new AppliedFilters(1, null, null, null, null), "C", [Column], [new DetailRow(cells)], 1, null),
            ReportingJson.Answers.FigureRowsAnswer);
        var reports = JsonSerializer.Serialize(new ReportsAnswer([new ReportShelves.Group("G", [new ReportShelves.Entry("k", "T", "D", null)])], false), ReportingJson.Answers.ReportsAnswer);

        Assert.That(table, Does.Contain("""{"row":7,"cells":["WK-1",3,50.0,null]}""").And.Contain("\"period\":null").And.Contain("\"nextOffset\":null"));
        Assert.That(figure, Does.Contain("""{"cells":["WK-1",3,50.0,null]}"""));
        Assert.That(reports, Is.EqualTo("""{"groups":[{"title":"G","reports":[{"key":"k","title":"T","description":"D"}]}],"canAsk":false}"""));
    }
}
