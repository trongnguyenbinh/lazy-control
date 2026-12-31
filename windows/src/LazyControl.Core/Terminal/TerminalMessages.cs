using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Text.Unicode;

namespace LazyControl.Core;

public enum TerminalState { Off, Prevented, Locked, Ready }

public enum TerminalRefusal { NotAllowed, Locked, Busy, Unavailable, NoRecord }

public enum TerminalEnd : byte { ShellEnded = 1, ClosedByViewer = 2, EndedByHost = 3, NotStarted = 4, TooMuchInput = 5 }

public sealed record TerminalOffer(TerminalState State, int Locks, IReadOnlyList<ShellKind> Shells)
{
    public TerminalOffer(TerminalState state, int locks = 0) : this(state, locks, [])
    {
    }

    public override string ToString() => $"{State}, {Locks}";
}

public sealed record TerminalRequest(int Terminal, ShellKind? Shell)
{
    public override string ToString() => $"{Terminal}";
}

public sealed record TerminalReply(int Terminal, TerminalRefusal? Refusal);

public readonly record struct TerminalBytes(int Terminal, byte[] Bytes)
{
    public override string ToString() => $"{Terminal}";
}

public readonly record struct TerminalTaken(int Terminal, int Bytes);

public readonly record struct TerminalSize(int Terminal, int Columns, int Rows, int Locks)
{
    public const int MinColumns = 20, MaxColumns = 500;
    public const int MinRows = 5, MaxRows = 200;

    public static bool IsValid(int columns, int rows) => columns is >= MinColumns and <= MaxColumns && rows is >= MinRows and <= MaxRows;
}

public readonly record struct TerminalEnding(int Terminal, TerminalEnd Reason, uint ExitCode);

public static class TerminalMessage
{
    public const int MaxInput = 4096;
    public const int MaxOutput = 16_384;
    private const int MaxState = 256;
    private const int MaxOpen = 128;
    private const int MaxReply = 128;
    private const int NumberSize = 4;
    private const int TakenSize = 8;
    private const int SizeSize = 12;
    private const int EndedSize = 9;
    private const int RowsAt = 6;
    private const int LocksAt = 8;
    private const int ExitCodeAt = 5;
    private const int MaxShells = 8;
    private const int MaxShellName = 16;
    private const string Accepted = "accepted";
    private const string Refused = "refused";

    public static bool Fits(PcMessageType type, long size) => type switch
    {
        PcMessageType.TerminalState => size <= MaxState,
        PcMessageType.TerminalOpen => size <= MaxOpen,
        PcMessageType.TerminalReply => size <= MaxReply,
        PcMessageType.TerminalInput => size is > NumberSize and <= NumberSize + MaxInput,
        PcMessageType.TerminalOutput => size is > NumberSize and <= NumberSize + MaxOutput,
        PcMessageType.TerminalTaken => size == TakenSize,
        PcMessageType.TerminalSize => size == SizeSize,
        PcMessageType.TerminalClose => size == NumberSize,
        PcMessageType.TerminalEnded => size == EndedSize,
        _ => false
    };

    public static object Read(PcMessageType type, byte[] content) => type switch
    {
        PcMessageType.TerminalState => ReadState(content),
        PcMessageType.TerminalOpen => ReadOpen(content),
        PcMessageType.TerminalReply => ReadReply(content),
        PcMessageType.TerminalInput => ReadInput(content),
        PcMessageType.TerminalOutput => ReadOutput(content),
        PcMessageType.TerminalTaken => ReadTaken(content),
        PcMessageType.TerminalSize => ReadSize(content),
        PcMessageType.TerminalClose => ReadNumber(content),
        PcMessageType.TerminalEnded => ReadEnded(content),
        _ => throw Invalid()
    };

    public static byte[] Write(TerminalOffer offer) => PcJson.Write(new StateFields(NameOf(offer.State),
        offer.State is TerminalState.Ready or TerminalState.Locked ? offer.Locks : null,
        offer.State == TerminalState.Ready ? offer.Shells.Select(ShellChoice.NameOf).ToList() : null));

