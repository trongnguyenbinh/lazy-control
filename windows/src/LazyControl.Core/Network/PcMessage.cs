using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LazyControl.Core;

public enum PcMessageType : byte
{
    Hello = 1,
    PairHash = 2,
    PairNumber = 3,
    PairConfirm = 4,
    Alive = 5,
    Enter = 6,
    EnterReply = 7,
    Leave = 8,
    Report = 9,
    Edge = 10,
    TakeBack = 11,
    Blocked = 12,
    Place = 13,
    Text = 14,
    Picture = 15,
    FilesOn = 16,
    Offer = 17,
    OfferState = 18,
    List = 19,
    Items = 20,
    Read = 21,
    Bytes = 22,
    ReadFailed = 23,
    ManageState = 24,
    Manage = 25,
    ManageReply = 26,
    ControlState = 27,
    Write = 28,
    ClipboardOn = 29,
    NoticesOn = 30,
    Notice = 31,
    NoticeGone = 32,
    NoticeAct = 33,
    NoticeDone = 34,
    PlayingOn = 35,
    Playing = 36,
    PlayingAct = 37,
    ImageAsk = 38,
    Image = 39,
    Share = 40,
    ScreenState = 41,
    SourcesAsk = 42,
    Sources = 43,
    Watch = 44,
    WatchState = 45,
    WatchEnd = 46,
    Frame = 47,
    FrameShown = 48,
    FrameAsk = 49,
    Point = 50,
    TerminalState = 51,
    TerminalOpen = 52,
    TerminalReply = 53,
    TerminalInput = 54,
    TerminalOutput = 55,
    TerminalTaken = 56,
    TerminalSize = 57,
    TerminalClose = 58,
    TerminalEnded = 59,
    ContentState = 60,
    ContentOn = 61,
    ContentAsk = 62,
    ContentPage = 63,
    ContentFailed = 64,
    ContentCancel = 65,
    PictureAsk = 66,
    PictureGiven = 67,
    ContentChanged = 68,
    ContentAct = 69,
    ContentDone = 70
}

