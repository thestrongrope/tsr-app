using NUnit.Framework;

namespace Tsr.Classes.Api.Domain;

/// <summary>The key of the missing-conduction report: optional, long when present, compared in constant time.</summary>
[TestFixture]
public sealed class ReportApiKeyTests
{
    private const string Key = "synthetic-test-key-0123456789-abcdef";

    [TestCase(null, true)]
    [TestCase("", true)]
    [TestCase("short", false)]
    [TestCase("0123456789012345678901234567890", false)]
    [TestCase("01234567890123456789012345678901", true)]
    public void The_setting_is_absent_or_at_least_32_characters(string? configured, bool valid) =>
        Assert.That(ReportApiKey.IsValid(configured), Is.EqualTo(valid));

    [TestCase(null)]
    [TestCase("")]
    public void No_configured_key_is_not_configured_whatever_the_header_says(string? configured)
    {
        Assert.That(ReportApiKey.Check(configured, Key), Is.EqualTo(ReportApiKey.Outcome.NotConfigured));
        Assert.That(ReportApiKey.Check(configured, null), Is.EqualTo(ReportApiKey.Outcome.NotConfigured));
    }

    [Test]
    public void The_same_key_is_accepted()
    {
        Assert.That(ReportApiKey.Check(Key, Key), Is.EqualTo(ReportApiKey.Outcome.Accepted));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("wrong")]
    [TestCase("synthetic-test-key-0123456789-abcdeF")]
    [TestCase("synthetic-test-key-0123456789-abcdef ")]
    public void A_missing_or_different_header_is_refused(string? header) =>
        Assert.That(ReportApiKey.Check(Key, header), Is.EqualTo(ReportApiKey.Outcome.Refused));
}
