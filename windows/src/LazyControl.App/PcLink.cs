using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using LazyControl.Core;

namespace LazyControl;

public sealed record PairingQuestion(string Name, string Digits, bool Answered);

public sealed class PcLink : IDisposable
{
    private const string OnValue = "OtherPcs";
    private const string FilesValue = "Files";
    private const string FolderValue = "ReceivingFolder";
    private const string ManageValue = "ManagePcs";
    private const string PhotosValue = "PhonePhotos";
    private const string RulesFile = "notices.json";
    private const string CertificateFile = "pc.cer";
    private readonly AppInstance _instance;
    private readonly DeviceProfileStore _profiles;
    private readonly Action<StatusMessage> _report;
    private readonly PcPort _port = new();
    private readonly SendToMenu _menu;
    private readonly PcEntrance _entrance;
    private readonly object _gate = new();
    private PcIdentity? _identity;
    private Task _switching = Task.CompletedTask;
    private TaskCompletionSource<bool>? _answer;
    private CancellationTokenSource? _pairing;
    private PairingQuestion? _question;
    private bool _pairingOpen;
    private bool _disposed;

    public PcLink(AppInstance instance, DeviceProfileStore profiles, Func<ScreenLayout> layout, Func<string?> target,
        Action<StatusMessage> report, Action releaseTarget, Action releaseControl, IInputPlayer? player = null,
        ISystemNotices? notices = null, ISystemPlayers? players = null)
    {
        _instance = instance;
        _profiles = profiles;
        _report = report;
        _entrance = new(_port);
        Sharing = new(_port, profiles);
        Sharing.Notice += report;
        ReceivingFolder = instance.ReadText(FolderValue) is { } folder && Path.IsPathFullyQualified(folder) ? folder : instance.ReceivingFolder;
        Files = new(_port, profiles, () => ReceivingFolder);
        Files.Notice += report;
        _menu = new(instance, paths => SentTo?.Invoke(paths));
        Remote = new(_port, profiles, layout, player ?? new InputPlayer(), address => target() is null || GivesWayTo(address));
        Remote.Notice += report;
        Managed = new(_port, profiles, new WindowsMachine(), TimeProvider.System)
        {
            ReleaseTarget = releaseTarget, ReleaseControl = releaseControl
        };
        Manager = new(_port, profiles, new(WakeUdp.Networks, WakeUdp.SendAsync, TimeProvider.System), TimeProvider.System);
        Manager.Notice += report;
        TurnManaging(instance.ReadSwitch(ManageValue));
        Notices = new(_port, profiles, new(Path.Combine(instance.DataFolder, RulesFile)), notices ?? new NoSystemNotices(), players ?? new NoSystemPlayers(),
            PicturePreview.Of, TimeProvider.System);
        Notices.Notice += report;
        Looks = new(_port, profiles, TimeProvider.System);
        TurnPhotos(instance.ReadSwitch(PhotosValue));
        IsOn = instance.ReadSwitch(OnValue);
    }

    public IPcPort Port => _port;
    public IPcEntrance Entrance => _entrance;
    public RemoteControl Remote { get; }
    public ClipboardSharing Sharing { get; }
    public FileSharing Files { get; }
    public PcManager Manager { get; }
    public ManagedPc Managed { get; }
    public NoticeSharing Notices { get; }
    public ContentLooks Looks { get; }
    public bool ShowsPhotos { get; private set; }
    public string ReceivingFolder { get; private set; }
    public bool IsOn { get; private set; }
    public bool HasFailed { get; private set; }
    public bool IsPairing => _pairing is not null;
    public PairingQuestion? Question => _question;
    public IReadOnlyList<NearbyPc> Nearby => _port.Network?.Nearby ?? [];
    public string? ControllerName => Remote.Controller is { } address ? _profiles.For(address)?.Name : null;

    public DeviceProfile? PhoneToStop => Remote.PhoneToStop is { } address ? _profiles.For(address) : null;

