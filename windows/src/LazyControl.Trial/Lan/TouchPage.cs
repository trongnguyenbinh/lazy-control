using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;

namespace LazyControl.Trial.Lan;

public enum TouchSignal : byte { Down = 1, Move = 2, Up = 3, Cancelled = 4 }

public sealed class TouchPage : IDisposable
{
    private const byte Echo = 200;
    private static readonly TimeSpan FirstEcho = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan OpenPause = TimeSpan.FromMilliseconds(200);
    private readonly TcpClient _client;
    private readonly Channel<(TouchSignal Signal, long At)> _heard = Channel.CreateUnbounded<(TouchSignal, long)>();

    private TouchPage(TcpClient client)
    {
        _client = client;
        client.NoDelay = true;
        _ = ReadAsync();
    }

    public static async Task<TouchPage> OpenAsync(int port, TimeSpan limit, CancellationToken cancellationToken)
    {
        var waited = Stopwatch.StartNew();
        while (true)
        {
            if (await TryOpenAsync(port, cancellationToken).ConfigureAwait(false) is { } page) return page;
            if (waited.Elapsed > limit) throw new TrialException("The page of the delay test does not answer. Is the debug build installed?");
            await Task.Delay(OpenPause, cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<TimeSpan?> EchoAsync(TimeSpan limit, CancellationToken cancellationToken)
    {
        Drain();
        var start = Stopwatch.GetTimestamp();
        await _client.GetStream().WriteAsync(new[] { Echo }, cancellationToken).ConfigureAwait(false);
        return await WaitAsync(limit, cancellationToken, (TouchSignal)Echo).ConfigureAwait(false) is { } heard
            ? Stopwatch.GetElapsedTime(start, heard.At)
            : null;
    }

    public async Task<(TouchSignal Signal, long At)?> WaitAsync(TimeSpan limit, CancellationToken cancellationToken, params TouchSignal[] expected)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(limit);
        try
        {
            while (true)
            {
                var heard = await _heard.Reader.ReadAsync(timeout.Token).ConfigureAwait(false);
                if (expected.Contains(heard.Signal)) return heard;
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        catch (ChannelClosedException)
        {
            throw new TrialException("The page of the delay test was closed.");
        }
    }

    public IReadOnlyList<TouchSignal> Drain()
    {
        var signals = new List<TouchSignal>();
        while (_heard.Reader.TryRead(out var heard)) signals.Add(heard.Signal);
        return signals;
    }

    public void Dispose() => _client.Dispose();

    private static async Task<TouchPage?> TryOpenAsync(int port, CancellationToken cancellationToken)
    {
        var client = new TcpClient();
        TouchPage? page = null;
        try
        {
            await client.ConnectAsync(IPAddress.Loopback, port, cancellationToken).ConfigureAwait(false);
            page = new(client);
            if (await page.EchoAsync(FirstEcho, cancellationToken).ConfigureAwait(false) is not null) return page;
        }
        catch (Exception error) when (error is IOException or SocketException or TrialException)
        {
            client.Dispose();
            return null;
        }
        page.Dispose();
        return null;
    }

    private async Task ReadAsync()
    {
        var buffer = new byte[256];
        try
        {
            while (await _client.GetStream().ReadAsync(buffer).ConfigureAwait(false) is > 0 and var count)
            {
                var now = Stopwatch.GetTimestamp();
                foreach (var signal in buffer[..count]) _heard.Writer.TryWrite(((TouchSignal)signal, now));
            }
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException or InvalidOperationException)
        {
            return;
        }
        finally
        {
            _heard.Writer.TryComplete();
        }
    }
}
