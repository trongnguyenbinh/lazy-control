using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using LazyControl.Core;

namespace LazyControl.Trial.Lan;

public sealed class TrialPc : IDisposable
{
    public const string Name = "Lazy Control trial";
    private const string CertificateFile = "pc.cer";
    private const string DevicesFile = "devices.json";
    private static readonly TimeSpan Look = TimeSpan.FromMilliseconds(50);
    private readonly PcIdentity _identity;
    private readonly DeviceProfileStore _profiles;
    private readonly PcNetwork _network;
    private readonly PcPort _port = new();

    public TrialPc(string folder, string keyName)
    {
        _identity = PcIdentity.Open(Path.Combine(folder, CertificateFile), keyName);
        _profiles = new(Path.Combine(folder, DevicesFile));
        _network = new(_identity, Name, _profiles, new() { Bind = IPAddress.Loopback, Port = 0, Discover = false });
        Entrance = new(_port);
        _port.Use(_network);
        _network.Start();
    }

    public IPcPort Port => _port;
    public PcEntrance Entrance { get; }
    public int ListeningPort => _network.Port;
    public string? Phone => _profiles.All().FirstOrDefault(profile => profile.Approved)?.Address;

    public async Task PairAsync(string host, int port, ConfirmPairing confirm, CancellationToken cancellationToken)
    {
        foreach (var known in _profiles.All()) _profiles.Save(known.Revoked());
        _network.Confirm = confirm;
        var result = await _network.PairAsync(host, port, null, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (result != PairingResult.Paired)
            throw new TrialException($"Pairing did not work ({result}). Keep the page Connect open on the device and try again.");
    }

    public void SetHost(string address, string host, int port) =>
        _profiles.Update(address, saved => saved is null ? null : saved with { Host = $"{host}:{port}" });

    public async Task WaitReadyAsync(string address, TimeSpan linkLimit, Action<string> print, CancellationToken cancellationToken)
    {
        string? told = null;
        var linked = Stopwatch.StartNew();
        while (HintFor(address) is { } hint)
        {
            if (hint != told) print(hint);
            told = hint;
            if (IsLinked(address)) linked.Restart();
            else if (linked.Elapsed > linkLimit)
                throw new TrialException($"The device did not answer within {RoundTrips.Seconds(linkLimit)}. Check that Lazy Control is open on it, "
                    + $"that it is on the same Wi-Fi as this PC, and that nothing else on it uses port {PcDiscovery.Port}.");
            await Task.Delay(Look, cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<bool> WaitStoppedAsync(string address, TimeSpan limit, CancellationToken cancellationToken)
    {
        var end = Environment.TickCount64 + limit.TotalMilliseconds;
        while (HintFor(address) is null)
        {
            if (Environment.TickCount64 > end) return false;
            await Task.Delay(Look, cancellationToken).ConfigureAwait(false);
        }
        return true;
    }

    public void Dispose()
    {
        _network.Dispose();
        _identity.Dispose();
    }

    public static void Forget(string folder, string keyName)
    {
        if (CngKey.Exists(keyName))
        {
            using var key = CngKey.Open(keyName);
            key.Delete();
        }
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }

    private bool IsLinked(string address) => _port.Devices.Any(device => device.Address == address);

    private string? HintFor(string address)
    {
        if (!IsLinked(address))
            return "Waiting for the device. Open Lazy Control on it, or turn on Stay connected there.";
        return Entrance.StateOf(address)?.Known switch
        {
            PhoneState.Ready => null,
            PhoneState.Locked => "Unlock the device.",
            _ => $"Waiting for control. On the device, open Mouse of this PC on the card of {Name}: "
                + "turn on This PC can control this device, and choose Allow again if you stopped control."
        };
    }
}
