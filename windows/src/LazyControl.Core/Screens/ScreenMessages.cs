using System.Buffers.Binary;
using System.Text.Json;

namespace LazyControl.Core;

public enum ScreenAccess { Off, Locked, Ready }

public enum SourceKind : byte { Screens = 0, Windows = 1 }

public enum ViewStatus { Live, Paused, Ended }

public enum ViewReason { Locked, Minimized, Closed, Refused, Stopped, Busy, Failed }

public sealed record ScreenSource(uint Id, string Name, int Width, int Height)
{
    public override string ToString() => $"{Id}, {Width}x{Height}";
}

public sealed record SourceList(SourceKind Kind, IReadOnlyList<ScreenSource> Items);

public sealed record WatchRequest(uint View, uint Source, int Width, int Height, int Rate, int Bits, bool Restore = false)
{
    private const int MinWidth = 320, MaxWidth = 3840;
    private const int MinHeight = 240, MaxHeight = 2160;
    private const int MaxRate = 60;
    private const int MinBits = 1000, MaxBits = 40_000;

    public bool HasValidLimits => Width is >= MinWidth and <= MaxWidth && Height is >= MinHeight and <= MaxHeight
        && Rate is >= 1 and <= MaxRate && Bits is >= MinBits and <= MaxBits;

    public bool Allows(int width, int height) => width >= 1 && width <= Width && height >= 1 && height <= Height;
}

public sealed record ViewState(uint View, ViewStatus Status, int Width = 0, int Height = 0, bool IsSoftware = false, ViewReason? Reason = null);

public readonly record struct ScreenFrame(uint View, uint Number, bool IsAlone, byte[] Picture)
{
    public const int MaxPicture = ScreenMessage.MaxFrame - ScreenMessage.FrameHeader;

    public override string ToString() => $"{View}/{Number}, {Picture.Length} bytes";
}

public readonly record struct ScreenPoint(uint View, ushort Left, ushort Top);

public static class ScreenMessage
{
    public const int MaxState = 128;
    public const int MaxSources = 32_768;
    public const int MaxView = 256;
    public const int MaxFrame = 4_194_304;
    public const int FrameHeader = 9;
    public const int MarkSize = 8;
    private const int NumberSize = 4;
    private const int TopAt = 6;
    private const int MaxScreens = 16;
    private const int MaxWindows = 64;
    private const int MaxSourceSide = 65_535;
    private const int MaxLiveWidth = 3840;
    private const int MaxLiveHeight = 2160;
    private const string NoName = "?";

    public static byte[] Write(ScreenAccess state) => PcJson.Write(new StateFields(NameOf(state)));

    public static ScreenAccess ReadAccess(byte[] content) => ValueOf<ScreenAccess>(TextOf(ObjectOf(content), "state")) ?? ScreenAccess.Off;

    public static SourceKind ReadKind(byte[] content) => Enum.IsDefined((SourceKind)content[0]) ? (SourceKind)content[0] : throw Invalid();

    public static byte[] Write(SourceList list) => PcJson.Write(new ListFields(NameOf(list.Kind), list.Items));

    public static SourceList ReadSources(byte[] content)
    {
        var fields = ObjectOf(content);
        var kind = ValueOf<SourceKind>(TextOf(fields, "kind")) ?? throw Invalid();
        if (!fields.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array || items.GetArrayLength() > MaxItems(kind))
            throw Invalid();
        var sources = items.EnumerateArray().Select(ReadSource).ToList();
        return sources.DistinctBy(source => source.Id).Count() == sources.Count ? new(kind, sources) : throw Invalid();
    }

    public static ScreenSource? SourceFor(uint id, string name, int width, int height) => IsSide(width) && IsSide(height)
        ? new(id, RemoteDevice.FromReportedName(NoName, name).Name, width, height)
        : null;

    public static int MaxItems(SourceKind kind) => kind == SourceKind.Screens ? MaxScreens : MaxWindows;

    public static byte[] Write(WatchRequest request) => PcJson.Write(new WatchFields(request.View, request.Source, request.Width,
        request.Height, request.Rate, request.Bits, request.Restore));

    public static WatchRequest ReadWatch(byte[] content)
    {
        var fields = ObjectOf(content);
        var request = new WatchRequest(IdOf(fields, "view"), IdOf(fields, "source"), NumberOf(fields, "width"), NumberOf(fields, "height"),
            NumberOf(fields, "rate"), NumberOf(fields, "bits"), fields.TryGetProperty("restore", out _) && FlagOf(fields, "restore"));
        return request.HasValidLimits ? request : throw Invalid();
    }

    public static byte[] Write(ViewState state) => PcJson.Write(state.Status == ViewStatus.Live
        ? new ViewFields(state.View, NameOf(state.Status), state.Width, state.Height, state.IsSoftware)
        : new ViewFields(state.View, NameOf(state.Status), Reason: NameOf(state.Reason ?? ViewReason.Failed)));

