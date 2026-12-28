using System.Text;
using NUnit.Framework;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Domain;

public sealed class MadeReportTests
{
    internal static MadeReport Read(string json)
    {
        var made = Parse(json);
        Assert.That(made.Error, Is.Null);
        return made.Value!;
    }

    private static Result<MadeReport> Parse(string json) => MadeReport.Parse(JsonBody.Parse(Encoding.UTF8.GetBytes(json)).Value!);

    [TestCase("""{}""", "Columns must be a list")]
    [TestCase("""{"columns":[]}""", "Choose at least one column")]
    [TestCase("""{"columns":["class","marks"]}""", "Unknown column: marks")]
    [TestCase("""{"columns":["class",7]}""", "Unknown column: (not a name)")]
    [TestCase("""{"columns":["classes"]}""", "Unknown column: classes")]
    [TestCase("""{"columns":["held","held"]}""", "A column is chosen twice: held")]
    [TestCase("""{"columns":["held"],"groupBy":"class"}""", "Unknown grouping: class")]
    [TestCase("""{"columns":["class","held"],"groupBy":"level"}""", "A grouped report shows only figures: class")]
    [TestCase("""{"columns":["class"],"conditions":{}}""", "Conditions must be a list")]
    [TestCase("""{"columns":["class"],"conditions":["held"]}""", "A condition must be an object")]
    [TestCase("""{"columns":["class"],"conditions":[{"field":"marks","is":"atLeast","value":1}]}""", "Unknown condition: marks")]
    [TestCase("""{"columns":["class"],"conditions":[{"field":"teacher","is":"oneOf","values":["A"]}]}""", "Unknown condition: teacher")]
    [TestCase("""{"columns":["class"],"conditions":[{"field":"classes","is":"atLeast","value":1}]}""", "Unknown condition: classes")]
    [TestCase("""{"columns":["class"],"conditions":[{"field":"held","is":"above","value":1}]}""", "Unknown comparison for held: above")]
    [TestCase("""{"columns":["class"],"conditions":[{"field":"held","is":"oneOf","values":["1"]}]}""", "Unknown comparison for held: oneOf")]
    [TestCase("""{"columns":["class"],"conditions":[{"field":"level","is":"atLeast","value":1}]}""", "Unknown comparison for level: atLeast")]
    [TestCase("""{"columns":["class"],"conditions":[{"field":"held","is":"atLeast"}]}""", "The condition on held needs a number of 0 or more")]
    [TestCase("""{"columns":["class"],"conditions":[{"field":"held","is":"atLeast","value":"1"}]}""", "The condition on held needs a number of 0 or more")]
    [TestCase("""{"columns":["class"],"conditions":[{"field":"held","is":"atLeast","value":-1}]}""", "The condition on held needs a number of 0 or more")]
    [TestCase("""{"columns":["class"],"conditions":[{"field":"held","is":"atLeast","value":1e300}]}""", "The condition on held needs a number of 0 or more")]
    [TestCase("""{"columns":["class"],"conditions":[{"field":"city","is":"oneOf","values":[]}]}""", "The condition on city needs 1 to 100 names")]
    [TestCase("""{"columns":["class"],"conditions":[{"field":"city","is":"oneOf","values":[" "]}]}""", "The condition on city needs 1 to 100 names")]
    [TestCase("""{"columns":["class"],"conditions":[{"field":"city","is":"oneOf","values":["a\u0000b"]}]}""", "The condition on city needs 1 to 100 names")]
    [TestCase("""{"columns":["class"],"gender":3}""", "Gender must be 1 or 2")]
    [TestCase("""{"columns":["class"],"days":"28"}""", "Days must be 7, 28, 90 or 365")]
    [TestCase("""{"columns":["class"],"orderBy":"held"}""", "The order must be a column of the report: held")]
    [TestCase("""{"columns":["class"],"descending":"yes"}""", "Descending must be true or false")]
    public void TC_REP_R71_01_what_it_does_not_know_is_refused_by_name(string json, string error) => Assert.That(Parse(json).Error, Is.EqualTo(error));

