using NUnit.Framework;
using Tsr.Assessment.Api.Domain;

namespace Tsr.Assessment.Api.Tests;

/// <summary>Rows pasted from a spreadsheet, in the sheet's columns A to M (MCQT-R15).</summary>
public sealed class PastedRowsTests
{
    private const string Good = "EN-T-01\tTopic\tSubject\t1\tName\tQ1\tA1\tb\tc\td\tr1\tr2\tr3";

    private static McqLanguage English => McqLanguage.Of("en")!;

    [Test]
    public void TC_MCQT_R15_01_Cells_with_quotes_tabs_and_line_breaks_are_read_whole()
    {
        var rows = PastedRows.Parse("a\t\"line one\nline two\"\t\"with\ttab\"\t\"a \"\"quoted\"\" word\"\r\n\"Tawheed\" means?\tz\n");

        Assert.That(rows, Has.Count.EqualTo(2));
        Assert.That(string.Join('|', rows[0]), Is.EqualTo("a|line one\nline two|with\ttab|a \"quoted\" word"));
        Assert.That(string.Join('|', rows[1]), Is.EqualTo("\"Tawheed\" means?|z"));
    }

    // Google Sheets copies a cell that holds quotes with them doubled and the cell quoted; a bare pair around a cell is read as that quoting.
    [TestCase("\"\"\"Kun\"\"\"", "\"Kun\"")]
    [TestCase("\"Kun\"", "Kun")]
    public void A_whole_cell_in_quotes_is_read_as_a_spreadsheet_quotes_it(string copied, string read) =>
        Assert.That(string.Join('|', PastedRows.Parse("a\t" + copied + "\tz")[0]), Is.EqualTo($"a|{read}|z"));

    [Test]
    public void Rows_of_one_lesson_become_one_lesson_with_its_questions()
    {
        var read = PastedRows.Read(Good + "\nEN-T-01\tTopic\tSubject\t1\tName\tQ2\tA2\n\n", English);

        Assert.That(read.Faults, Is.Empty);
        Assert.That(read.Lessons, Has.Count.EqualTo(1));
        Assert.That(read.Lessons[0].Code, Is.EqualTo("EN-T-01"));
        Assert.That(string.Join(',', read.Lessons[0].Content.Questions!.Select(q => q.Question)), Is.EqualTo("Q1,Q2"));
        Assert.That(read.Lessons[0].Content.Questions![1].Option1, Is.Null);
    }

    [TestCase("EN-T-02\t\tS\t1\tN\tQ\tA", "The topic is empty")]
    [TestCase("\tTopic\tS\t1\tN\tQ\tA", "The code is empty")]
    [TestCase("EN-T-02\tTopic\tS\t1\tN\t\tA", "The question is empty")]
    [TestCase("EN-T-02\tTopic\tS\t1\tN\tQ\t", "The right answer is empty")]
    [TestCase("UR-T-02\tTopic\tS\t1\tN\tQ\tA", "The code is for Roman Urdu, not English")]
    [TestCase("EN-T-02\tTopic\tS\t1\tN\tQ\tA\tb\tc\td\te\tf\tg\textra", "There are more than 13 columns")]
    [TestCase("EN-T-01\tTopic\tOther\t2\tN\tQ\tA", "Another lesson in these rows has this code")]
    [TestCase("EN-T-09\tTopic\tSubject\t1\tName\tQ\tA", "The code differs from the other rows of this lesson")]
    public void A_row_at_fault_is_named(string row, string fault)
    {
        var read = PastedRows.Read(Good + "\n" + row, English);

        Assert.That(read.Faults, Does.Contain(new PastedRows.RowFault(2, fault)));
    }

    [Test]
    public void A_text_too_long_for_its_column_is_a_fault()
    {
        var read = PastedRows.Read($"EN-T-01\tTopic\tS\t1\t{new string('n', 101)}\tQ\tA", English);

        Assert.That(read.Faults, Is.EqualTo(new[] { new PastedRows.RowFault(1, "The name is longer than 100 characters") }));
    }

    [Test]
    public void Nothing_pasted_is_a_fault()
    {
        Assert.That(PastedRows.Read(" \n\t\n", English).Faults, Is.EqualTo(new[] { new PastedRows.RowFault(1, "There are no rows") }));
    }
}
