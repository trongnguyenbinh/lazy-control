using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;

namespace LazyControl.Core;

public sealed record ClipboardContent
{
    private const ulong MaxPixels = 64_000_000;
    private static readonly UTF8Encoding StrictText = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private ClipboardContent(PcMessageType type, byte[] bytes, string? text, bool fits)
    {
        Fits = fits;
        Type = type;
        Bytes = bytes;
        Text = text;
    }

    public PcMessageType Type { get; }
    public byte[] Bytes { get; }
    public string? Text { get; }
    public bool Fits { get; }

    public static ClipboardContent? OfText(string text)
    {
        if (text.Length == 0) return null;
        var bytes = Encoding.UTF8.GetBytes(text);
        return new(PcMessageType.Text, bytes, text, bytes.Length <= PcMessage.MaxText);
    }

    public static ClipboardContent? OfPicture(byte[] png) => PixelsOf(png) is > 0 and var pixels
        ? new(PcMessageType.Picture, png, null, pixels <= MaxPixels && png.Length <= PcMessage.MaxPicture)
        : null;

    public static ClipboardContent Read(PcMessage message)
    {
        try
        {
            var content = message.Type == PcMessageType.Text ? OfText(StrictText.GetString(message.Content)) : OfPicture(message.Content);
            return content is { Fits: true } ? content : throw new InvalidDataException($"The {message.Type} is empty or not valid.");
        }
        catch (DecoderFallbackException)
        {
            throw new InvalidDataException("The text is not UTF-8.");
        }
    }

    public override string ToString() => $"{Type}, {Bytes.Length} bytes";

    private static ulong PixelsOf(ReadOnlySpan<byte> png) => PngHeader.SizeOf(png) is var (width, height) ? (ulong)width * height : 0;
}

public static class ClipboardFormats
{
    public const string Received = "LazyControl.Received";
    public const string CloudUpload = "CanUploadToCloudClipboard";
    public const string NoMonitoring = "ExcludeClipboardContentFromMonitorProcessing";
    private const string History = "CanIncludeInClipboardHistory";
    private static readonly string[] Private = [Received, NoMonitoring, "Clipboard Viewer Ignore"];

    public static bool MayShare(Func<string, bool> has, Func<string, byte[]?> read) =>
        !Private.Any(has) && !new[] { CloudUpload, History }.Any(format => has(format) && !IsAllowed(read(format)));

    private static bool IsAllowed(byte[]? value) => value is { Length: >= sizeof(int) } && BinaryPrimitives.ReadInt32LittleEndian(value) != 0;
}

public sealed class ClipboardSharing : IDisposable
{
    private readonly IPcPort _port;
    private readonly DeviceProfileStore _profiles;
    private readonly PhoneClipboards _phones;
    private readonly Dictionary<string, ClipboardContent?> _waiting = [];

    public ClipboardSharing(IPcPort port, DeviceProfileStore profiles)
    {
        _port = port;
        _profiles = profiles;
        _phones = new(port, profiles);
        port.Connected += Greet;
        port.Received += Handle;
        profiles.Changed += Update;
    }

    public bool IsOn => _phones.IsOn;

    public event Action<ClipboardContent, string>? Arrived;
    public event Action<StatusMessage>? Notice;

    public bool HasReceiver => _port.Devices.Any(device => MayReceive(device.Address));

    public void Copied(ClipboardContent content)
    {
        var receivers = _port.Devices.Select(device => device.Address).Where(MayReceive).ToList();
        if (receivers.Count == 0) return;
        if (!content.Fits)
        {
            Notice?.Invoke(new(MessageId.ClipboardTooLarge));
            return;
        }
        foreach (var address in receivers)
        {
            lock (_waiting)
            {
                var isSending = _waiting.ContainsKey(address);
                _waiting[address] = content;
                if (isSending) continue;
            }
            _ = Task.Run(() => SendWaitingAsync(address));
        }
    }

    public void SetOn(bool on)
    {
        _phones.SetOn(on);
        DropUnwanted();
    }

    public void Dispose()
    {
        _port.Connected -= Greet;
        _port.Received -= Handle;
        _profiles.Changed -= Update;
        _phones.Dispose();
    }

    private void Greet(string address, int version)
    {
        _phones.Greet(address, version);
        DropUnwanted();
    }

    private void Update()
    {
        _phones.Tell();
        DropUnwanted();
    }

    private void DropUnwanted()
    {
        lock (_waiting)
            foreach (var address in _waiting.Keys.Where(address => !MayReceive(address)).ToList()) _waiting[address] = null;
    }

    private async Task SendWaitingAsync(string address)
    {
        while (Take(address) is { } content)
        {
            if (!MayReceive(address)) continue;
            try
            {
                await _port.SendAsync(address, content.Type, content.Bytes).ConfigureAwait(false);
            }
            catch (Exception error) when (error is IOException or SocketException or ObjectDisposedException
                or OperationCanceledException or InvalidOperationException)
            {
                continue;
            }
        }
    }

    private ClipboardContent? Take(string address)
    {
        lock (_waiting)
        {
            var content = _waiting[address];
            if (content is null) _waiting.Remove(address);
            else _waiting[address] = null;
            return content;
        }
    }

    private void Handle(string address, PcMessage message)
    {
        if (message.Type == PcMessageType.ClipboardOn)
        {
            _phones.SetTakes(address, message.AsFlag);
            DropUnwanted();
        }
        if (message.Type is not (PcMessageType.Text or PcMessageType.Picture)) return;
        if (_profiles.For(address) is { Approved: true, SendsClipboard: true } profile && (IsOn || !profile.IsPhone))
            Arrived?.Invoke(ClipboardContent.Read(message), address);
    }

    private bool MayReceive(string address) =>
        _profiles.For(address) is { Approved: true, ReceivesClipboard: true } profile && (!profile.IsPhone || _phones.MayGet(address));
}