    public string? OwnAddress
    {
        get
        {
            if (_port.Network is not { } network) return null;
            var address = _instance.Network.Bind.Equals(IPAddress.Loopback) ? IPAddress.Loopback : LanAddress();
            return address is null ? null : network.Port == PcDiscovery.Port ? $"{address}" : $"{address}:{network.Port}";
        }
    }

    public event Action? Changed;
    public event Action<IReadOnlyList<string>>? SentTo;

    public async Task StartAsync()
    {
        _ = StartFilesAsync();
        await SwitchAsync();
    }

    public void SetOn(bool on)
    {
        _instance.Write(OnValue, on ? 1 : 0);
        IsOn = on;
        Changed?.Invoke();
        _ = SwitchAsync();
    }

    public void SetSharesFiles(bool shares)
    {
        _instance.Write(FilesValue, shares ? 1 : 0);
        Files.SetOn(shares);
        _menu.SetOn(shares);
    }

    public void SetManages(bool manages)
    {
        _instance.Write(ManageValue, manages ? 1 : 0);
        TurnManaging(manages);
    }

    public void SetShowsPhotos(bool shows)
    {
        _instance.Write(PhotosValue, shows ? 1 : 0);
        TurnPhotos(shows);
        Changed?.Invoke();
    }

    private void TurnPhotos(bool on)
    {
        ShowsPhotos = on;
        Looks.SetOn(on);
    }

    private void TurnManaging(bool on)
    {
        Manager.SetOn(on);
        Managed.SetOn(on);
    }