    public static ViewState ReadView(byte[] content)
    {
        var fields = ObjectOf(content);
        var view = IdOf(fields, "view");
        var status = ValueOf<ViewStatus>(TextOf(fields, "state"));
        if (status is null) return new(view, ViewStatus.Ended, Reason: ViewReason.Failed);
        if (status != ViewStatus.Live) return new(view, status.Value, Reason: ReasonOf(fields));
        var state = new ViewState(view, ViewStatus.Live, NumberOf(fields, "width"), NumberOf(fields, "height"), FlagOf(fields, "software"));
        return state is { Width: >= 1 and <= MaxLiveWidth, Height: >= 1 and <= MaxLiveHeight } ? state : throw Invalid();
    }

    public static byte[] WriteNumber(uint view)
    {
        var content = new byte[NumberSize];
        BinaryPrimitives.WriteUInt32LittleEndian(content, view);
        return content;
    }

    public static uint ReadNumber(ReadOnlySpan<byte> content) =>
        BinaryPrimitives.ReadUInt32LittleEndian(content) is > 0 and var number ? number : throw Invalid();

    public static byte[] Write(ScreenFrame frame)
    {
        var content = new byte[FrameHeader + frame.Picture.Length];
        WriteMark(content, frame.View, frame.Number);
        content[MarkSize] = frame.IsAlone ? (byte)1 : (byte)0;
        frame.Picture.CopyTo(content, FrameHeader);
        return content;
    }

    public static ScreenFrame ReadFrame(byte[] content)
    {
        var (view, number) = ReadShown(content);
        return content[MarkSize] is 0 or 1 ? new(view, number, content[MarkSize] == 1, content[FrameHeader..]) : throw Invalid();
    }

    public static byte[] WriteShown(uint view, uint number)
    {
        var content = new byte[MarkSize];
        WriteMark(content, view, number);
        return content;
    }

    public static (uint View, uint Number) ReadShown(ReadOnlySpan<byte> content) => (ReadNumber(content), ReadNumber(content[NumberSize..]));

    public static byte[] Write(ScreenPoint point)
    {
        var content = new byte[MarkSize];
        BinaryPrimitives.WriteUInt32LittleEndian(content, point.View);
        BinaryPrimitives.WriteUInt16LittleEndian(content.AsSpan(NumberSize), point.Left);
        BinaryPrimitives.WriteUInt16LittleEndian(content.AsSpan(TopAt), point.Top);
        return content;
    }

    public static ScreenPoint ReadPoint(ReadOnlySpan<byte> content) => new(ReadNumber(content),
        BinaryPrimitives.ReadUInt16LittleEndian(content[NumberSize..]), BinaryPrimitives.ReadUInt16LittleEndian(content[TopAt..]));

    private static void WriteMark(Span<byte> content, uint view, uint number)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(content, view);
        BinaryPrimitives.WriteUInt32LittleEndian(content[NumberSize..], number);
    }

    private static ScreenSource ReadSource(JsonElement fields) => fields.ValueKind == JsonValueKind.Object && JsonFields.HasReadableNames(fields)
        ? SourceFor(IdOf(fields, "id"), TextOf(fields, "name"), NumberOf(fields, "width"), NumberOf(fields, "height")) ?? throw Invalid()
        : throw Invalid();

    private static bool IsSide(int pixels) => pixels is >= 1 and <= MaxSourceSide;

    private static ViewReason ReasonOf(JsonElement fields) =>
        fields.TryGetProperty("reason", out _) ? ValueOf<ViewReason>(TextOf(fields, "reason")) ?? ViewReason.Failed : ViewReason.Failed;

    private static JsonElement ObjectOf(byte[] content) =>
        PcJson.Read<JsonElement>(content) is { ValueKind: JsonValueKind.Object } fields && JsonFields.HasReadableNames(fields)
            ? fields
            : throw Invalid();

    private static string TextOf(JsonElement fields, string name)
    {
        try
        {
            return fields.TryGetProperty(name, out var field) && field.ValueKind == JsonValueKind.String ? field.GetString()! : throw Invalid();
        }
        catch (InvalidOperationException)
        {
            throw Invalid();
        }
    }

    private static uint IdOf(JsonElement fields, string name) =>
        fields.TryGetProperty(name, out var field) && field.ValueKind == JsonValueKind.Number && field.TryGetUInt32(out var number) && number > 0
            ? number
            : throw Invalid();

    private static int NumberOf(JsonElement fields, string name) =>
        fields.TryGetProperty(name, out var field) && field.ValueKind == JsonValueKind.Number && field.TryGetInt32(out var number)
            ? number
            : throw Invalid();

    private static bool FlagOf(JsonElement fields, string name) =>
        fields.TryGetProperty(name, out var field) && field.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? field.GetBoolean()
            : throw Invalid();

    private static string NameOf<T>(T value) where T : struct, Enum => JsonNamingPolicy.CamelCase.ConvertName($"{value}");

    private static T? ValueOf<T>(string name) where T : struct, Enum
    {
        foreach (var value in Enum.GetValues<T>())
            if (NameOf(value) == name) return value;
        return null;
    }

    private static InvalidDataException Invalid() => new("The message about a screen is not valid.");

    private sealed record StateFields(string State);

    private sealed record ListFields(string Kind, IReadOnlyList<ScreenSource> Items);

    private sealed record WatchFields(uint View, uint Source, int Width, int Height, int Rate, int Bits, bool Restore);

    private sealed record ViewFields(uint View, string State, int? Width = null, int? Height = null, bool? Software = null, string? Reason = null);
}
