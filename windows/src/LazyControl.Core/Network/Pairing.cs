using System.Buffers.Binary;
using System.Security.Cryptography;

namespace LazyControl.Core;

public delegate Task<bool> ConfirmPairing(string name, string digits, CancellationToken cancellationToken);

public sealed class Pairing(PcChannel channel, string ownId, string peerName, ConfirmPairing confirm)
{
    private const int NumberSize = 32;
    private const uint DigitLimit = 1_000_000;

    public bool Started { get; private set; }

    public static string Digits(string idA, byte[] numberA, string idB, byte[] numberB)
    {
        var isOrdered = string.CompareOrdinal(idA, idB) < 0;
        var (low, high) = isOrdered ? (idA, idB) : (idB, idA);
        var (lowNumber, highNumber) = isOrdered ? (numberA, numberB) : (numberB, numberA);
        var hash = SHA256.HashData([.. Convert.FromHexString(low), .. Convert.FromHexString(high), .. lowNumber, .. highNumber]);
        return (BinaryPrimitives.ReadUInt32BigEndian(hash) % DigitLimit).ToString("D6");
    }

    public async Task<bool> RunAsync(CancellationToken cancellationToken)
    {
        if (channel.PeerId == ownId) throw new InvalidDataException("A PC cannot pair with itself.");
        var number = RandomNumberGenerator.GetBytes(NumberSize);
        var hash = SHA256.HashData(number);
        await channel.SendAsync(PcMessageType.PairHash, hash, cancellationToken).ConfigureAwait(false);
        var peerHash = (await channel.ExpectAsync(PcMessageType.PairHash, cancellationToken).ConfigureAwait(false)).Content;
        Started = true;
        if (peerHash.AsSpan().SequenceEqual(hash)) throw new InvalidDataException("The other PC repeats the hash.");
        await channel.SendAsync(PcMessageType.PairNumber, number, cancellationToken).ConfigureAwait(false);
        var peerNumber = (await channel.ExpectAsync(PcMessageType.PairNumber, cancellationToken).ConfigureAwait(false)).Content;
        if (!SHA256.HashData(peerNumber).AsSpan().SequenceEqual(peerHash))
            throw new InvalidDataException("The number does not match its hash.");
        return await ConfirmAsync(Digits(ownId, number, channel.PeerId, peerNumber), cancellationToken).ConfigureAwait(false);
    }

    private async Task<bool> ConfirmAsync(string digits, CancellationToken cancellationToken)
    {
        using var ended = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var theirs = channel.ExpectAsync(PcMessageType.PairConfirm, ended.Token);
        Task closed = theirs;
        try
        {
            var ours = confirm(peerName, digits, ended.Token);
            if (await Task.WhenAny(ours, theirs).ConfigureAwait(false) == theirs)
            {
                await theirs.ConfigureAwait(false);
                closed = WatchAsync(ended.Token);
                if (await Task.WhenAny(ours, closed).ConfigureAwait(false) == closed) await closed.ConfigureAwait(false);
            }
            if (!await ours.ConfigureAwait(false)) return false;
            await channel.SendAsync(PcMessageType.PairConfirm, default, cancellationToken).ConfigureAwait(false);
            await theirs.ConfigureAwait(false);
            return true;
        }
        finally
        {
            await ended.CancelAsync().ConfigureAwait(false);
            await closed.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private async Task WatchAsync(CancellationToken cancellationToken)
    {
        await channel.ReceiveAsync(cancellationToken).ConfigureAwait(false);
        throw new InvalidDataException("The other PC sent a message after its confirmation.");
    }
}

public sealed class PairingGate(Func<long> clock)
{
    private const int MaxFailures = 5;
    private const long LockMs = 600_000;
    private readonly object _gate = new();
    private bool _busy;
    private int _failures;
    private long _lockedUntil = long.MinValue;

    public bool IsOpen { get; set; }

    public bool TryAccept()
    {
        lock (_gate)
        {
            if (!IsOpen || _busy || clock() < _lockedUntil) return false;
            _busy = true;
            return true;
        }
    }

    public bool TryStart()
    {
        lock (_gate)
        {
            if (_busy) return false;
            _busy = true;
            return true;
        }
    }

    public void End()
    {
        lock (_gate) _busy = false;
    }

    public void Count(bool paired)
    {
        lock (_gate)
        {
            _failures = paired ? 0 : _failures + 1;
            if (_failures < MaxFailures) return;
            _failures = 0;
            _lockedUntil = clock() + LockMs;
        }
    }
}
