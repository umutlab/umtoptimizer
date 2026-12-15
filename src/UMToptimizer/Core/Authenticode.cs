using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;

namespace UMToptimizer.Core;

/// <summary>İndirilen bir programı çalıştırmadan önce Authenticode imzasını ve imzalayan yayıncıyı doğrular.</summary>
public static partial class Authenticode
{
    /// <summary>Dosya geçerli bir Authenticode imzası taşıyor ve imzalayanın CN'i <paramref name="publisher"/> ise true.</summary>
    public static bool IsSignedBy(string file, string publisher)
    {
        using var locked = OpenIfSignedBy(file, publisher);
        return locked is not null;
    }

    /// <summary>
    /// Dosyayı yazmaya/silmeye/yeniden adlandırmaya kapalı açar ve imzayı bu açık tanıtıcı üzerinden doğrular.
    /// Dönen akış açık tutulduğu sürece dosya değiştirilemez (doğrula-sonra-çalıştır yarışı kapanır). İmza geçersizse null.
    /// </summary>
    public static FileStream? OpenIfSignedBy(string file, string publisher)
    {
        FileStream fs;
        try { fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return null; }
        var keep = false;
        try
        {
            keep = VerifiedSignerCommonName(fs.Name, fs.SafeFileHandle.DangerousGetHandle()) == publisher;
            return keep ? fs : null;
        }
        finally { if (!keep) fs.Dispose(); }
    }

