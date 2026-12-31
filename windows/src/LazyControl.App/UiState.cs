using System.IO;
using LazyControl.Core;

namespace LazyControl;

public sealed record UiScreen(string Name, int Left, int Top, int Width, int Height, IReadOnlyList<ScreenEdge> Edges);

public sealed record UiDevice(string Address, string Name, string State, bool Approved, bool Connected, bool Active,
    bool SwapCtrlCmd, bool ReverseScroll, double Speed, string? Monitor, ScreenEdge? Edge,
    bool IsPc, bool IsPhone, bool ControlsThisPc, bool SendsClipboard, bool ReceivesClipboard,
    bool SendsFiles, bool ReceivesFiles, bool ManagesThisPc, bool MouseOnly,
    bool ReceivesNotices, bool RepliesToNotices, bool SendsNotices, bool SeesPlaying,
    bool IsControlling, bool MayBeStopped, bool ControlStopped,
    IReadOnlyList<UiCandidate> Candidates, UiJoined? Joined)
{
    public static UiDevice From(AppHost host, KnownDevice device)
    {
        var profile = device.Network ?? device.Bluetooth!;
        var part = UiWay.Shown(device, host.Controller.Target, host.Controller.PartToEnter(device.Address) ?? profile);
        var phone = host.Pcs.Entrance.StateOf(device.Address);
        var isActive = device.Has(host.Controller.Target);
        var link = new UiLink(IsConnected(part.Address), isActive, host.Controller.IsBlocked,
            host.Pcs.IsUnreachable(part.Address), host.Pcs.IsOn, part.IsPhone ? phone : null);
        var isControlling = profile.IsPhone && host.Pcs.Remote.Controller == profile.Address;
        var state = isControlling ? host.Texts.Format("pill.controlled", device.Name) : host.Texts[StateKey(part, link)];
        return new(device.Address, device.Name, state, profile.Approved, link.IsConnected, link.IsActive,
            profile.SwapCtrlCmd, profile.ReverseScroll, profile.Speed, profile.Monitor, profile.Edge,
            profile.IsPc, profile.IsPhone, profile.ControlsThisPc, profile.SendsClipboard, profile.ReceivesClipboard,
            profile.SendsFiles, profile.ReceivesFiles, profile.ManagesThisPc, IsMouseOnly(profile, phone),
            profile.ReceivesNotices, profile.RepliesToNotices, profile.SendsNotices, profile.SeesPlaying,
            isControlling, profile.IsAllowedPhone, profile.IsStoppedPhone,
            UiCandidate.From(host.Profiles.CandidatesFor(device.Address), IsConnected, host.Texts),
            UiJoined.From(device, isActive, part, IsConnected, host.Texts));

        bool IsConnected(string address) => host.Devices.Any(candidate => candidate.Address == address);
    }

    public static bool IsMouseOnly(DeviceProfile profile, PhoneControl? phone) => profile.IsPhone && phone is not { Typing: true };

    public static string StateKey(DeviceProfile profile, UiLink link) =>
        !profile.Approved ? "device.new"
        : !link.IsConnected ? AwayKey(profile, link)
        : link.IsActive ? ActiveKey(profile, link)
        : profile.IsPhone && link.Phone is not { IsReady: true } ? link.Phone?.Known == PhoneState.Locked ? "device.phoneLocked" : "device.phoneOff"
        : profile.Edge is null ? "device.unplaced"
        : !profile.IsReady ? "device.uncalibrated"
        : "device.ready";

    private static string ActiveKey(DeviceProfile profile, UiLink link) =>
        profile.IsPhone && link.IsBlocked ? "device.phoneBlocked"
        : IsMouseOnly(profile, link.Phone) ? "device.phoneActive"
        : "device.active";

    private static string AwayKey(DeviceProfile profile, UiLink link) =>
        profile.IsPhone && link.IsOn ? "device.phoneOffline"
        : !profile.IsPhone && link.IsUnreachable ? "device.unreachable"
        : "device.offline";
}

public sealed record UiReturn(string? StopAddress, string Short, string Label, bool HasKey)
{
    public static UiReturn From(Texts texts, DeviceProfile? phone, bool isControlling)
    {
        if (phone is null) return new(null, texts["header.returnShort"], texts["tray.return"], true);
        var stop = texts.Format("remote.stop", phone.Name);
        return new(phone.Address, stop, stop, isControlling);
    }
}

public sealed record UiCandidate(string Address, string Name, string? Detail)
{
    private const int EndingLength = 4;

    public static IReadOnlyList<UiCandidate> From(IReadOnlyList<DeviceProfile> candidates, Func<string, bool> isConnected, Texts texts)
    {
        return candidates.Select(candidate => new UiCandidate(candidate.Address, candidate.Name, DetailOf(candidate))).ToList();

        string? DetailOf(DeviceProfile candidate)
        {
            var sameName = candidates.Where(other => string.Equals(other.Name, candidate.Name, StringComparison.OrdinalIgnoreCase)).ToList();
            if (sameName.Count == 1) return null;
            var state = isConnected(candidate.Address);
            return sameName.Count(other => isConnected(other.Address) == state) == 1
                ? texts[state ? "join.connected" : "device.offline"]
                : texts.Format("join.ending", candidate.Address[^Math.Min(EndingLength, candidate.Address.Length)..].ToUpperInvariant());
        }
    }
}

