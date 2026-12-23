using System.Security.Cryptography;
using SchoolMS.Licensing;

namespace SchoolMS.Tests.Licensing;

public class LicenseRulesTests
{
    private static readonly DateOnly Today = new(2026, 12, 18);

    internal static (SignedLicense Signed, string PublicPem) Sign(LicenseData data, ECDsa? key = null)
    {
        using var own = key is null ? ECDsa.Create(ECCurve.NamedCurves.nistP256) : null;
        var k = key ?? own!;
        return (new SignedLicense(data, k.SignData(LicenseCodec.PayloadBytes(data), HashAlgorithmName.SHA256)), k.ExportSubjectPublicKeyInfoPem());
    }

    internal static LicenseData Data(DateOnly? expires = null, DateOnly? issued = null, int max = 800) =>
        new("Al-Noor Model School", "Standard", max, issued ?? new(2026, 1, 1), expires ?? new(2027, 12, 31), ["sms"]);

    private static LicenseEvaluation Evaluate(LicenseData data, DateOnly? today = null, DateOnly? lastSeen = null, bool valid = true) =>
        LicenseEvaluator.Evaluate(new SignedLicense(data, []), valid, today ?? Today, lastSeen);

    [Fact]
    public void A_signed_licence_survives_a_round_trip_and_reformatting()
    {
        var (signed, pem) = Sign(Data());
        var text = LicenseCodec.Write(signed);
        text.Should().Contain("\"schoolName\": \"Al-Noor Model School\"").And.Contain("\"signature\"");

        var read = LicenseCodec.Read(text);
        read.License.Should().BeEquivalentTo(signed.License);
        LicenseVerifier.IsSignatureValid(read, pem).Should().BeTrue();

        text.Should().NotContain("machine", "a licence is not tied to a computer");

        // Whitespace and a BOM do not break the signature.
        var reformatted = "\uFEFF  " + text.Replace("\n", "\r\n") + "\n";
        LicenseVerifier.IsSignatureValid(LicenseCodec.Read(reformatted), pem).Should().BeTrue();
    }

    [Theory]
    [InlineData("\"maxStudents\": 800", "\"maxStudents\": 8000")]
    [InlineData("\"expiresAt\": \"2027-12-31\"", "\"expiresAt\": \"2037-12-31\"")]
    [InlineData("Al-Noor Model School", "Another School")]
    public void Any_change_to_the_licence_breaks_the_signature(string from, string to)
    {
        var (signed, pem) = Sign(Data());
        var text = LicenseCodec.Write(signed);
        text.Should().Contain(from);
        LicenseVerifier.IsSignatureValid(LicenseCodec.Read(text.Replace(from, to)), pem).Should().BeFalse();
    }

    [Fact]
    public void A_licence_signed_with_another_key_is_rejected()
    {
        var (signed, _) = Sign(Data());
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        LicenseVerifier.IsSignatureValid(signed, other.ExportSubjectPublicKeyInfoPem()).Should().BeFalse();
        LicenseVerifier.IsSignatureValid(signed, "not a key").Should().BeFalse();
        // The real embedded key did not sign this test licence either.
        LicenseVerifier.IsSignatureValid(signed).Should().BeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("hello")]
    [InlineData("{}")]
    [InlineData("{\"license\":{\"schoolName\":\"X\"},\"signature\":\"%%%\"}")]
    public void Garbage_is_not_a_licence_file(string text) =>
        FluentActions.Invoking(() => LicenseCodec.Read(text)).Should().Throw<FormatException>();

    [Fact]
    public void Status_follows_the_rules()
    {
        LicenseEvaluator.Evaluate(null, false, Today, null).Status.Should().Be(LicenseStatus.Invalid);
        Evaluate(Data(), valid: false).Status.Should().Be(LicenseStatus.Invalid);
        Evaluate(Data()).Should().Be(new LicenseEvaluation(LicenseStatus.Valid, null));

        Evaluate(Data(expires: Today.AddDays(31))).Status.Should().Be(LicenseStatus.Valid);
        Evaluate(Data(expires: Today.AddDays(30))).Status.Should().Be(LicenseStatus.ExpiringSoon);
        Evaluate(Data(expires: Today)).Status.Should().Be(LicenseStatus.ExpiringSoon, "the expiry day itself still works");
        Evaluate(Data(expires: Today.AddDays(-1))).Status.Should().Be(LicenseStatus.Expired);
    }

    [Fact]
    public void Turning_the_clock_back_invalidates_the_licence()
    {
        Evaluate(Data(), lastSeen: Today.AddDays(2)).Status.Should().Be(LicenseStatus.Valid, "a small difference is tolerated");
        var r = Evaluate(Data(), lastSeen: Today.AddDays(3));
        r.Status.Should().Be(LicenseStatus.Invalid);
        r.Message.Should().Contain("earlier than a date already used");
        // Clock set before the licence was even issued.
        Evaluate(Data(issued: Today.AddDays(10))).Status.Should().Be(LicenseStatus.Invalid);
        // An expired licence with the clock turned back is not "valid again".
        Evaluate(Data(expires: Today.AddDays(-40)), today: Today.AddDays(-60), lastSeen: Today).Status.Should().Be(LicenseStatus.Invalid);
    }

    [Fact]
    public void The_trial_lasts_15_days_from_the_first_start()
    {
        var day1 = new DateOnly(2026, 12, 1);
        LicenseEvaluator.TrialLastDay(day1).Should().Be(new DateOnly(2026, 12, 15));
        LicenseEvaluator.EvaluateTrial(day1, day1, null).Should().Be(new LicenseEvaluation(LicenseStatus.Valid, null));
        LicenseEvaluator.EvaluateTrial(day1, new(2026, 12, 10), null).Status.Should().Be(LicenseStatus.Valid);
        LicenseEvaluator.EvaluateTrial(day1, new(2026, 12, 11), null).Status.Should().Be(LicenseStatus.ExpiringSoon, "the last 5 days warn");
        LicenseEvaluator.EvaluateTrial(day1, new(2026, 12, 15), null).Status.Should().Be(LicenseStatus.ExpiringSoon, "day 15 still works");
        var ended = LicenseEvaluator.EvaluateTrial(day1, new(2026, 12, 16), null);
        ended.Status.Should().Be(LicenseStatus.Expired);
        ended.Message.Should().Be("The 15-day trial ended on 15 Dec 2026. Activate a licence to keep saving.");
    }

    [Fact]
    public void The_trial_cannot_be_stretched_by_turning_the_clock_back()
    {
        var day1 = new DateOnly(2026, 12, 1);
        LicenseEvaluator.EvaluateTrial(day1, new(2026, 12, 10), lastSeen: new(2026, 12, 20)).Status.Should().Be(LicenseStatus.Invalid);
        LicenseEvaluator.EvaluateTrial(day1, new(2026, 11, 20), null).Status.Should().Be(LicenseStatus.Invalid, "before the trial started");
        LicenseEvaluator.EvaluateTrial(day1, new(2026, 11, 30), null).Status.Should().Be(LicenseStatus.Valid, "a day or two is tolerated");
    }
}
