using NUnit.Framework;
using Tsr.Identity.Api.Domain;

namespace Tsr.Identity.Api.Tests;

/// <summary>Keys: 32 random bytes as text, kept only as a hash; and PKCE's S256.</summary>
public sealed class ConnectorKeysTests
{
    [Test]
    public void A_key_is_32_random_bytes_in_base64url()
    {
        var first = ConnectorKeys.New();

        Assert.Multiple(() =>
        {
            Assert.That(first, Does.Match("^[A-Za-z0-9_-]{43}$"));
            Assert.That(ConnectorKeys.New(), Is.Not.EqualTo(first));
            Assert.That(ConnectorKeys.Hash(first), Has.Length.EqualTo(64));
        });
    }

    // RFC 7636 appendix B.
    [Test]
    public void The_challenge_of_a_verifier_is_its_SHA_256()
    {
        const string Verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";

        Assert.That(ConnectorKeys.Challenge(Verifier), Is.EqualTo(ConnectorKeys.SentChallenge("E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM")));
    }

    [TestCase("short")]
    [TestCase("")]
    [TestCase("has a space has a space has a space has a space")]
    public void A_verifier_outside_the_standard_s_shape_has_no_challenge(string verifier) => Assert.That(ConnectorKeys.Challenge(verifier), Is.Null);

    [TestCase("E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-c")]
    [TestCase("E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw+cM")]
    public void A_challenge_that_is_not_43_base64url_characters_is_none(string challenge) => Assert.That(ConnectorKeys.SentChallenge(challenge), Is.Null);

    [Test]
    public void A_client_id_is_logged_without_control_characters_and_cut_at_200()
    {
        var logged = ConnectorKeys.ForLog("https://x.invalid/\r\n\t\u001b\u2028" + new string('a', 300));

        Assert.Multiple(() =>
        {
            Assert.That(logged, Does.StartWith("https://x.invalid/aaa"));
            Assert.That(logged, Has.Length.EqualTo(200));
        });
    }
}
