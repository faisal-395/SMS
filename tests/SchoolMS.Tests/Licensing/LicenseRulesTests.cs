using System.Security.Cryptography;
using SchoolMS.Licensing;

namespace SchoolMS.Tests.Licensing;

public class LicenseRulesTests
{
    private const string Machine = "7K2M-QX9D-4HTR-B8NW";
    private static readonly DateOnly Today = new(2026, 12, 18);

    internal static (SignedLicense Signed, string PublicPem) Sign(LicenseData data, ECDsa? key = null)
    {
        using var own = key is null ? ECDsa.Create(ECCurve.NamedCurves.nistP256) : null;
        var k = key ?? own!;
        return (new SignedLicense(data, k.SignData(LicenseCodec.PayloadBytes(data), HashAlgorithmName.SHA256)), k.ExportSubjectPublicKeyInfoPem());
    }

    internal static LicenseData Data(string machine = Machine, DateOnly? expires = null, DateOnly? issued = null, int max = 800) =>
        new("Al-Noor Model School", machine, "Standard", max, issued ?? new(2026, 1, 1), expires ?? new(2027, 12, 31), ["sms"]);

    private static LicenseEvaluation Evaluate(LicenseData data, DateOnly? today = null, DateOnly? lastSeen = null, bool valid = true) =>
        LicenseEvaluator.Evaluate(new SignedLicense(data, []), valid, Machine, today ?? Today, lastSeen);

    [Fact]
    public void A_signed_licence_survives_a_round_trip_and_reformatting()
    {
        var (signed, pem) = Sign(Data());
        var text = LicenseCodec.Write(signed);
        text.Should().Contain("\"schoolName\": \"Al-Noor Model School\"").And.Contain("\"signature\"");

        var read = LicenseCodec.Read(text);
        read.License.Should().BeEquivalentTo(signed.License);
        LicenseVerifier.IsSignatureValid(read, pem).Should().BeTrue();

        // Whitespace, a BOM and a lower-case machine ID do not break the signature.
        var reformatted = "\uFEFF  " + text.Replace("\n", "\r\n").Replace(Machine, Machine.ToLowerInvariant()) + "\n";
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
        LicenseEvaluator.Evaluate(null, false, Machine, Today, null).Status.Should().Be(LicenseStatus.Invalid);
        Evaluate(Data(), valid: false).Status.Should().Be(LicenseStatus.Invalid);
        Evaluate(Data(machine: "AAAA-BBBB-CCCC-DDDD")).Should().Be(new LicenseEvaluation(LicenseStatus.Invalid, "The licence was issued for a different computer."));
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
    public void Machine_id_is_a_short_stable_readable_code()
    {
        var a = MachineId.FromComponents(["BSN12345", "S3Z9NX0K", "4c4c4544-0042"]);
        a.Should().MatchRegex("^[0-9A-HJKMNP-TV-Z]{4}(-[0-9A-HJKMNP-TV-Z]{4}){3}$");
        MachineId.FromComponents(["bsn12345 ", "S3Z9NX0K", "4C4C4544-0042"]).Should().Be(a, "case and spaces do not matter");
        MachineId.FromComponents(["BSN12346", "S3Z9NX0K", "4c4c4544-0042"]).Should().NotBe(a);
        MachineId.Normalise(" 7k2m-qxod-4htr-b8nw ").Should().Be("7K2M-QX0D-4HTR-B8NW", "O is read as zero");
        MachineId.ForThisComputer().Should().Be(MachineId.ForThisComputer());
    }
}
