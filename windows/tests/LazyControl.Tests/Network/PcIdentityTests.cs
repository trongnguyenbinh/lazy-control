using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using LazyControl.Core;
using LazyControl.Tests.Manage;
using Xunit;

namespace LazyControl.Tests;

public sealed class PcIdentityTests : IClassFixture<TestKeys>, IDisposable
{
    private readonly TestFolder _folder = new();
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _timeout = new(Limits.Wait);
    private readonly TestKeys _keys;
    private readonly PcIdentity _identity;
    private readonly X509Certificate2 _certificate;

    public PcIdentityTests(TestKeys keys)
    {
        _keys = keys;
        _identity = _keys.Open(Path.Combine(_folder.Path, "pc.cer"));
        _certificate = _identity.Certificate;
        _listener.Start();
    }

    public void Dispose()
    {
        _listener.Dispose();
        _identity.Dispose();
        _timeout.Dispose();
        _keys.DeleteAll();
        _folder.Dispose();
    }

    [Fact]
    public void TheCertificateIsFreedAtOnceWithoutAHandshake()
    {
        Assert.False(IsFreed);
        _identity.Dispose();
        Assert.True(IsFreed);
        _identity.Dispose();
    }

    [Fact]
    public async Task TheCertificateStaysUntilTheLastHandshakeEnded()
    {
        var dialing = DialAsync();
        using var dialed = await _listener.AcceptTcpClientAsync(_timeout.Token);
        await dialed.GetStream().ReadExactlyAsync(new byte[1], _timeout.Token);
        using var silent = new TcpClient();
        await silent.ConnectAsync(IPAddress.Loopback, Port, _timeout.Token);
        using var arrived = await _listener.AcceptTcpClientAsync(_timeout.Token);
        var accepting = PcChannel.AcceptAsync(arrived, _identity, _timeout.Token);

        _identity.Dispose();
        _identity.Dispose();
        Assert.False(IsFreed);

        dialed.Dispose();
        await Assert.ThrowsAnyAsync<IOException>(() => dialing);
        Assert.False(IsFreed);

        silent.Dispose();
        await Assert.ThrowsAnyAsync<IOException>(() => accepting);
        Assert.True(IsFreed);
    }

    [Fact]
    public async Task ADialingHandshakeAloneKeepsTheCertificate()
    {
        var dialing = DialAsync();
        using var dialed = await _listener.AcceptTcpClientAsync(_timeout.Token);
        await dialed.GetStream().ReadExactlyAsync(new byte[1], _timeout.Token);

        _identity.Dispose();
        Assert.False(IsFreed);

        dialed.Dispose();
        await Assert.ThrowsAnyAsync<IOException>(() => dialing);
        Assert.True(IsFreed);
    }

    [Fact]
    public async Task NoHandshakeStartsAfterTheIdentityWasClosed()
    {
        _identity.Dispose();
        await Assert.ThrowsAsync<ObjectDisposedException>(DialAsync);
        using var silent = new TcpClient();
        await silent.ConnectAsync(IPAddress.Loopback, Port, _timeout.Token);
        using var arrived = await _listener.AcceptTcpClientAsync(_timeout.Token);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => PcChannel.AcceptAsync(arrived, _identity, _timeout.Token));
    }

    private bool IsFreed => _certificate.Handle == 0;
    private int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    private Task<PcChannel> DialAsync() => PcChannel.ConnectAsync("127.0.0.1", Port, _identity, _timeout.Token);
}