public readonly record struct PcMessage(PcMessageType Type, byte[] Content)
{
    public const int MaxText = 1_048_576;
    public const int MaxPicture = 10_485_760;
    private const int HeaderSize = 5;
    private const int MaxUnknown = 65_536;
    private const byte ChangedPhotos = 1;

    public bool AsFlag => Content[0] switch
    {
        0 => false,
        1 => true,
        _ => throw new InvalidDataException($"{Type} is neither 0 nor 1.")
    };

    public ScreenEdge AsEdge => Enum.IsDefined((ScreenEdge)Content[0])
        ? (ScreenEdge)Content[0]
        : throw new InvalidDataException($"{Content[0]} is not an edge.");

    public double AsFraction => BinaryPrimitives.ReadDoubleLittleEndian(Content) is >= 0 and <= 1 and var fraction
        ? fraction
        : throw new InvalidDataException("The position on the edge is outside 0 to 1.");

    public (byte Id, byte[] Report) AsReport => Content.Length - 1 == ReportSize(Content[0])
        ? (Content[0], Content[1..])
        : throw new InvalidDataException("The report has the wrong number or length.");

    public PcEnter AsEnter => PcJson.Read<PcEnter>(Content) is
        { Fraction: >= 0 and <= 1 } enter && (enter.Edge is not { } edge || Enum.IsDefined((ScreenEdge)edge))
        ? enter
        : throw new InvalidDataException("The enter message is not valid.");

    public bool IsOnlyForPcs => Type is PcMessageType.Place or >= PcMessageType.Share and <= PcMessageType.Point || IsTerminal
        || Type == PcMessageType.Offer && AsOffer.Kind is FileOfferKind.Copy or FileOfferKind.Drag;

    public FileOfferMessage AsOffer => PcJson.Read<FileOfferMessage>(Content).Checked();

    public FileStateMessage AsOfferState => PcJson.Read<FileStateMessage>(Content).Checked();

    public FileListRequest AsList => PcJson.Read<FileListRequest>(Content).Checked();

    public FileItems AsItems => PcJson.Read<FileItems>(Content).Checked();

    public FileReadRequest AsRead => FileReadRequest.Read(Content);

    public FileAnswer AsBytes => FileAnswer.Read(Content);

    public FileReadFailure AsReadFailed => FileReadFailure.Read(Content);

    public ManageState AsManageState => PcJson.Read<ManageState>(Content).Checked();

    public ManageCommand AsManage => PcJson.Read<ManageCommand>(Content).Checked();

    public ManageReply AsManageReply => PcJson.Read<ManageReply>(Content).Checked();

    public PhoneControl AsControlState => PcJson.Read<PhoneControl>(Content).Checked();

    public ShareOffer? AsShare => ShareMessage.Parse(Content);

    public ScreenAccess AsScreenState => ScreenMessage.ReadAccess(Content);

    public SourceKind AsSourcesAsk => ScreenMessage.ReadKind(Content);

    public SourceList AsSources => ScreenMessage.ReadSources(Content);

    public WatchRequest AsWatch => ScreenMessage.ReadWatch(Content);

    public ViewState AsWatchState => ScreenMessage.ReadView(Content);

    public uint AsView => ScreenMessage.ReadNumber(Content);

    public ScreenFrame AsFrame => ScreenMessage.ReadFrame(Content);

    public (uint View, uint Number) AsFrameShown => ScreenMessage.ReadShown(Content);

    public ScreenPoint AsPoint => ScreenMessage.ReadPoint(Content);

    public bool IsTerminal => Type is >= PcMessageType.TerminalState and <= PcMessageType.TerminalEnded;

    public TerminalOffer AsTerminalState => TerminalMessage.ReadState(Content);

    public TerminalRequest AsTerminalOpen => TerminalMessage.ReadOpen(Content);

    public TerminalReply AsTerminalReply => TerminalMessage.ReadReply(Content);

    public TerminalBytes AsTerminalInput => TerminalMessage.ReadInput(Content);

    public TerminalBytes AsTerminalOutput => TerminalMessage.ReadOutput(Content);

    public TerminalTaken AsTerminalTaken => TerminalMessage.ReadTaken(Content);

    public TerminalSize AsTerminalSize => TerminalMessage.ReadSize(Content);

    public int AsTerminalClose => TerminalMessage.ReadNumber(Content);

    public TerminalEnding AsTerminalEnded => TerminalMessage.ReadEnded(Content);

    public bool IsContent => Type is >= PcMessageType.ContentState and <= PcMessageType.ContentDone;

    public ContentState AsContentState => ContentState.Read(Content);

    public int AsContentOn => ContentMessage.LookOf(Content);

    public ContentAsk AsContentAsk => ContentAsk.Read(Content);

    public ContentPage AsContentPage => ContentPage.Read(Content);

    public ContentFailure AsContentFailed => ContentFailure.Read(Content);

    public int AsContentCancel => ContentMessage.RequestOf(Content);

    public PictureAsk AsPictureAsk => PictureAsk.Read(Content);

    public PictureGiven AsPictureGiven => PictureGiven.Read(Content);

    public bool AreChangedPhotos => Content[0] == ChangedPhotos;

    public ContentAct AsContentAct => ContentAct.Read(Content);

    public ContentDone AsContentDone => ContentDone.Read(Content);

    public string AsWrite => PhoneText.Read(Content);

    public DeviceNotice AsNotice => DeviceNotice.Read(Content);

    public int AsNoticeGone => BinaryPrimitives.ReadInt32LittleEndian(Content) is >= 0 and var id
        ? id
        : throw new InvalidDataException("The number of the notification is outside its range.");

    public NoticeAct AsNoticeAct => NoticeAct.Read(Content);

    public NoticeDone AsNoticeDone => NoticeDone.Read(Content);

    public Playing AsPlaying => Playing.Read(Content);

    public PlayingAct AsPlayingAct => PlayingAct.Read(Content);

    public string AsImageAsk => SmallPicture.NameFrom(Content);

    public (string Name, byte[] Png) AsImage => SmallPicture.Read(Content);

    public override string ToString() => Type.ToString();

    public static byte[] Flag(bool isOn) => [isOn ? (byte)1 : (byte)0];

    public static byte[] Number(int number)
    {
        var content = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(content, number);
        return content;
    }

    public static byte[] Fraction(double fraction)
    {
        var content = new byte[sizeof(double)];
        BinaryPrimitives.WriteDoubleLittleEndian(content, fraction);
        return content;
    }

    public static byte[] Pack(PcMessageType type, ReadOnlySpan<byte> content)
    {
        if (!Enum.IsDefined(type) || !Fits(type, content.Length))
            throw new InvalidDataException($"{type} cannot hold {content.Length} bytes.");
        var message = new byte[HeaderSize + content.Length];
        BinaryPrimitives.WriteInt32LittleEndian(message, content.Length);
        message[HeaderSize - 1] = (byte)type;
        content.CopyTo(message.AsSpan(HeaderSize));
        return message;
    }

    public static async Task<PcMessage> ReadAsync(Stream stream, CancellationToken cancellationToken,
        PcMessageType? expected = null)
    {
        var header = new byte[HeaderSize];
        while (true)
        {
            await stream.ReadExactlyAsync(header, cancellationToken).ConfigureAwait(false);
            var size = BinaryPrimitives.ReadUInt32LittleEndian(header);
            var type = (PcMessageType)header[HeaderSize - 1];
            if (!Fits(type, size)) throw new InvalidDataException($"{type} with {size} bytes is not allowed.");
            if (expected is not null && Enum.IsDefined(type) && type != expected)
                throw new InvalidDataException($"{type} came instead of {expected}.");
            var content = new byte[size];
            await stream.ReadExactlyAsync(content, cancellationToken).ConfigureAwait(false);
            if (Enum.IsDefined(type)) return new PcMessage(type, content).Checked();
        }
    }

    private PcMessage Checked()
    {
        _ = Type switch
        {
            PcMessageType.Enter => (object)AsEnter,
            PcMessageType.Edge => AsFraction,
            PcMessageType.Report => AsReport,
            PcMessageType.Place => AsEdge,
            PcMessageType.EnterReply or PcMessageType.Blocked or PcMessageType.FilesOn or PcMessageType.ClipboardOn
                or PcMessageType.NoticesOn or PcMessageType.PlayingOn => AsFlag,
            PcMessageType.Offer => AsOffer,
            PcMessageType.OfferState => AsOfferState,
            PcMessageType.List => AsList,
            PcMessageType.Items => AsItems,
            PcMessageType.Read => AsRead,
            PcMessageType.ReadFailed => AsReadFailed,
            PcMessageType.ManageState => AsManageState,
            PcMessageType.Manage => AsManage,
            PcMessageType.ManageReply => AsManageReply,
            PcMessageType.ControlState => AsControlState,
            PcMessageType.Write => AsWrite,
            PcMessageType.Notice => AsNotice,
            PcMessageType.NoticeGone => AsNoticeGone,
            PcMessageType.NoticeAct => AsNoticeAct,
            PcMessageType.NoticeDone => AsNoticeDone,
            PcMessageType.Playing => AsPlaying,
            PcMessageType.PlayingAct => AsPlayingAct,
            PcMessageType.Image => AsImage,
            PcMessageType.Share => AsShare ?? (object)Type,
            PcMessageType.ScreenState => AsScreenState,
            PcMessageType.SourcesAsk => AsSourcesAsk,
            PcMessageType.Sources => AsSources,
            PcMessageType.Watch => AsWatch,
            PcMessageType.WatchState => AsWatchState,
            PcMessageType.WatchEnd or PcMessageType.FrameAsk => AsView,
            PcMessageType.Frame => AsFrame,
            PcMessageType.FrameShown => AsFrameShown,
            PcMessageType.Point => AsPoint,
            _ when IsTerminal => TerminalMessage.Read(Type, Content),
            _ when IsContent => ContentMessage.Read(Type, Content),
            _ => Type
        };
        return this;
    }

    private static int ReportSize(byte id) => id switch
    {
        Hid.KeyboardId => 8,
        Hid.MouseId => 7,
        Hid.ConsumerId => 2,
        _ => throw new InvalidDataException($"Report {id} is not known.")
    };

    private static bool Fits(PcMessageType type, long size) => type switch
    {
        0 => false,
        PcMessageType.Hello => size <= 1024,
        PcMessageType.PairHash or PcMessageType.PairNumber => size == 32,
        PcMessageType.PairConfirm or PcMessageType.Alive or PcMessageType.Leave or PcMessageType.TakeBack => size == 0,
        PcMessageType.Enter => size <= 256,
        PcMessageType.EnterReply or PcMessageType.Blocked or PcMessageType.Place or PcMessageType.FilesOn
            or PcMessageType.ClipboardOn or PcMessageType.NoticesOn or PcMessageType.PlayingOn or PcMessageType.SourcesAsk => size == 1,
        PcMessageType.Report => size is > 0 and <= 9,
        PcMessageType.Edge => size == 8,
        PcMessageType.Text => size <= MaxText,
        PcMessageType.Picture => size <= MaxPicture,
        PcMessageType.Offer => size <= 4096,
        PcMessageType.OfferState => size <= 128,
        PcMessageType.List => size <= 256,
        PcMessageType.Items => size <= FileItems.MaxSize,
        PcMessageType.Read => size == FileReadRequest.Size,
        PcMessageType.Bytes => size is > FileAnswer.HeaderSize and <= FileAnswer.HeaderSize + FileReadRequest.MaxLength,
        PcMessageType.ReadFailed => size == FileReadFailure.Size,
        PcMessageType.ManageState => size <= 1024,
        PcMessageType.Share => size <= ShareMessage.MaxSize,
        PcMessageType.Notice => size <= DeviceNotice.MaxSize,
        PcMessageType.NoticeGone => size == sizeof(int),
        PcMessageType.NoticeAct => size <= NoticeAct.MaxSize,
        PcMessageType.NoticeDone => size == NoticeDone.Size,
        PcMessageType.Playing => size <= Playing.MaxSize,
        PcMessageType.PlayingAct => size <= PlayingAct.MaxSize,
        PcMessageType.ImageAsk => size == SmallPicture.NameSize,
        PcMessageType.Image => size is > SmallPicture.NameSize and <= SmallPicture.MaxSize,
        PcMessageType.ScreenState => size <= ScreenMessage.MaxState,
        PcMessageType.Sources => size <= ScreenMessage.MaxSources,
        PcMessageType.Watch or PcMessageType.WatchState => size <= ScreenMessage.MaxView,
        PcMessageType.WatchEnd or PcMessageType.FrameAsk => size == sizeof(uint),
        PcMessageType.Frame => size is > ScreenMessage.FrameHeader and <= ScreenMessage.MaxFrame,
        PcMessageType.FrameShown or PcMessageType.Point => size == ScreenMessage.MarkSize,
        PcMessageType.Manage => size <= 256,
        PcMessageType.ManageReply or PcMessageType.ControlState => size <= 128,
        PcMessageType.Write => size is > 0 and <= PhoneText.MaxSize,
        >= PcMessageType.TerminalState and <= PcMessageType.TerminalEnded => TerminalMessage.Fits(type, size),
        >= PcMessageType.ContentState and <= PcMessageType.ContentDone => ContentMessage.Fits(type, size),
        _ => size <= MaxUnknown
    };
}