public sealed record UiJoined(DeviceWay Way, string Line, bool IsReachable, UiBluetoothPart Bluetooth)
{
    public static UiJoined? From(KnownDevice device, bool isActive, DeviceProfile part, Func<string, bool> isConnected, Texts texts) =>
        device is not { IsJoined: true, Bluetooth: { } bluetooth } ? null
        : new(device.Way, texts[UiWay.LineKey(isActive, part.IsPc ? DeviceWay.Network : DeviceWay.Bluetooth)],
            device.Parts.Any(own => isConnected(own.Address)),
            new(bluetooth.Address, bluetooth.Name, isConnected(bluetooth.Address), bluetooth.SwapCtrlCmd, bluetooth.ReverseScroll, bluetooth.Speed));
}

public sealed record UiBluetoothPart(string Address, string Name, bool Connected, bool SwapCtrlCmd, bool ReverseScroll, double Speed);

public sealed record UiLink(bool IsConnected, bool IsActive, bool IsBlocked, bool IsUnreachable, bool IsOn, PhoneControl? Phone);

public sealed record UiNearby(string Address, string Name, bool IsPhone);

public sealed record UiReceiver(string Address, string Name);

public sealed record UiPcs(bool On, bool SharesClipboard, bool KeepsClipboard, string? OwnAddress, bool Pairing, PairingQuestion? Question,
    IReadOnlyList<UiNearby> Nearby, UiNoticeSettings Notices, bool HasDisabledCable, bool ShowsPhotos);

public sealed record UiNoticeSettings(bool IsShared, bool ShowsPlayers, bool IsQuiet, NoticeAccess Access)
{
    public static UiNoticeSettings From(NoticeCenter notices) => new(notices.IsShared, notices.ShowsPlayers, notices.IsQuiet, notices.Access);
}

public sealed record UiAutomations(bool On, IReadOnlyList<UiAutomation> Rules)
{
    public static UiAutomations From(AppHost host) => new(host.Automations.IsOn, host.Automations.Rules.Select(rule => new UiAutomation(rule.Number, rule.When,
        rule.Device is null, rule.Device is { } device && host.Profiles.DeviceOf(device) is { IsApproved: true } known ? known.Name : null,
        rule.Do, rule.IsOn, rule.Ran)).ToList());
}

public sealed record UiAutomation(int Number, AutomationEvent When, bool IsForAll, string? Name, AutomationAction Do, bool IsOn, DateTimeOffset? Ran);

public sealed record UiFiles(bool On, string Folder, IReadOnlyList<UiReceiver> Receivers, IReadOnlyList<UiExchange> Exchanges,
    IReadOnlyList<UiShelved> Shelf, UiWaiting? Waiting)
{
    public string Type => "files";

    public static UiFiles From(AppHost host) => new(host.Pcs.Files.IsOn, host.Pcs.ReceivingFolder,
        host.Pcs.Files.Receivers.Select(receiver => new UiReceiver(receiver.Address, receiver.Name)).ToList(),
        host.Pcs.Files.Exchanges.Select(exchange => UiExchange.From(host, exchange)).ToList(),
        host.Pcs.Files.Shelf.Select(entry => new UiShelved(entry.Number, entry.Name, entry.Count, entry.IsFetching,
            entry.Address is { } address ? host.Profiles.For(address)?.Name ?? "" : null)).ToList(),
        host.WaitingFiles is { Count: > 0 } paths ? new(Path.GetFileName(Path.TrimEndingDirectorySeparator(paths[0])), paths.Count) : null);
}

public sealed record UiShelved(int Number, string Name, int Count, bool IsFetching, string? PcName);

public sealed record UiWaiting(string Name, int Count);

public sealed record UiExchange(int Number, string Name, int Count, string PcName, bool IsIncoming, FileExchangeState State, bool IsEnded,
    long DoneBytes, long TotalBytes, bool PausedHere, FileTransferProblem? Problem, IReadOnlyList<string> Missing, int MissingCount, int LeftOut, bool CanPause, bool HasFolder)
{
    private const int MaxMissing = 20;

    public static UiExchange From(AppHost host, FileExchangeInfo exchange) => new(exchange.Number, exchange.Name, exchange.Count,
        host.Profiles.For(exchange.Address)?.Name ?? "", exchange.IsIncoming, exchange.State, exchange.IsEnded, exchange.DoneBytes, exchange.TotalBytes,
        exchange.PausedHere, exchange.Problem, exchange.Missing.Take(MaxMissing).ToList(), exchange.Missing.Count, exchange.LeftOut, exchange.CanPause, exchange.HasFolder);
}

