using System.Buffers.Binary;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Channels;

namespace ScreenTrial;

internal sealed class Link : IDisposable
{
    private const int HeaderSize = 9;

    private readonly Channel<byte[]> _waiting = Channel.CreateUnbounded<byte[]>();
    private readonly X509Certificate2 _certificate = CreateCertificate();
    private SslStream? _sender;
    private SslStream? _receiver;
    private volatile bool _isClosed;

    public event Action<int, bool, byte[]>? Received;

    public event Action<Exception>? Failed;

    public async Task OpenAsync()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var client = new TcpClient { NoDelay = true };
        var accepting = listener.AcceptTcpClientAsync();
        await client.ConnectAsync((IPEndPoint)listener.LocalEndpoint);
        var server = await accepting;
        listener.Stop();
        _sender = new SslStream(client.GetStream(), false, (_, shown, _, _) => shown?.GetCertHashString() == _certificate.GetCertHashString());
        _receiver = new SslStream(server.GetStream());
        await Task.WhenAll(
            _receiver.AuthenticateAsServerAsync(_certificate, false, SslProtocols.None, false),
            _sender.AuthenticateAsClientAsync("trial"));
        _ = Task.Run(SendAsync);
        _ = Task.Run(ReceiveAsync);
    }

    public void Send(int number, bool isKey, ReadOnlySpan<byte> content)
    {
        var message = new byte[HeaderSize + content.Length];
        BinaryPrimitives.WriteInt32LittleEndian(message, content.Length);
        BinaryPrimitives.WriteInt32LittleEndian(message.AsSpan(4), number);
        message[8] = isKey ? (byte)1 : (byte)0;
        content.CopyTo(message.AsSpan(HeaderSize));
        _waiting.Writer.TryWrite(message);
    }

    private async Task SendAsync()
    {
        try
        {
            await foreach (var message in _waiting.Reader.ReadAllAsync())
            {
                await _sender!.WriteAsync(message);
                await _sender.FlushAsync();
            }
        }
        catch (Exception error)
        {
            Report(error);
        }
    }

    private async Task ReceiveAsync()
    {
        var header = new byte[HeaderSize];
        try
        {
            while (true)
            {
                await _receiver!.ReadExactlyAsync(header);
                var content = new byte[BinaryPrimitives.ReadInt32LittleEndian(header)];
                await _receiver.ReadExactlyAsync(content);
                Received?.Invoke(BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(4)), header[8] == 1, content);
            }
        }
        catch (Exception error)
        {
            Report(error);
        }
    }

    private void Report(Exception error)
    {
        if (!_isClosed) Failed?.Invoke(error);
    }

    private static X509Certificate2 CreateCertificate()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=Screen trial", key, HashAlgorithmName.SHA256);
        using var made = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        return X509CertificateLoader.LoadPkcs12(made.Export(X509ContentType.Pfx), null);
    }

    public void Dispose()
    {
        _isClosed = true;
        _waiting.Writer.TryComplete();
        _sender?.Dispose();
        _receiver?.Dispose();
        _certificate.Dispose();
    }
}