public sealed record PcEnter(int? Edge, double Fraction);

[JsonConverter(typeof(JsonStringEnumConverter<PcPurpose>))]
public enum PcPurpose
{
    [JsonStringEnumMemberName("pair")] Pair,
    [JsonStringEnumMemberName("session")] Session,
    [JsonStringEnumMemberName("data")] Data,
    [JsonStringEnumMemberName("files")] Files,
    [JsonStringEnumMemberName("screen")] Screen,
    [JsonStringEnumMemberName("content")] Content
}

public sealed record PcHello(int Version, string Name, PcPurpose Purpose, string Session, DeviceKind Kind = DeviceKind.Pc)
{
    public const int CurrentVersion = 4;
    public const int FilesVersion = 2;
    public const int ManageVersion = 3;
    public const int PhoneVersion = 4;
    public const int ShareVersion = 4;
    public const int NoticesVersion = 4;
    public const int ScreenVersion = 4;
    public const int OldestVersion = 1;
    public const int ContentVersion = 4;
    private const int SessionLength = 32;

    [JsonConverter(typeof(LookConverter))]
    public int? Look { get; init; }

    public static PcHello Read(PcMessage message)
    {
        if (message.Type != PcMessageType.Hello) throw new InvalidDataException($"{message.Type} came before hello.");
        var hello = PcJson.Read<PcHello>(message.Content);
        if (hello is not { Version: >= OldestVersion, Name: not null, Session: not null } || !Enum.IsDefined(hello.Purpose)
            || (hello.Purpose == PcPurpose.Pair ? hello.Session.Length != 0 : !IsSession(hello.Session))
            || hello is { Purpose: PcPurpose.Content, Look: not >= 1 })
            throw new InvalidDataException("The hello message is not valid.");
        return hello;
    }

    private static bool IsSession(string text) => text.Length == SessionLength && text.All(char.IsAsciiHexDigitLower);
}

public static class PcJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static byte[] Write<T>(T value) => JsonSerializer.SerializeToUtf8Bytes(value, Options);

    public static T Read<T>(ReadOnlySpan<byte> json)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, Options) ?? throw new InvalidDataException("The content is empty.");
        }
        catch (JsonException error)
        {
            throw new InvalidDataException("The content is not valid.", error);
        }
    }
}
