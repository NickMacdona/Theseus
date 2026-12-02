using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;

namespace Theseus.Model.Updates;

/// <summary>
/// Checks an installer's Authenticode signature with Windows, and that its signer is the expected publisher (Nigel,
/// 2026-12-01). The release's checksum proves the file arrived whole but not who made it: the checksum
/// comes from the same release, so whoever could replace one could replace both. The signature cannot be made without
/// the publisher's certificate.
/// </summary>
public sealed class AuthenticodeSignature : IInstallerSignature
{
    /// <summary>The name Theseus's own installer is signed as: the MSI's Manufacturer.</summary>
    public const string TheseusPublisher = "Nigel Basel";

    private const uint NoSignature = 0x800B0100;
    private const uint NotASignableFile = 0x800B0003;
    private const uint UiNone = 2;
    private const uint RevokeWholeChain = 1;
    private const uint ChoiceFile = 1;
    private const uint StateVerify = 1;
    private const uint StateClose = 2;
    private const uint RevocationExcludeRoot = 0x80;

    private static readonly Guid GenericVerifyV2 = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
    private static readonly IntPtr NoWindow = new(-1);

    private readonly string _publisher;

    /// <summary>Creates the check for one publisher, compared with the signing certificate's common name.</summary>
    public AuthenticodeSignature(string publisher) => _publisher = publisher;

    /// <inheritdoc />
    public string? Refusal(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            return "Only Windows can check the installer's signature, so Theseus will not run it.";
        }

        IntPtr filePath = Marshal.StringToHGlobalUni(path);
        IntPtr fileInfo = Marshal.AllocHGlobal(Marshal.SizeOf<TrustFileInfo>());

        try
        {
            Marshal.StructureToPtr(new TrustFileInfo { Size = (uint)Marshal.SizeOf<TrustFileInfo>(), FilePath = filePath }, fileInfo, false);
            TrustData data = new()
            {
                Size = (uint)Marshal.SizeOf<TrustData>(),
                UiChoice = UiNone,
                RevocationChecks = RevokeWholeChain,
                UnionChoice = ChoiceFile,
                File = fileInfo,
                StateAction = StateVerify,
                ProviderFlags = RevocationExcludeRoot,
            };
            Guid action = GenericVerifyV2;

            uint result = unchecked((uint)WinVerifyTrust(NoWindow, ref action, ref data));

            try
            {
                if (result is NoSignature or NotASignableFile)
                {
                    return "The downloaded installer is not signed, so Theseus will not run it. Install this release by hand only if you trust it.";
                }

                if (result != 0)
                {
                    return $"Windows does not trust the downloaded installer's signature (0x{result:X8}), so Theseus will not run it.";
                }

                string? signer = Signer(data.StateData);

                return string.Equals(signer, _publisher, StringComparison.Ordinal)
                    ? null
                    : $"The downloaded installer is signed by {signer ?? "an unknown publisher"}, not {_publisher}, so Theseus will not run it.";
            }
            finally
            {
                data.StateAction = StateClose;
                WinVerifyTrust(NoWindow, ref action, ref data);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(fileInfo);
            Marshal.FreeHGlobal(filePath);
        }
    }

    // The signer's certificate from the verified state: provider data, its first signer, that signer's own certificate.
    private static string? Signer(IntPtr state)
    {
        IntPtr provider = WTHelperProvDataFromStateData(state);
        IntPtr signer = provider == IntPtr.Zero ? IntPtr.Zero : WTHelperGetProvSignerFromChain(provider, 0, false, 0);
        IntPtr certificate = signer == IntPtr.Zero ? IntPtr.Zero : WTHelperGetProvCertFromChain(signer, 0);

        if (certificate == IntPtr.Zero)
        {
            return null;
        }

        // CRYPT_PROVIDER_CERT starts with its size, then the certificate context, aligned to a pointer.
        IntPtr context = Marshal.ReadIntPtr(certificate, IntPtr.Size);

        if (context == IntPtr.Zero)
        {
            return null;
        }

        using X509Certificate2 found = new(context);

        return found.GetNameInfo(X509NameType.SimpleName, forIssuer: false);
    }

    [DllImport("wintrust.dll", CharSet = CharSet.Unicode)]
    private static extern int WinVerifyTrust(IntPtr window, ref Guid action, ref TrustData data);

    [DllImport("wintrust.dll")]
    private static extern IntPtr WTHelperProvDataFromStateData(IntPtr state);

    [DllImport("wintrust.dll")]
    private static extern IntPtr WTHelperGetProvSignerFromChain(IntPtr provider, uint signer, [MarshalAs(UnmanagedType.Bool)] bool counterSigner, uint counterSignerIndex);

    [DllImport("wintrust.dll")]
    private static extern IntPtr WTHelperGetProvCertFromChain(IntPtr signer, uint certificate);

    [StructLayout(LayoutKind.Sequential)]
    private struct TrustFileInfo
    {
        public uint Size;
        public IntPtr FilePath;
        public IntPtr File;
        public IntPtr KnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TrustData
    {
        public uint Size;
        public IntPtr PolicyCallbackData;
        public IntPtr SipClientData;
        public uint UiChoice;
        public uint RevocationChecks;
        public uint UnionChoice;
        public IntPtr File;
        public uint StateAction;
        public IntPtr StateData;
        public IntPtr UrlReference;
        public uint ProviderFlags;
        public uint UiContext;
        public IntPtr SignatureSettings;
    }
}
