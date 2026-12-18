namespace SchoolMS.Licensing;

/// <summary>The signed contents of a licence file.</summary>
public sealed record LicenseData(
    string SchoolName,
    string MachineId,
    string Edition,
    int MaxStudents,
    DateOnly IssuedAt,
    DateOnly ExpiresAt,
    IReadOnlyList<string> Features);

/// <summary>A licence as stored on disk: the data plus an ECDSA P-256 signature over its canonical JSON.</summary>
public sealed record SignedLicense(LicenseData License, byte[] Signature);