    private void TurnFilesOn()
    {
        Files.SetOn(true);
        try
        {
            _menu.SetOn(true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            _report(new(MessageId.PreferenceFailed, error.Message));
        }
    }

    public void SetReceivingFolder(string folder)
    {
        _instance.Write(FolderValue, folder);
        ReceivingFolder = folder;
        Changed?.Invoke();
    }

    public void SetPairingOpen(bool open)
    {
        _pairingOpen = open;
        if (_port.Network is { } network) network.PairingOpen = open;
    }

    public bool IsUnreachable(string address) => _port.Network?.IsUnreachable(address) ?? false;

    public async Task PairAsync(string? address, string? typed)
    {
        if (_port.Network is not { } network || _pairing is not null || IsRefusedWhileControlled()) return;
        string host;
        int port;
        var expected = address is not null && DeviceProfile.IsPcAddress(address) ? DeviceProfile.PcIdOf(address) : null;
        if (expected is not null)
        {
            if (Nearby.FirstOrDefault(pc => pc.Id == expected) is not { } nearby) return;
            (host, port) = (nearby.Host, nearby.Port);
        }
        else if (!PcNetwork.TryParseHost(typed ?? "", out host, out port))
        {
            _report(new(MessageId.PcAddressWrong));
            return;
        }

        using var cancel = new CancellationTokenSource();
        lock (_gate) _pairing = cancel;
        Changed?.Invoke();
        var result = PairingResult.Failed;
        try
        {
            result = await network.PairAsync(host, port, expected, cancel.Token);
        }
        finally
        {
            lock (_gate) _pairing = null;
            EndPairing(result, host);
        }
    }

    public void ConfirmPairing(string digits)
    {
        if (IsRefusedWhileControlled()) return;
        lock (_gate)
            if (_question?.Digits == digits) _answer?.TrySetResult(true);
    }

    public void CancelPairing()
    {
        lock (_gate)
        {
            _answer?.TrySetResult(false);
            _ = _pairing?.CancelAsync();
            _question = null;
        }
        _port.Network?.CancelAcceptedPairing();
        Changed?.Invoke();
    }

    public void TellPosition(string address)
    {
        if (_profiles.For(address) is not { IsPc: true, IsPhone: false, Approved: true, Edge: { } edge }) return;
        _ = _port.SendAsync(address, PcMessageType.Place, new[] { (byte)ScreenLayout.Opposite(edge) })
            .ContinueWith(sent => sent.Exception, TaskScheduler.Default);
    }

    public void CloseLinks()
    {
        lock (_gate) _disposed = true;
        Manager.Dispose();
        Managed.Dispose();
        Notices.Dispose();
        Looks.Dispose();
        Close();
    }

    public void Dispose()
    {
        lock (_gate) _disposed = true;
        CancelPairing();
        Remote.Dispose();
        Sharing.Dispose();
        _menu.Dispose();
        Files.Dispose();
        Manager.Dispose();
        Managed.Dispose();
        Notices.Dispose();
        Looks.Dispose();
        _switching.Wait(TimeSpan.FromSeconds(2));
        Close();
    }

    private async Task StartFilesAsync()
    {
        if (!_instance.ReadSwitch(FilesValue)) return;
        await Task.Run(() => DeleteLeftovers(ReceivingFolder));
        if (!_disposed && _instance.ReadSwitch(FilesValue)) TurnFilesOn();
    }

    private static void DeleteLeftovers(string folder)
    {
        try
        {
            ReceivedFiles.DeleteLeftovers(folder);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return;
        }
    }

    private bool GivesWayTo(string address) =>
        _port.Network is { } network && _profiles.For(address) is { } profile
        && _entrance.GivesWayTo(address, profile.IsPhone ? DeviceKind.Phone : DeviceKind.Pc, DeviceProfile.PcAddress(network.Id));

    private Task SwitchAsync() => _switching = SwitchAfterAsync(_switching);

    private async Task SwitchAfterAsync(Task previous)
    {
        await previous.ConfigureAwait(false);
        try
        {
            await Task.Run(() =>
            {
                if (IsOn && _port.Network is null) Open();
                else if (!IsOn) Close();
            }).ConfigureAwait(false);
            HasFailed = false;
        }
        catch (Exception error)
        {
            Close();
            IsOn = false;
            HasFailed = true;
            _report(new(MessageId.LinkStartFailed, error.Message));
        }
        Changed?.Invoke();
    }

    private void Open()
    {
        _identity = PcIdentity.Open(Path.Combine(_instance.DataFolder, CertificateFile), _instance.KeyName);
        var network = new PcNetwork(_identity, Environment.MachineName, _profiles, _instance.Network)
        {
            Confirm = ConfirmAsync, PairingOpen = _pairingOpen
        };
        network.Notice += _report;
        network.NearbyChanged += () => Changed?.Invoke();
        network.PairingEnded += EndPairing;
        lock (_gate)
        {
            if (_disposed)
            {
                network.Dispose();
                return;
            }
            _port.Use(network);
        }
        network.Start();
    }

    private void Close()
    {
        CancelPairing();
        var network = _port.Network;
        _port.Use(null);
        network?.Dispose();
        _identity?.Dispose();
        _identity = null;
    }

    private async Task<bool> ConfirmAsync(string name, string digits, CancellationToken ended)
    {
        if (IsRefusedWhileControlled()) return false;
        var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            _answer = answer;
            _question = new(name, digits, Answered: false);
        }
        Changed?.Invoke();
        using var registration = ended.Register(() => answer.TrySetResult(false));
        var isSame = await answer.Task.ConfigureAwait(false);
        lock (_gate)
        {
            if (_answer != answer) return false;
            _answer = null;
            _question = isSame ? new(name, digits, Answered: true) : null;
        }
        Changed?.Invoke();
        return isSame;
    }

    private bool IsRefusedWhileControlled()
    {
        if (!Remote.IsGuarded) return false;
        _report(new(MessageId.NotWhileControlled));
        return true;
    }

    private void EndPairing(PairingResult result, string name)
    {
        if (result != PairingResult.Cancelled)
        {
            _question = null;
            _report(result == PairingResult.Paired ? new(MessageId.PcPaired) : new(MessageId.PcPairFailed, name));
        }
        Changed?.Invoke();
    }

    private static IPAddress? LanAddress()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(network => network.OperationalStatus == OperationalStatus.Up)
                .Select(network => network.GetIPProperties())
                .Where(network => network.GatewayAddresses.Any(gateway => gateway.Address.AddressFamily == AddressFamily.InterNetwork))
                .SelectMany(network => network.UnicastAddresses).Select(unicast => unicast.Address)
                .FirstOrDefault(address => address.AddressFamily == AddressFamily.InterNetwork);
        }
        catch (NetworkInformationException)
        {
            return null;
        }
    }
}