    /// <summary>
    /// Kök sertifika yalnızca makinenin güvenilen kök depolarındaysa (Root/AuthRoot, yalnızca yönetici yazabilir) kabul
    /// edilir. Kullanıcının kendi kök deposuna aynı kullanıcıdaki bir zararlı sessizce kök ekleyip "O&O Software GmbH"
    /// adına imzalı sahte bir program hazırlayabilir; o zincir burada reddedilir.
    /// </summary>
    internal static bool IsMachineTrustedRoot(X509Certificate2 root)
    {
        var thumbprint = root.GetCertHashString(System.Security.Cryptography.HashAlgorithmName.SHA256);
        foreach (var name in (StoreName[])[StoreName.Root, StoreName.AuthRoot])
        {
            try
            {
                using var store = new X509Store(name, StoreLocation.LocalMachine, OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
                if (store.Certificates.FindByThumbprint(System.Security.Cryptography.HashAlgorithmName.SHA256, thumbprint).Count > 0) return true;
            }
            catch (System.Security.Cryptography.CryptographicException) { }
        }
        return false;
    }

    private const int CRYPT_E_REVOKED = unchecked((int)0x80092010);
    private const int CRYPT_E_NO_REVOCATION_CHECK = unchecked((int)0x80092012);
    private const int CRYPT_E_REVOCATION_OFFLINE = unchecked((int)0x80092013);
    private const int CERT_E_REVOCATION_FAILURE = unchecked((int)0x800B010E);

    /// <summary>
    /// İmzayı doğrular ve imzalayanın CN'ini WinVerifyTrust'ın doğruladığı zincirden okur (dosyaya gömülü sertifika
    /// torbasından ayrıca okunmaz; torbaya eklenmiş başka bir sertifika yayıncı gibi görünemez). İptal denetimi yapılır;
    /// iptal sunucusuna ulaşılamazsa (çevrimdışı) imza iptal denetimi olmadan kabul edilir, iptal edilmiş sertifika reddedilir.
    /// </summary>
    private static string? VerifiedSignerCommonName(string file, IntPtr handle)
    {
        var (status, name) = Verify(file, handle, revocation: true);
        if (status is CRYPT_E_REVOCATION_OFFLINE or CRYPT_E_NO_REVOCATION_CHECK or CERT_E_REVOCATION_FAILURE)
            (status, name) = Verify(file, handle, revocation: false);
        return status == 0 ? name : null;
    }

    private static (int Status, string? Name) Verify(string file, IntPtr handle, bool revocation)
    {
        var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE"); // WINTRUST_ACTION_GENERIC_VERIFY_V2
        var fileInfo = new WinTrustFileInfo { cbStruct = (uint)Marshal.SizeOf<WinTrustFileInfo>(), pcwszFilePath = Marshal.StringToCoTaskMemUni(file), hFile = handle };
        var pFile = Marshal.AllocCoTaskMem(Marshal.SizeOf<WinTrustFileInfo>());
        var data = new WinTrustData
        {
            cbStruct = (uint)Marshal.SizeOf<WinTrustData>(),
            dwUIChoice = 2,                                  // WTD_UI_NONE
            fdwRevocationChecks = revocation ? 1u : 0u,      // WTD_REVOKE_WHOLECHAIN / WTD_REVOKE_NONE
            dwUnionChoice = 1,                               // WTD_CHOICE_FILE
            dwStateAction = 1,                               // WTD_STATEACTION_VERIFY: zincir durumu imzalayanı okumak için tutulur
            dwProvFlags = revocation ? 0x00000080u : 0x00001000u, // WTD_REVOCATION_CHECK_CHAIN_EXCLUDE_ROOT / WTD_CACHE_ONLY_URL_RETRIEVAL
        };
        try
        {
            Marshal.StructureToPtr(fileInfo, pFile, false);
            data.pFile = pFile;
            var status = WinVerifyTrust(IntPtr.Zero, ref action, ref data);
            return (status, status == 0 ? SignerCommonName(data.hWVTStateData) : null);
        }
        finally
        {
            data.dwStateAction = 2; // WTD_STATEACTION_CLOSE
            WinVerifyTrust(IntPtr.Zero, ref action, ref data);
            Marshal.FreeCoTaskMem(fileInfo.pcwszFilePath);
            Marshal.FreeCoTaskMem(pFile);
        }
    }

    private static string? SignerCommonName(IntPtr state)
    {
        var provider = WTHelperProvDataFromStateData(state);
        if (provider == IntPtr.Zero) return null;
        var signer = WTHelperGetProvSignerFromChain(provider, 0, false, 0);
        if (signer == IntPtr.Zero) return null;
        // Zincir: 0 imzalayanın kendi sertifikası, son öğe kök. WTHelperGetProvCertFromChain dizin dışında NULL döner.
        var chain = new List<IntPtr>();
        for (uint i = 0; i < 16 && WTHelperGetProvCertFromChain(signer, i) is var c && c != IntPtr.Zero; i++)
            chain.Add(Marshal.ReadIntPtr(c, IntPtr.Size)); // CRYPT_PROVIDER_CERT { DWORD cbStruct; PCCERT_CONTEXT pCert; ... }
        if (chain.Count == 0 || chain.Contains(IntPtr.Zero)) return null;
        try
        {
            using (var root = new X509Certificate2(chain[^1]))
                if (!IsMachineTrustedRoot(root)) return null;
            using var cert = new X509Certificate2(chain[0]);
            // GetNameInfo(SimpleName) CN yoksa OU/O'ya düşer; burada yalnızca CN (2.5.4.3) kabul edilir.
            return cert.SubjectName.EnumerateRelativeDistinguishedNames()
                .Where(r => !r.HasMultipleElements && r.GetSingleElementType().Value == "2.5.4.3")
                .Select(r => r.GetSingleElementValue()).SingleOrDefault();
        }
        catch (Exception e) when (e is System.Security.Cryptography.CryptographicException or InvalidOperationException) { return null; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WinTrustFileInfo
    {
        public uint cbStruct;
        public IntPtr pcwszFilePath;
        public IntPtr hFile;
        public IntPtr pgKnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WinTrustData
    {
        public uint cbStruct;
        public IntPtr pPolicyCallbackData;
        public IntPtr pSIPClientData;
        public uint dwUIChoice;
        public uint fdwRevocationChecks;
        public uint dwUnionChoice;
        public IntPtr pFile;
        public uint dwStateAction;
        public IntPtr hWVTStateData;
        public IntPtr pwszURLReference;
        public uint dwProvFlags;
        public uint dwUIContext;
        public IntPtr pSignatureSettings;
    }

    [LibraryImport("wintrust.dll")]
    private static partial int WinVerifyTrust(IntPtr hwnd, ref Guid pgActionID, ref WinTrustData pWVTData);

    [LibraryImport("wintrust.dll")]
    private static partial IntPtr WTHelperProvDataFromStateData(IntPtr hStateData);

    [LibraryImport("wintrust.dll")]
    private static partial IntPtr WTHelperGetProvSignerFromChain(IntPtr pProvData, uint idxSigner, [MarshalAs(UnmanagedType.Bool)] bool fCounterSigner, uint idxCounterSigner);

    [LibraryImport("wintrust.dll")]
    private static partial IntPtr WTHelperGetProvCertFromChain(IntPtr pSgnr, uint idxCert);
}
