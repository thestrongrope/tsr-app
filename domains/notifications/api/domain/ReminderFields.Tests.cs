using System.Text.Json;
using NUnit.Framework;

namespace Tsr.Notifications.Api.Domain;

public sealed class ReminderFieldsTests
{
    private static readonly ReminderRow Current = new(
        5, "Gents", "cform_missing", "gents", "Testville", null, "BILAL", "english", 10, "Asia/Kolkata", 4, new TimeOnly(18, 0), true, true, null, DateTimeOffset.UnixEpoch);

    private static Dictionary<string, JsonElement> Given(string json) =>
        JsonElement.Parse(json).EnumerateObject().ToDictionary(p => p.Name, p => p.Value);

    private static string? Problem(string json, ReminderRow? current = null) => ReminderFields.Check(Given(json), current ?? Current).Error;

    [TestCase("""{"gender":"men"}""", "gender must be one of gents, ladies")]
    [TestCase("""{"gender":1}""", "gender must be one of gents, ladies")]
    [TestCase("""{"gender":null}""", "gender must be one of gents, ladies")]
    [TestCase("""{"lang":"urdu"}""", "lang must be one of hinglish, english, gujarati, swahili")]
    [TestCase("""{"levels":"  "}""", "levels cannot be empty")]
    [TestCase("""{"levels":null}""", "levels cannot be empty")]
    [TestCase("""{"leeway_days":61}""", "leeway_days must be a whole number from 0 to 60")]
    [TestCase("""{"leeway_days":-1}""", "leeway_days must be a whole number from 0 to 60")]
    [TestCase("""{"leeway_days":2.5}""", "leeway_days must be a whole number from 0 to 60")]
    [TestCase("""{"leeway_days":"abc"}""", "leeway_days must be a whole number from 0 to 60")]
    [TestCase("""{"leeway_days":{}}""", "leeway_days must be a whole number from 0 to 60")]
    [TestCase("""{"timezone":"Mars/Base"}""", "timezone must be an IANA zone such as Asia/Kolkata or America/Chicago")]
    [TestCase("""{"timezone":""}""", "timezone must be an IANA zone such as Asia/Kolkata or America/Chicago")]
    [TestCase("""{"timezone":null}""", "timezone must be an IANA zone such as Asia/Kolkata or America/Chicago")]
    [TestCase("""{"enabled":2}""", "enabled must be 0 or 1")]
    [TestCase("""{"enabled":"yes"}""", "enabled must be 0 or 1")]
    [TestCase("""{"enabled":null}""", "enabled must be 0 or 1")]
    [TestCase("""{"schedule_on":"true"}""", "schedule_on must be 0 or 1")]
    [TestCase("""{"weekday":0}""", "weekday must be 1 (Monday) to 7 (Sunday), or empty")]
    [TestCase("""{"weekday":8}""", "weekday must be 1 (Monday) to 7 (Sunday), or empty")]
    [TestCase("""{"weekday":"x"}""", "weekday must be 1 (Monday) to 7 (Sunday), or empty")]
    [TestCase("""{"send_time":"24:00"}""", "send_time must be a time such as 13:00")]
    [TestCase("""{"send_time":"13:60"}""", "send_time must be a time such as 13:00")]
    [TestCase("""{"send_time":"1pm"}""", "send_time must be a time such as 13:00")]
    [TestCase("""{"send_time":"13:00:00:00"}""", "send_time must be a time such as 13:00")]
    [TestCase("""{"send_time":5}""", "send_time must be a time such as 13:00")]
    [TestCase("""{"city":null}""", "a reminder needs a city or a country")]
    [TestCase("""{"city":"  "}""", "a reminder needs a city or a country")]
    [TestCase("""{"weekday":null}""", "a reminder cannot be scheduled without a weekday and a send time")]
    [TestCase("""{"weekday":""}""", "a reminder cannot be scheduled without a weekday and a send time")]
    [TestCase("""{"send_time":null}""", "a reminder cannot be scheduled without a weekday and a send time")]
    [TestCase("""{"city":"x","gender":"men","lang":"urdu"}""", "gender must be one of gents, ladies", Description = "the first problem in the notifier's order wins")]
    [TestCase("""{"levels":"","enabled":3}""", "levels cannot be empty", Description = "levels is checked before the switches")]
    public void A_value_the_notifier_refused_is_refused_with_its_words(string json, string expected) =>
        Assert.That(Problem(json), Is.EqualTo(expected));

