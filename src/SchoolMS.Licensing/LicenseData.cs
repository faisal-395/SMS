namespace SchoolMS.Licensing;

/// <summary>
/// The signed contents of a licence file. It is not tied to a computer (like the POS licences): it works in whichever
/// SchoolMS it is installed in, so it can also be put inside a school's installer.
/// </summary>
public sealed record LicenseData(
    string SchoolName,
    string Edition,
    int MaxStudents,
    DateOnly IssuedAt,
    DateOnly ExpiresAt,
    IReadOnlyList<string> Features);

/// <summary>A licence as stored on disk: the data plus an ECDSA P-256 signature over its canonical JSON.</summary>
public sealed record SignedLicense(LicenseData License, byte[] Signature);
