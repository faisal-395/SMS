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
        MaxStudents = 800,
        IssuedAt = new DateOnly(2026, 12, 22),
        ExpiresAt = new DateOnly(2027, 12, 21),
        Modules = [" sms", "attendance ", "SMS"],
    };

    [Fact]
    public void Issued_licence_verifies_with_the_public_key_and_round_trips_through_the_file_format()
    {
        var key = LicenseKeys.Create();
        var signed = LicenseIssuer.Issue(ValidRequest(), key);

        signed.License.MachineId.Should().Be("7K2M-QX9D-4HTR-B8NW");
        signed.License.Features.Should().Equal("attendance", "sms");
        signed.License.Edition.Should().Be(LicensePackages.Custom);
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
    [InlineData("ABC", "7K2M-QX9D-4HTR", 800, "computer ID")]
    [InlineData("ABC", "7K2M-QX9D-4HTR-B8N!", 800, "computer ID")]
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
    public void Edition_is_the_package_the_ticked_modules_make_up()
    {
        var key = LicenseKeys.Create();
        foreach (var package in LicensePackages.All)
        {
            var request = ValidRequest();
            request.Modules = LicensePackages.Modules(package);
            var l = LicenseIssuer.Issue(request, key).License;
            l.Edition.Should().Be(package);
            LicenseModules.Granted(l).Should().BeEquivalentTo(LicensePackages.Modules(package));
        }
    }

    [Fact]
    public void Unknown_modules_are_refused()
    {
        var request = ValidRequest();
        request.Modules = ["exams", "teleport"];
        request.Validate().Should().ContainSingle().Which.Should().Contain("teleport");
    }

    [Fact]
    public void The_whatsapp_message_names_the_package_modules_and_expiry()
    {
        var request = ValidRequest();
        request.Modules = LicensePackages.Modules(LicensePackages.Standard);
        var message = LicenseIssuer.Message(LicenseIssuer.Issue(request, LicenseKeys.Create()).License, "Mr Akram");
        message.Should().Contain("Assalam-o-Alaikum Mr Akram").And.Contain("Package: Standard")
            .And.Contain("Student attendance, Exams & result cards").And.Contain("800").And.Contain("21 Dec 2027").And.Contain("Administration → Licence");
    }

    [Fact]
    public void Signing_key_is_created_once_kept_and_restored_from_a_backup()
    {
        var store = new SigningKeyStore(new VendorPaths(Path.Combine(_dir, "vendor")));
        store.Exists.Should().BeFalse();
        var first = store.EnsureKey();
        store.EnsureKey().KeyId.Should().Be(first.KeyId, "the key is made only once");

        var backup = Path.Combine(_dir, "usb", "key.pem");
        Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
        store.Backup(backup);

        var fresh = store.CreateNew();
        fresh.KeyId.Should().NotBe(first.KeyId);
        Directory.GetFiles(Path.Combine(_dir, "vendor", "keys", "old")).Should().HaveCount(2, "the replaced key is kept");

        store.Import(File.ReadAllText(backup)).KeyId.Should().Be(first.KeyId);
        store.Load().KeyId.Should().Be(first.KeyId);
    }

    [Fact]
    public void Key_backup_is_refused_inside_a_git_repository()
    {
        var store = new SigningKeyStore(new VendorPaths(Path.Combine(_dir, "vendor")));
        store.EnsureKey();
        Directory.CreateDirectory(Path.Combine(_dir, "repo", ".git"));
        var act = () => store.Backup(Path.Combine(_dir, "repo", "key.pem"));
        act.Should().Throw<ArgumentException>().WithMessage("*source-code folder*");
    }

    [Fact]
    public void Public_key_goes_into_the_schoolms_source_folder()
    {
        var repo = Path.Combine(_dir, "SchoolMS");
        Directory.CreateDirectory(Path.Combine(repo, "src", "SchoolMS.Licensing", "Keys"));
        File.WriteAllText(Path.Combine(repo, "SchoolMS.sln"), "");
        var key = LicenseKeys.Create();

        AppProjectKey.FindRepository(Path.Combine(repo, "src", "SchoolMS.Licensing")).Should().Be(repo);
        AppProjectKey.FindRepository(_dir).Should().BeNull();
        AppProjectKey.KeyIdIn(repo).Should().BeNull();
        AppProjectKey.Write(repo, key);
        AppProjectKey.KeyIdIn(repo).Should().Be(key.KeyId);
        File.ReadAllText(AppProjectKey.PublicKeyPath(repo)).Should().NotContain("PRIVATE");
    }

    [Fact]
    public void Register_keeps_issued_licences_searches_exports_and_deletes()
    {
        var paths = new VendorPaths(Path.Combine(_dir, "vendor"));
        var register = new LicenseRegister(paths);
        var key = LicenseKeys.Create();
        var signed = LicenseIssuer.Issue(ValidRequest(), key);
        var other = ValidRequest();
        other.SchoolName = "=HYPERLINK(\"x\") Al-Noor";
        other.ExpiresAt = new DateOnly(2027, 1, 5);
        var second = LicenseIssuer.Issue(other, key);

        var file = register.Add(new IssuedLicense { License = signed.License, Text = LicenseCodec.Write(signed), Phone = "0300-1234567", City = "Multan", Price = 25000, KeyId = key.KeyId });
        File.ReadAllText(file).Should().Be(LicenseCodec.Write(signed));
        var renewal = new IssuedLicense { License = second.License, Text = LicenseCodec.Write(second), Replaces = register.List()[0].Id, IssuedAtUtc = DateTime.UtcNow.AddMinutes(1) };
        register.Add(renewal);

        register.List().Should().HaveCount(2);
        register.Search("multan").Should().ContainSingle().Which.License.SchoolName.Should().Be("Iqra Public School, Multan");
        register.Search("03001234567").Should().ContainSingle();
        register.Search("7k2mqx9d").Should().HaveCount(2);
        register.Search(null)[0].Id.Should().Be(renewal.Id, "newest first");
        renewal.Status(new DateOnly(2026, 12, 22)).Should().Be("Expires in 14 d");
        renewal.Status(new DateOnly(2027, 2, 1)).Should().Be("Expired");

        var csv = register.ExportCsv(new DateOnly(2026, 12, 22));
        csv.Should().Contain("'=HYPERLINK", "Excel must not run it as a formula").And.Contain("\"Iqra Public School, Multan\"").And.Contain("25000");

        register.Remove([renewal.Id]).Should().Be(1);
        register.List().Should().ContainSingle();
    }
}
