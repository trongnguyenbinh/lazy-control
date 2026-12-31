using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;

namespace LazyControl.Core;

public sealed class PcChannel : IDisposable
{
    private const string TargetName = "lazy-control";
    private const SslProtocols Protocols = SslProtocols.Tls12 | SslProtocols.Tls13;
    private readonly TcpClient _client;
    private readonly SslStream _stream;
    private readonly SemaphoreSlim _sending = new(1, 1);
    private long _lastSent = Environment.TickCount64;
    private long _lastReceived = Environment.TickCount64;

    private PcChannel(TcpClient client, SslStream stream)
    {
        _client = client;
        _stream = stream;
        RemoteAddress = ((IPEndPoint)client.Client.RemoteEndPoint!).Address;
        PeerId = PcIdentity.IdOf(stream.RemoteCertificate ?? throw new AuthenticationException("The other PC shows no certificate."));
    }

    public string PeerId { get; }
    public IPAddress RemoteAddress { get; }
    public long LastSent => Interlocked.Read(ref _lastSent);
    public long LastReceived => Interlocked.Read(ref _lastReceived);

    public static async Task<PcChannel> ConnectAsync(string host, int port, PcIdentity identity, CancellationToken cancellationToken)
    {
        var client = new TcpClient();
        try
        {
            await client.ConnectAsync(host, port, cancellationToken).ConfigureAwait(false);
            return await identity.HandshakeAsync(certificate => SecureAsync(client, stream => stream.AuthenticateAsClientAsync(new()
            {
                TargetHost = TargetName,
                ClientCertificates = [certificate],
                LocalCertificateSelectionCallback = (_, _, _, _, _) => certificate,
                RemoteCertificateValidationCallback = (_, shown, _, _) => shown is not null,
                EnabledSslProtocols = Protocols,
                AllowTlsResume = false
            }, cancellationToken))).ConfigureAwait(false);
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    public static Task<PcChannel> AcceptAsync(TcpClient client, PcIdentity identity, CancellationToken cancellationToken) =>
        identity.HandshakeAsync(certificate => SecureAsync(client, stream => stream.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
        {
            ServerCertificate = certificate,
            ClientCertificateRequired = true,
            RemoteCertificateValidationCallback = (_, shown, _, _) => shown is not null,
            EnabledSslProtocols = Protocols,
            AllowTlsResume = false
        }, cancellationToken)));

    public async Task SendAsync(PcMessageType type, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        var message = PcMessage.Pack(type, content.Span);
        await _sending.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await _stream.WriteAsync(message, cancellationToken).ConfigureAwait(false);
            Interlocked.Exchange(ref _lastSent, Environment.TickCount64);
        }
        finally
        {
            _sending.Release();
        }
    }

    public Task<PcMessage> ReceiveAsync(CancellationToken cancellationToken) => ReadAsync(null, cancellationToken);

    public Task<PcMessage> ExpectAsync(PcMessageType type, CancellationToken cancellationToken) => ReadAsync(type, cancellationToken);

    public Task SendHelloAsync(PcHello hello, CancellationToken cancellationToken) =>
        SendAsync(PcMessageType.Hello, PcJson.Write(hello), cancellationToken);

    public async Task<PcHello> ReceiveHelloAsync(CancellationToken cancellationToken) =>
        PcHello.Read(await ExpectAsync(PcMessageType.Hello, cancellationToken).ConfigureAwait(false));

    public void Dispose()
    {
        _stream.Dispose();
        _client.Dispose();
    }

    private async Task<PcMessage> ReadAsync(PcMessageType? expected, CancellationToken cancellationToken)
    {
        var message = await PcMessage.ReadAsync(_stream, cancellationToken, expected).ConfigureAwait(false);
        Interlocked.Exchange(ref _lastReceived, Environment.TickCount64);
        return message;
    }

    private static async Task<PcChannel> SecureAsync(TcpClient client, Func<SslStream, Task> authenticate)
    {
        client.NoDelay = true;
        var stream = new SslStream(client.GetStream());
        try
        {
            await authenticate(stream).ConfigureAwait(false);
            return new(client, stream);
        }
        catch
        {
            await stream.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }
}
