using System.ComponentModel;
using System.Runtime.InteropServices;

namespace SchoolMS.LicenseGen.Core;

/// <summary>
/// Protects the signing key for the signed-in Windows user with DPAPI, so no passphrase is needed and a copied file
/// is useless on another PC or account. Elsewhere (tests on Linux) the bytes are stored as they are.
/// Calls Windows directly, so no extra package is needed.
/// </summary>
internal static partial class KeyProtector
{
    private static readonly byte[] Entropy = "SchoolMS.LicenseGenerator.SigningKey"u8.ToArray();

    public static byte[] Protect(byte[] data) => OperatingSystem.IsWindows() ? Run(data, protect: true) : data;

    public static byte[] Unprotect(byte[] data) => OperatingSystem.IsWindows() ? Run(data, protect: false) : data;

    private static byte[] Run(byte[] data, bool protect)
    {
        var input = Pin(data);
        var entropy = Pin(Entropy);
        var output = default(DataBlob);
        try
        {
            const int UiForbidden = 0x1;
            var ok = protect
                ? CryptProtectData(ref input.Blob, null, ref entropy.Blob, IntPtr.Zero, IntPtr.Zero, UiForbidden, out output)
                : CryptUnprotectData(ref input.Blob, IntPtr.Zero, ref entropy.Blob, IntPtr.Zero, IntPtr.Zero, UiForbidden, out output);
            if (!ok) throw new System.Security.Cryptography.CryptographicException(new Win32Exception(Marshal.GetLastWin32Error()).Message);
            var result = new byte[output.Length];
            Marshal.Copy(output.Data, result, 0, output.Length);
            return result;
        }
        finally
        {
            input.Handle.Free();
            entropy.Handle.Free();
            if (output.Data != IntPtr.Zero) LocalFree(output.Data);
        }
    }

    private static (GCHandle Handle, DataBlob Blob) Pin(byte[] bytes)
    {
        var handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        return (handle, new DataBlob { Length = bytes.Length, Data = handle.AddrOfPinnedObject() });
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int Length;
        public IntPtr Data;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(ref DataBlob dataIn, string? description, ref DataBlob entropy, IntPtr reserved, IntPtr prompt, int flags, out DataBlob dataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(ref DataBlob dataIn, IntPtr description, ref DataBlob entropy, IntPtr reserved, IntPtr prompt, int flags, out DataBlob dataOut);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr handle);
}
