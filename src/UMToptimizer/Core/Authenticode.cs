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
            keep = VerifyTrust(fs.Name, fs.SafeFileHandle.DangerousGetHandle()) && SignerCommonName(fs.Name) == publisher;
            return keep ? fs : null;
        }
        finally { if (!keep) fs.Dispose(); }
    }

    private static string? SignerCommonName(string file)
    {
        try
        {
#pragma warning disable SYSLIB0057 // İmzalı dosyadan imzalayan sertifikayı okumanın yerleşik tek yolu budur.
            using var signer = X509Certificate.CreateFromSignedFile(file);
#pragma warning restore SYSLIB0057
            using var cert = X509CertificateLoader.LoadCertificate(signer.GetRawCertData());
            // GetNameInfo(SimpleName) CN yoksa OU/O'ya düşer; burada yalnızca CN (2.5.4.3) kabul edilir.
            return cert.SubjectName.EnumerateRelativeDistinguishedNames()
                .Where(r => !r.HasMultipleElements && r.GetSingleElementType().Value == "2.5.4.3")
                .Select(r => r.GetSingleElementValue()).SingleOrDefault();
        }
        catch (Exception e) when (e is System.Security.Cryptography.CryptographicException or InvalidOperationException) { return null; }
    }

    private static bool VerifyTrust(string file, IntPtr handle)
    {
        var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE"); // WINTRUST_ACTION_GENERIC_VERIFY_V2
        var fileInfo = new WinTrustFileInfo { cbStruct = (uint)Marshal.SizeOf<WinTrustFileInfo>(), pcwszFilePath = Marshal.StringToCoTaskMemUni(file), hFile = handle };
        var pFile = Marshal.AllocCoTaskMem(Marshal.SizeOf<WinTrustFileInfo>());
        try
        {
            Marshal.StructureToPtr(fileInfo, pFile, false);
            var data = new WinTrustData
            {
                cbStruct = (uint)Marshal.SizeOf<WinTrustData>(),
                dwUIChoice = 2,             // WTD_UI_NONE
                fdwRevocationChecks = 0,    // WTD_REVOKE_NONE: çevrimdışıyken de doğrulanabilsin (iptal edilmiş sertifika denetlenmez)
                dwUnionChoice = 1,          // WTD_CHOICE_FILE
                pFile = pFile,
                dwStateAction = 0,
                dwProvFlags = 0x00001000,   // WTD_CACHE_ONLY_URL_RETRIEVAL
            };
            return WinVerifyTrust(IntPtr.Zero, ref action, ref data) == 0;
        }
        finally
        {
            Marshal.FreeCoTaskMem(fileInfo.pcwszFilePath);
            Marshal.FreeCoTaskMem(pFile);
        }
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
}