    public static TerminalOffer ReadState(byte[] content)
    {
        var fields = ObjectOf(content);
        var state = ValueOf<TerminalState>(TextOf(fields, "state")) ?? TerminalState.Off;
        return state switch
        {
            TerminalState.Ready => new(state, LocksOf(fields), ShellsOf(fields)),
            TerminalState.Locked => new(state, LocksOf(fields)),
            _ => new(state)
        };
    }

    public static byte[] WriteOpen(int terminal, ShellKind shell) => PcJson.Write(new OpenFields(terminal, ShellChoice.NameOf(shell)));

    public static TerminalRequest ReadOpen(byte[] content)
    {
        var fields = ObjectOf(content);
        return new(TerminalOf(fields), ShellChoice.KindOf(Shell(TextOf(fields, "shell"))));
    }

    public static byte[] Write(TerminalReply reply) => PcJson.Write(reply.Refusal is { } refusal
        ? new ReplyFields(reply.Terminal, Refused, NameOf(refusal))
        : new ReplyFields(reply.Terminal, Accepted));

    public static TerminalReply ReadReply(byte[] content)
    {
        var fields = ObjectOf(content);
        return new(TerminalOf(fields), TextOf(fields, "result") == Accepted ? null : ReasonOf(fields));
    }

    public static byte[] Write(TerminalBytes bytes) => WithNumber(bytes.Terminal, bytes.Bytes);

    public static TerminalBytes ReadInput(byte[] content) => ReadOutput(content) is var input && Utf8.IsValid(input.Bytes) ? input : throw Invalid();

    public static TerminalBytes ReadOutput(byte[] content) => new(ReadNumber(content), content[NumberSize..]);

    public static IReadOnlyList<byte[]> Divide(int terminal, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var contents = new List<byte[]>();
        for (var from = 0; from < bytes.Length;)
        {
            var to = Math.Min(from + MaxInput, bytes.Length);
            while (to < bytes.Length && IsWithinCharacter(bytes[to])) to--;
            contents.Add(WithNumber(terminal, bytes.AsSpan(from, to - from)));
            from = to;
        }
        return contents;
    }

    public static byte[] Write(TerminalTaken taken)
    {
        var content = WithNumber(taken.Terminal, stackalloc byte[TakenSize - NumberSize]);
        BinaryPrimitives.WriteInt32LittleEndian(content.AsSpan(NumberSize), taken.Bytes);
        return content;
    }

    public static TerminalTaken ReadTaken(byte[] content) =>
        BinaryPrimitives.ReadInt32LittleEndian(content.AsSpan(NumberSize)) is >= 1 and <= TerminalWindow.Largest and var bytes
            ? new(ReadNumber(content), bytes)
            : throw Invalid();

    public static byte[] Write(TerminalSize size)
    {
        var content = WithNumber(size.Terminal, stackalloc byte[SizeSize - NumberSize]);
        BinaryPrimitives.WriteUInt16LittleEndian(content.AsSpan(NumberSize), (ushort)size.Columns);
        BinaryPrimitives.WriteUInt16LittleEndian(content.AsSpan(RowsAt), (ushort)size.Rows);
        BinaryPrimitives.WriteInt32LittleEndian(content.AsSpan(LocksAt), size.Locks);
        return content;
    }

    public static TerminalSize ReadSize(byte[] content)
    {
        var size = new TerminalSize(ReadNumber(content), BinaryPrimitives.ReadUInt16LittleEndian(content.AsSpan(NumberSize)),
            BinaryPrimitives.ReadUInt16LittleEndian(content.AsSpan(RowsAt)), BinaryPrimitives.ReadInt32LittleEndian(content.AsSpan(LocksAt)));
        return TerminalSize.IsValid(size.Columns, size.Rows) && size.Locks >= 0 ? size : throw Invalid();
    }

    public static byte[] WriteClose(int terminal) => WithNumber(terminal, []);

    public static int ReadNumber(ReadOnlySpan<byte> content) =>
        BinaryPrimitives.ReadInt32LittleEndian(content) is > 0 and var number ? number : throw Invalid();

