using System.Globalization;
using NUnit.Framework;

namespace Tsr.Classes.Api.Domain;

/// <summary>PHP <c>PendingNudgeModel::weeklyMessage</c>: the message the notifier sends a teacher with dates still to record.</summary>
[TestFixture]
public sealed class ConductionReminderTests
{
    [Test]
    public void The_message_is_the_greeting_the_heading_a_block_per_class_the_link_and_the_sign_off()
    {
        var message = ConductionReminder.Message(
            [
                new ConductionReminder.ClassDates("A1", [new DateOnly(2026, 12, 5), new DateOnly(2026, 11, 28)]),
                new ConductionReminder.ClassDates("B2", [new DateOnly(2026, 12, 1)]),
            ],
            "https://link.example.invalid");

        Assert.That(message, Is.EqualTo(
            "Salaamun Alaikum\n\nPending C Form Reminder\n\n"
            + "Class Number: A1\nPending C Form(s): 2\nDate(s):\n1. 28-Nov-2026\n2. 05-Dec-2026\n\n"
            + "Class Number: B2\nPending C Form(s): 1\nDate(s):\n1. 01-Dec-2026\n\n"
            + "Link: https://link.example.invalid\n\nTSR CC Team"));
    }

    [Test]
    public void Month_names_are_English_whatever_the_server_culture()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("fr-FR");

            Assert.That(ConductionReminder.Message([new ConductionReminder.ClassDates("A1", [new DateOnly(2026, 2, 3)])], "L"), Does.Contain("1. 03-Feb-2026"));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }
}