    [TestCase("""{"columns":["class","held"],"conditions":[{"field":"city","is":"oneOf","values":["Solo"]},{"field":"attendance","is":"atMost","value":50.5}],"groupBy":null,"orderBy":"held","descending":true,"gender":2,"days":90}""")]
    [TestCase("""{"columns":["held"],"conditions":[{"field":"classes","is":"equal","value":2}],"groupBy":"city","orderBy":"classes","descending":false,"gender":null,"days":null}""")]
    [TestCase("""{"columns":[],"conditions":[],"groupBy":"level","orderBy":null,"descending":false,"gender":null,"days":null}""")]
    public void What_is_kept_is_what_was_read(string json)
    {
        Assert.That(Read(json).ToJson(), Is.EqualTo(json));
        Assert.That(Read(json[..^1] + ",\"note\":\"x\"}").ToJson(), Is.EqualTo(json));
    }

    [Test]
    public void A_refusal_never_repeats_a_long_text_and_the_conditions_have_a_limit()
    {
        var condition = """{"field":"held","is":"atLeast","value":1}""";

        Assert.That(Parse($$"""{"columns":["{{new string('x', 5000)}}"]}""").Error, Has.Length.EqualTo("Unknown column: ".Length + 100));
        Assert.That(Parse($$"""{"columns":["class"],"conditions":[{{string.Join(',', Enumerable.Repeat(condition, 21))}}]}""").Error, Is.EqualTo("Too many conditions: at most 20"));
        Assert.That(Parse($$"""{"columns":["class"],"conditions":[{{string.Join(',', Enumerable.Repeat(condition, 20))}}]}""").IsSuccess, Is.True);
    }

    [Test]
    public void TC_REP_R59_01_the_columns_are_in_the_chosen_order_and_a_group_and_its_classes_come_first()
    {
        Assert.That(Read("""{"columns":["mcqAdherence","class","held"]}""").Columns.Select(c => c.Key), Is.EqualTo((string[])["mcqAdherence", "class", "held"]));
        Assert.That(Read("""{"columns":["held","late"],"groupBy":"city"}""").Columns.Select(c => c.Key), Is.EqualTo((string[])["city", "classes", "held", "late"]));
        Assert.That(Read("""{"columns":["class","held"]}""").Columns.Select(c => c.Opens), Has.All.False);
        Assert.That(Read("""{"columns":["held"],"groupBy":"city"}""").Columns.Select(c => c.Opens), Is.EqualTo((bool[])[false, true, true]));
    }

    [TestCase("""{"columns":["class"]}""", "")]
    [TestCase("""{"columns":["class","attendance","held"],"conditions":[{"field":"attendance","is":"atMost","value":60},{"field":"notFilled","is":"atLeast","value":2},{"field":"level","is":"oneOf","values":["SALMAN","ABUZAR"]}],"orderBy":"attendance"}""",
        "Only classes with level SALMAN or ABUZAR. Only rows with Attendance at most 60% and Not filled at least 2. Ordered by Attendance, lowest first")]
    [TestCase("""{"columns":["held"],"groupBy":"teacher","conditions":[{"field":"mcqAdherence","is":"equal","value":66.7}],"orderBy":"teacher","descending":true}""",
        "Only rows with MCQ adherence equal to 66.7%. One row for each teacher. Ordered by Teacher, Z to A")]
    [TestCase("""{"columns":["level"],"orderBy":"level"}""", "Ordered by Level, first level first")]
    public void TC_REP_R66_01_the_conditions_the_grouping_and_the_order_are_said_in_words(string json, string words) => Assert.That(Read(json).InWords(), Is.EqualTo(words));

    [TestCase("""{"columns":["class","mcqPending"]}""", false)]
    [TestCase("""{"columns":["class","late"]}""", true)]
    [TestCase("""{"columns":["class"],"conditions":[{"field":"held","is":"atLeast","value":1}]}""", true)]
    [TestCase("""{"columns":[],"groupBy":"level"}""", false)]
    public void Only_a_report_with_a_figure_of_a_period_states_one(string json, bool period) => Assert.That(Read(json).HasPeriod, Is.EqualTo(period));

    [Test]
    public void TC_REP_R12_03_every_figure_to_choose_from_has_a_rule_and_its_own_name()
    {
        Assert.That(FigureCatalog.Figures.Append(FigureCatalog.NumberOfClasses).Select(c => c.Rule), Has.All.Not.Null);
        Assert.That(FigureCatalog.Figures.Concat(FigureCatalog.Fields).Append(FigureCatalog.NumberOfClasses).Select(c => c.Key), Is.Unique);
        Assert.That(FigureCatalog.Figures.Concat(FigureCatalog.Fields).Select(c => c.Label), Is.Unique);
        Assert.That(FigureCatalog.Figures, Has.Count.EqualTo(21));
    }
}
