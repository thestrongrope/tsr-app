using NUnit.Framework;

namespace Tsr.Notifications.Api.Domain;

public sealed class ReminderMobileTests
{
    [TestCase("+91 98765-43210", "919876543210", Description = "a plus keeps the country code: only digits remain")]
    [TestCase("+1 (555) 010-0100", "15550100100")]
    [TestCase("09876543210", "919876543210", Description = "a leading 0 goes, then ten digits get 91")]
    [TestCase("9876543210", "919876543210")]
    [TestCase("447700900123", "447700900123", Description = "twelve digits without a plus are left as typed")]
    [TestCase("  ", "")]
    [TestCase("", "")]
    [TestCase(null, "")]
    [TestCase("abc", "")]
    public void Format_is_the_notifiers_digits_only_form(string? raw, string expected) =>
        Assert.That(ReminderMobile.Format(raw), Is.EqualTo(expected));

    [Test]
    public void A_number_longer_than_the_column_is_not_usable()
    {
        Assert.That(ReminderMobile.Format("+" + new string('1', 21)), Is.Empty);
        Assert.That(ReminderMobile.Format("+" + new string('1', 20)), Has.Length.EqualTo(20));
    }
}
