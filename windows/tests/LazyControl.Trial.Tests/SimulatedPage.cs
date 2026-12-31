using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using LazyControl.Core;
using LazyControl.Tests.Phones;

namespace LazyControl.Trial.Tests;

internal sealed class SimulatedPage : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private NetworkStream? _program;
    private byte _held;
    private int _moves;

    public SimulatedPage(PhonePeer peer)
    {
        peer.Received += (_, message) => Play(message);
        _listener.Start();
        _ = ServeAsync();
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
    public bool IsOpen { get; set; } = true;
    public Func<int, byte> SignalOfPress { get; set; } = _ => 1;
    public int LiftsAtMove { get; set; } = -1;
    public int Presses { get; private set; }
    public int Scrolls { get; private set; }
    public ConcurrentQueue<int> Positions { get; } = [];

    public void Dispose()
    {
        _listener.Dispose();
        _program?.Dispose();
    }

    private void Play(PcMessage message)
    {
        if (message.Type != PcMessageType.Report) return;
        var report = message.Content;
        if (report[1] != _held)
        {
            _held = report[1];
            if (_held == 1) Tell(SignalOfPress(Presses++));
            else Tell(3);
        }
        if (_held == 1 && BitConverter.ToInt16(report, 2) is not 0 and var x)
        {
            Positions.Enqueue(x);
            Tell(_moves++ == LiftsAtMove ? (byte)4 : (byte)2);
        }
        if (report[6] == 0) return;
        Scrolls++;
        Tell(1);
        Tell(2);
        Tell(3);
    }

    private void Tell(byte signal)
    {
        try
        {
            if (signal != 0) _program?.Write([signal]);
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException)
        {
            return;
        }
    }

    private async Task ServeAsync()
    {
        var buffer = new byte[1];
        while (true)
        {
            using var client = await _listener.AcceptTcpClientAsync();
            if (!IsOpen) continue;
            _program = client.GetStream();
            try
            {
                while (await _program.ReadAsync(buffer) > 0) _program.Write(buffer);
            }
            catch (IOException)
            {
                continue;
            }
            finally
            {
                _program = null;
            }
        }
    }
}
