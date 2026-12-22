using FluentAssertions;
using SchoolMS.LicenseGen.Core;
using SchoolMS.Licensing;

namespace SchoolMS.Tests.Licensing;

/// <summary>The signing logic behind the licence generator (desktop app and command line).</summary>
public sealed class LicenseGeneratorTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "schoolms-licgen-" + Guid.NewGuid().ToString("N"));

    public LicenseGeneratorTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static LicenseRequest ValidRequest() => new()
    {
        SchoolName = "Iqra Public School, Multan",
        MachineId = "7k2m qx9d 4htr b8nw",
        Edition = "Standard",
        MaxStudents = 800,
        IssuedAt = new DateOnly(2026, 12, 22),
        ExpiresAt = new DateOnly(2027, 12, 21),
        Features = [" sms", "payroll ", "SMS"],
    };

    [Fact]
    public void Issued_licence_verifies_with_the_public_key_and_round_trips_through_the_file_format()
    {
        var key = LicenseKeys.Create();
        var signed = LicenseIssuer.Issue(ValidRequest(), key);

        signed.License.MachineId.Should().Be("7K2M-QX9D-4HTR-B8NW");
        signed.License.Features.Should().Equal("sms", "payroll");
        var check = LicenseChecker.Check(LicenseCodec.Write(signed), key.PublicPem);
        check.SignatureValid.Should().BeTrue();
        check.License!.SchoolName.Should().Be("Iqra Public School, Multan");
        check.License.MaxStudents.Should().Be(800);
    }

    [Fact]
    public void A_licence_does_not_verify_with_another_key_or_after_editing()
    {
        var key = LicenseKeys.Create();
        var text = LicenseCodec.Write(LicenseIssuer.Issue(ValidRequest(), key));

        LicenseChecker.Check(text, LicenseKeys.Create().PublicPem).SignatureValid.Should().BeFalse();
        LicenseChecker.Check(text.Replace("800", "8000", StringComparison.Ordinal), key.PublicPem).SignatureValid.Should().BeFalse();
        LicenseChecker.Check("not a licence", key.PublicPem).Should().Match<LicenseCheck>(c => c.License == null && c.Error != null);
    }

    [Theory]
    [InlineData("", "7K2M-QX9D-4HTR-B8NW", 800, "school name")]
    [InlineData("ABC", "7K2M-QX9D-4HTR", 800, "machine ID")]
    [InlineData("ABC", "7K2M-QX9D-4HTR-B8N!", 800, "machine ID")]
    [InlineData("ABC", "7K2M-QX9D-4HTR-B8NW", 0, "Maximum students")]
    public void Invalid_requests_are_refused(string school, string machine, int max, string expected)
    {
        var request = ValidRequest();
        request.SchoolName = school;
        request.MachineId = machine;
        request.MaxStudents = max;

        request.Validate().Should().ContainSingle().Which.Should().Contain(expected);
        var act = () => LicenseIssuer.Issue(request, LicenseKeys.Create());
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Expiry_must_be_after_the_issue_date()
    {
        var request = ValidRequest();
        request.ExpiresAt = request.IssuedAt;
        request.Validate().Should().ContainSingle().Which.Should().Contain("expiry");
    }

    [Fact]
    public void Private_key_is_saved_reloaded_and_never_overwritten()
    {
        var pair = LicenseKeys.Create();
        var path = Path.Combine(_dir, "keys", "private.pem");
        LicenseKeys.SavePrivateKey(path, pair);

        var loaded = LicenseKeys.LoadFile(path);
        loaded.KeyId.Should().Be(pair.KeyId).And.MatchRegex("^[0-9A-F]{4}(-[0-9A-F]{4}){3}$");
        loaded.PublicPem.Should().Be(pair.PublicPem);

        var again = () => LicenseKeys.SavePrivateKey(path, LicenseKeys.Create());
        again.Should().Throw<ArgumentException>().WithMessage("*already exists*");
    }

    [Fact]
    public void Private_key_is_refused_inside_a_git_repository()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "repo", ".git"));
        var act = () => LicenseKeys.SavePrivateKey(Path.Combine(_dir, "repo", "src", "private.pem"), LicenseKeys.Create());
        act.Should().Throw<ArgumentException>().WithMessage("*source-code folder*");
    }

    [Fact]
    public void A_public_key_or_junk_is_not_accepted_as_the_signing_key()
    {
        var pair = LicenseKeys.Create();
        ((Action)(() => LicenseKeys.Load(pair.PublicPem))).Should().Throw<ArgumentException>();
        ((Action)(() => LicenseKeys.Load("hello"))).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Key_id_matches_what_the_app_shows_for_its_embedded_key()
    {
        LicenseVerifier.EmbeddedKeyId.Should().Be(LicenseVerifier.KeyId(LicenseVerifier.PublicKeyPem)).And.NotBe("?");
        LicenseVerifier.KeyId("junk").Should().BeNull();
    }

    [Fact]
    public void Suggested_file_name_is_safe()
    {
        var signed = LicenseIssuer.Issue(ValidRequest(), LicenseKeys.Create());
        LicenseIssuer.SuggestedFileName(signed.License).Should().Be("iqra-public-school-multan-2027-12-21.lic");
    }

    [Fact]
    public void Issued_log_keeps_commas_quotes_and_formula_like_names_intact_newest_first()
    {
        var log = new IssuedLog(Path.Combine(_dir, "issued.csv"));
        var key = LicenseKeys.Create();
        var first = LicenseIssuer.Issue(ValidRequest(), key).License;
        var second = first with { SchoolName = "=HYPERLINK(\"x\") \"Al-Noor\" School", MaxStudents = 1200 };

        log.Append(first, key.KeyId, @"C:\Licences\a.lic", new DateTime(2026, 12, 22, 10, 0, 0));
        log.Append(second, key.KeyId, @"C:\Licences\b.lic", new DateTime(2026, 12, 22, 11, 0, 0));

        File.ReadAllText(log.Path).Should().Contain("'=HYPERLINK", "Excel must not run it as a formula");
        var records = log.Read();
        records.Should().HaveCount(2);
        records[0].SchoolName.Should().Be(second.SchoolName);
        records[0].MaxStudents.Should().Be(1200);
        records[1].SchoolName.Should().Be("Iqra Public School, Multan");
        records[1].MachineId.Should().Be("7K2M-QX9D-4HTR-B8NW");
        records[1].ExpiresAt.Should().Be(new DateOnly(2027, 12, 21));
        records[1].File.Should().Be(@"C:\Licences\a.lic");
    }
}