public sealed record UiManaged(bool On, IReadOnlyList<UiManagedPc> Pcs)
{
    public string Type => "managed";

    public static UiManaged From(AppHost host) => new(host.Pcs.Manager.IsOn,
        host.Profiles.All().Select(profile => UiManagedPc.From(profile, host.Pcs.Manager.For(profile.Address))).OfType<UiManagedPc>().ToList());
}

public sealed record UiManagedPc(string Address, string Name, bool CanWake, bool Waking, bool Connected, bool Allowed, int? Battery, bool? Charging, int? Volume, bool? Muted,
    bool CanSleep, bool Locked, bool Ringing, CountdownKind? Countdown, CountdownKind? OwnCountdown, bool CanRing, bool CanLock, bool CanPower, string? Hint)
{
    public static UiManagedPc? From(DeviceProfile profile, ManagedView? view) => view is null or { State: null, IsWaking: false, CanWake: false } ? null
        : new(profile.Address, profile.Name, view.CanWake, view.IsWaking, view.State is not null, view.State is { Allowed: true },
            view.State?.Battery, view.State?.Charging, view.State?.Volume, view.State?.Muted, view.State is { CanSleep: true },
            view.State is { Locked: true }, view.State is { Ringing: true }, view.State?.Countdown, view.OwnCountdown,
            MayRing(profile, view.State), MayLockOrEnd(profile, view.State), MayLockOrEnd(profile, view.State), HintKey(profile, view.State));

    private static bool MayRing(DeviceProfile profile, ManageState? state) =>
        state is { Allowed: true } && (profile.IsPhone || state is { Ringing: true } or { Volume: not null });

    private static bool MayLockOrEnd(DeviceProfile profile, ManageState? state) => state is { Allowed: true } && !profile.IsPhone;

    private static string? HintKey(DeviceProfile profile, ManageState? state) =>
        state is not { Allowed: false } ? null : profile.IsPhone ? "manage.phoneNotAllowed" : "manage.notAllowed";
}

public sealed record UiState(string Language, IReadOnlyList<string> Languages, IReadOnlyDictionary<string, string> Texts,
    string Theme, IReadOnlyList<string> FoldedGroups, string Version, string Status, bool IsBusy, UiReturn Return, string? Notice, bool StartsWithWindows, IReadOnlyList<double> Speeds,
    IReadOnlyList<UiScreen> Screens, IReadOnlyList<UiDevice> Devices, UiPcs Pcs, UiMouse Mouse, UiAutomations Automations)
{
    public string Type => "state";

    public static UiState From(AppHost host)
    {
        var devices = host.Devices.Select(device => host.Profiles.DeviceOf(device.Address) ?? new(new(device.Address, device.Name), null))
            .Concat(host.Profiles.Devices()).DistinctBy(device => device.Address)
            .Select(device => UiDevice.From(host, device)).Where(device => device.Approved || !device.IsPc).ToList();
        return new(
            host.Texts.Language,
            Core.Texts.Languages,
            host.Texts.Entries,
            host.Theme,
            host.FoldedGroups,
            typeof(UiState).Assembly.GetName().Version!.ToString(3),
            host.Status,
            host.IsBusy,
            UiReturn.From(host.Texts, host.PhoneToStop, host.ControllingPhone is not null),
            NoticeFor(host, devices.Count),
            host.StartsWithWindows,
            DeviceCommands.Speeds,
            host.Layout.Screens.Select(screen => ScreenFrom(host.Layout, screen)).ToList(),
            devices,
            PcsFrom(host),
            UiMouse.From(host),
            UiAutomations.From(host));
    }

    private static UiPcs PcsFrom(AppHost host) => new(host.Pcs.IsOn, host.Clipboard.IsShared, host.Clipboard.IsKept, host.Pcs.OwnAddress, host.Pcs.IsPairing,
        host.Pcs.Question, host.Pcs.Nearby.Select(pc => new UiNearby(DeviceProfile.PcAddress(pc.Id), pc.Name, pc.Kind == DeviceKind.Phone))
            .Where(pc => host.Profiles.For(pc.Address) is not { Approved: true }).ToList(), UiNoticeSettings.From(host.Notices), host.Cable.IsDisabled, host.Pcs.ShowsPhotos);

    private static string? NoticeFor(AppHost host, int devices) =>
        host.Profiles.IsIncomplete ? host.Texts["devices.incomplete"]
        : devices == 0 ? host.Texts["devices.empty"]
        : host.MissesWindowsEnd ? host.Texts["app.windowsEndMissed"]
        : null;

    private static UiScreen ScreenFrom(ScreenLayout layout, ScreenRect screen) => new(
        screen.Name, screen.Left, screen.Top, screen.Width, screen.Height,
        Enum.GetValues<ScreenEdge>().Where(edge => layout.IsOuter(screen.Name, edge)).ToList());
}