    [Test]
    public void A_reminder_with_no_city_and_no_country_is_refused_even_when_nothing_changes_for_them()
    {
        var bare = Current with { City = null, Country = null };

        Assert.That(Problem("""{"lang":"english"}""", bare), Is.EqualTo("a reminder needs a city or a country"));
        Assert.That(Problem("""{"country":"India"}""", bare), Is.Null);
    }

    [Test]
    public void Switching_the_schedule_off_lets_the_weekday_go_and_an_unscheduled_reminder_needs_neither()
    {
        var off = Current with { ScheduleOn = false, Weekday = null, SendTime = null };

        Assert.That(Problem("""{"schedule_on":0,"weekday":null,"send_time":null}"""), Is.Null);
        Assert.That(Problem("""{"lang":"hinglish"}""", off), Is.Null);
        Assert.That(Problem("""{"schedule_on":1}""", off), Is.EqualTo("a reminder cannot be scheduled without a weekday and a send time"));
        Assert.That(Problem("""{"schedule_on":true,"weekday":"3","send_time":"9:05"}""", off), Is.Null);
    }

    [Test]
    public void Values_are_cleaned_as_the_notifier_cleans_them()
    {
        var edit = ReminderFields.Check(
            Given("""{"gender":"ladies","lang":"swahili","levels":" BILAL,AMMAR ","city":" Pune ","country":"","leeway_days":"7","timezone":" America/Chicago ","enabled":"0","schedule_on":true,"weekday":"2","send_time":"9:05:59"}"""),
            Current).Value!;

        Assert.That(edit.Gender, Is.EqualTo(new Change<string?>(true, "ladies")));
        Assert.That(edit.Lang, Is.EqualTo(new Change<string?>(true, "swahili")));
        Assert.That(edit.Levels, Is.EqualTo(new Change<string?>(true, "BILAL,AMMAR")));
        Assert.That(edit.City, Is.EqualTo(new Change<string?>(true, "Pune")));
        Assert.That(edit.Country, Is.EqualTo(new Change<string?>(true, null)), "an empty text is null");
        Assert.That(edit.LeewayDays, Is.EqualTo(new Change<short>(true, 7)));
        Assert.That(edit.Timezone, Is.EqualTo(new Change<string?>(true, "America/Chicago")));
        Assert.That(edit.Enabled, Is.EqualTo(new Change<short>(true, 0)));
        Assert.That(edit.ScheduleOn, Is.EqualTo(new Change<short>(true, 1)));
        Assert.That(edit.Weekday, Is.EqualTo(new Change<short?>(true, 2)));
        Assert.That(edit.SendTime, Is.EqualTo(new Change<TimeOnly?>(true, new TimeOnly(9, 5))), "the seconds are dropped, as the notifier wrote :00");
    }

    [TestCase("""{"leeway_days":null}""", 0, Description = "JavaScript Number(null) is 0")]
    [TestCase("""{"leeway_days":""}""", 0)]
    [TestCase("""{"leeway_days":" 12 "}""", 12)]
    [TestCase("""{"leeway_days":true}""", 1)]
    [TestCase("""{"leeway_days":3.0}""", 3)]
    [TestCase("""{"leeway_days":"0x10"}""", 16)]
    [TestCase("""{"leeway_days":"1e1"}""", 10)]
    public void A_number_is_read_as_JavaScript_Number_reads_it(string json, int expected) =>
        Assert.That(ReminderFields.Check(Given(json), Current).Value!.LeewayDays, Is.EqualTo(new Change<short>(true, (short)expected)));

    [Test]
    public void Nothing_given_changes_nothing_and_a_key_the_notifier_does_not_know_is_not_an_edit()
    {
        var edit = ReminderFields.Check(Given("{}"), Current).Value!;

        Assert.That(edit.Any, Is.False);
        Assert.That(ReminderFields.Check(Given("""{"enabled":1}"""), Current).Value!.Any, Is.True);
    }

    [Test]
    public void An_over_long_value_is_refused_before_the_column_can_fail()
    {
        Assert.That(Problem("{\"city\":\"" + new string('x', 101) + "\"}"), Is.EqualTo("city must be 100 characters or fewer"));
        Assert.That(Problem("{\"country\":\"" + new string('x', 101) + "\"}"), Is.EqualTo("country must be 100 characters or fewer"));
        Assert.That(Problem("{\"levels\":\"" + new string('x', 256) + "\"}"), Is.EqualTo("levels must be 255 characters or fewer"));
        Assert.That(Problem("{\"timezone\":\"" + new string('x', 65) + "\"}"), Is.EqualTo("timezone must be an IANA zone such as Asia/Kolkata or America/Chicago"));
    }
}
