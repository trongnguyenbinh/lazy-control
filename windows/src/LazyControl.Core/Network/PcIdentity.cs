using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace LazyControl.Core;

public sealed class PcIdentity : IDisposable
{
    private const string Subject = "CN=Lazy Control";
    private const int YearsValid = 50;
    private readonly object _gate = new();
    private int _handshakes;
    private bool _disposed;

    private PcIdentity(X509Certificate2 certificate)
    {
        Certificate = certificate;
        Id = IdOf(certificate);
    }

    public X509Certificate2 Certificate { get; }
    public string Id { get; }

    public static string IdOf(X509Certificate certificate) =>
        Convert.ToHexStringLower(SHA256.HashData(certificate.GetRawCertData()));

    public static PcIdentity Open(string certificatePath, string keyName) =>
        Load(certificatePath, keyName) ?? Create(certificatePath, keyName);

    public async Task<T> HandshakeAsync<T>(Func<X509Certificate2, Task<T>> handshake)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _handshakes++;
        }
        try
        {
            return await handshake(Certificate).ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
                if (--_handshakes == 0 && _disposed) Certificate.Dispose();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            if (_handshakes == 0) Certificate.Dispose();
        }
    }

    private static PcIdentity? Load(string path, string keyName)
    {
        if (!File.Exists(path) || !CngKey.Exists(keyName)) return null;
        try
        {
            using var certificate = X509CertificateLoader.LoadCertificate(File.ReadAllBytes(path));
            using var key = new ECDsaCng(CngKey.Open(keyName));
            return new(certificate.CopyWithPrivateKey(key));
        }
        catch (Exception error) when (error is CryptographicException or ArgumentException)
        {
            return null;
        }
    }

    private static PcIdentity Create(string path, string keyName)
    {
        using var key = new ECDsaCng(CngKey.Create(CngAlgorithm.ECDsaP256, keyName, new()
        {
            ExportPolicy = CngExportPolicies.None, KeyCreationOptions = CngKeyCreationOptions.OverwriteExistingKey
        }));
        var now = DateTimeOffset.UtcNow;
        var request = new CertificateRequest(Subject, key, HashAlgorithmName.SHA256);
        var certificate = request.CreateSelfSigned(now.AddDays(-1), now.AddYears(YearsValid));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        File.WriteAllBytes(temporary, certificate.RawData);
        File.Move(temporary, path, overwrite: true);
        return new(certificate);
    }
}
