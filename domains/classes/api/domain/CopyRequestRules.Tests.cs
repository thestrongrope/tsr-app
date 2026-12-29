using System.Text;
using NUnit.Framework;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>What a hard copy request and its closing may hold (issue 400, SYLREQ-R2, R7, R11, R12), no database.</summary>
public sealed class CopyRequestRulesTests
{
    private static JsonBody Body(string json) => JsonBody.Parse(Encoding.UTF8.GetBytes(json)).Value!;

    [TestCase("""{"syllabusId": 3, "copies": 1}""", 1)]
    [TestCase("""{"syllabusId": 3, "copies": 500, "note": null}""", 500)]
    public void One_to_500_copies_are_accepted(string json, int copies)
    {
        var parsed = CopyRequestRules.NewRequest(Body(json));

        Assert.That(parsed.IsSuccess, Is.True, parsed.Error);
        Assert.That(parsed.Value, Is.EqualTo(new CopyRequestRules.NewCopyRequest(3, copies, null)));
    }

    [TestCase("""{"copies": 5}""", "syllabusId is required")]
    [TestCase("""{"syllabusId": "3", "copies": 5}""", "syllabusId is required")]
    [TestCase("""{"syllabusId": 3}""", "copies must be a whole number from 1 to 500")]
    [TestCase("""{"syllabusId": 3, "copies": 0}""", "copies must be a whole number from 1 to 500")]
    [TestCase("""{"syllabusId": 3, "copies": 501}""", "copies must be a whole number from 1 to 500")]
    [TestCase("""{"syllabusId": 3, "copies": 2.5}""", "copies must be a whole number from 1 to 500")]
    [TestCase("""{"syllabusId": 3, "copies": "5"}""", "copies must be a whole number from 1 to 500")]
    [TestCase("""{"syllabusId": 3, "copies": 5, "note": 7}""", "note must be text of at most 500 characters")]
    [TestCase("""{"syllabusId": 3, "copies": 5, "note": "a\u0000b"}""", "note must be text of at most 500 characters")]
    public void Anything_else_is_refused_with_its_reason(string json, string error) =>
        Assert.That(CopyRequestRules.NewRequest(Body(json)).Error, Is.EqualTo(error));

    [Test]
    public void A_note_is_trimmed_an_empty_one_is_none_and_500_characters_is_the_most()
    {
        Assert.That(NoteOf("  by Friday  ").Value!.Note, Is.EqualTo("by Friday"));
        Assert.That(NoteOf("   ").Value!.Note, Is.Null);
        Assert.That(NoteOf(new string('a', 500)).IsSuccess, Is.True);
        Assert.That(NoteOf(new string('a', 501)).IsSuccess, Is.False);
    }

    [TestCase("""{"status": "fulfilled", "note": " sent "}""", "fulfilled", "sent")]
    [TestCase("""{"status": "declined"}""", "declined", null)]
    public void A_request_is_closed_as_fulfilled_or_declined(string json, string status, string? note) =>
        Assert.That(CopyRequestRules.Closing(Body(json)).Value, Is.EqualTo(new CopyRequestRules.CloseInput(status, note)));

    [TestCase("""{"status": "cancelled"}""")]
    [TestCase("""{"status": "open"}""")]
    [TestCase("""{"status": 1}""")]
    [TestCase("{}")]
    public void No_other_closing_status_is_accepted(string json) =>
        Assert.That(CopyRequestRules.Closing(Body(json)).Error, Is.EqualTo("status must be fulfilled or declined"));

    [TestCase(0, 1)]
    [TestCase(14, 14)]
    [TestCase(900, 500)]
    public void The_copies_offered_are_the_active_students_within_what_may_be_asked(int students, int offered) =>
        Assert.That(CopyRequestRules.Offered(students), Is.EqualTo(offered));

    [TestCase(null, true)]
    [TestCase("", true)]
    [TestCase("open", true)]
    [TestCase("cancelled", true)]
    [TestCase("lost", false)]
    public void The_list_is_filtered_by_a_known_status_or_none(string? status, bool known) =>
        Assert.That(CopyRequestRules.IsFilter(status), Is.EqualTo(known));

    private static Result<CopyRequestRules.NewCopyRequest> NoteOf(string note) =>
        CopyRequestRules.NewRequest(Body($$"""{"syllabusId": 3, "copies": 5, "note": "{{note}}"}"""));
}