    public static byte[] Write(TerminalEnding ending)
    {
        var content = WithNumber(ending.Terminal, stackalloc byte[EndedSize - NumberSize]);
        content[NumberSize] = (byte)ending.Reason;
        BinaryPrimitives.WriteUInt32LittleEndian(content.AsSpan(ExitCodeAt), ending.Reason == TerminalEnd.ShellEnded ? ending.ExitCode : 0);
        return content;
    }

    public static TerminalEnding ReadEnded(byte[] content)
    {
        var reason = (TerminalEnd)content[NumberSize];
        return new(ReadNumber(content), Enum.IsDefined(reason) ? reason : TerminalEnd.EndedByHost,
            reason == TerminalEnd.ShellEnded ? BinaryPrimitives.ReadUInt32LittleEndian(content.AsSpan(ExitCodeAt)) : 0);
    }

    private static byte[] WithNumber(int terminal, ReadOnlySpan<byte> rest)
    {
        var content = new byte[NumberSize + rest.Length];
        BinaryPrimitives.WriteInt32LittleEndian(content, terminal);
        rest.CopyTo(content.AsSpan(NumberSize));
        return content;
    }

    private static bool IsWithinCharacter(byte value) => (value & 0xC0) == 0x80;

    private static List<ShellKind> ShellsOf(JsonElement fields)
    {
        if (!fields.TryGetProperty("shells", out var shells) || shells.ValueKind != JsonValueKind.Array || shells.GetArrayLength() is 0 or > MaxShells)
            throw Invalid();
        return shells.EnumerateArray().Select(shell => ShellChoice.KindOf(Shell(TextOf(shell)))).OfType<ShellKind>().Distinct().ToList();
    }

    private static string Shell(string name) => name.Length is > 0 and <= MaxShellName
        && name.All(letter => char.IsAsciiLetterLower(letter) || char.IsAsciiDigit(letter) || letter == '-') ? name : throw Invalid();

    private static TerminalRefusal ReasonOf(JsonElement fields) =>
        fields.TryGetProperty("reason", out var reason) && reason.ValueKind == JsonValueKind.String
            ? ValueOf<TerminalRefusal>(TextOf(reason)) ?? TerminalRefusal.Unavailable
            : TerminalRefusal.Unavailable;

    private static int TerminalOf(JsonElement fields) => NumberOf(fields, "terminal") is > 0 and var number ? number : throw Invalid();

    private static int LocksOf(JsonElement fields) => NumberOf(fields, "locks") is >= 0 and var number ? number : throw Invalid();

    private static JsonElement ObjectOf(byte[] content) =>
        PcJson.Read<JsonElement>(content) is { ValueKind: JsonValueKind.Object } fields && HasReadableNames(fields) ? fields : throw Invalid();

    private static bool HasReadableNames(JsonElement fields)
    {
        try
        {
            return fields.EnumerateObject().All(field => field.Name is not null);
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private static string TextOf(JsonElement fields, string name) => fields.TryGetProperty(name, out var field) ? TextOf(field) : throw Invalid();

    private static string TextOf(JsonElement field)
    {
        try
        {
            return field.ValueKind == JsonValueKind.String ? field.GetString()! : throw Invalid();
        }
        catch (InvalidOperationException)
        {
            throw Invalid();
        }
    }

    private static int NumberOf(JsonElement fields, string name) =>
        fields.TryGetProperty(name, out var field) && field.ValueKind == JsonValueKind.Number && field.TryGetInt32(out var number)
            ? number
            : throw Invalid();

    private static string NameOf<T>(T value) where T : struct, Enum => JsonNamingPolicy.CamelCase.ConvertName($"{value}");

    private static T? ValueOf<T>(string name) where T : struct, Enum
    {
        foreach (var value in Enum.GetValues<T>())
            if (NameOf(value) == name) return value;
        return null;
    }

    private static InvalidDataException Invalid() => new("The message about a terminal is not valid.");

    private sealed record StateFields(string State, int? Locks, IReadOnlyList<string>? Shells);

    private sealed record OpenFields(int Terminal, string Shell);

    private sealed record ReplyFields(int Terminal, string Result, string? Reason = null);
}
