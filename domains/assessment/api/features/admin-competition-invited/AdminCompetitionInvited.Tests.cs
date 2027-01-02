using NUnit.Framework;

namespace Tsr.Assessment.Api.Features.AdminCompetitionInvited;

[TestFixture]
public sealed class AdminCompetitionInvitedTests
{
    [TestCase("https://app.example.invalid", "It is a test, so its prizes are not real. Please do not share it. Open it at https://app.example.invalid/quiz/5")]
    [TestCase("", "It is a test, so its prizes are not real. Please do not share it.")]
    public void The_alert_names_the_address_only_where_one_is_configured(string appBase, string expected) =>
        Assert.That(AdminCompetitionInvitedSlice.AlertBody(appBase, 5), Is.EqualTo(expected));
}
