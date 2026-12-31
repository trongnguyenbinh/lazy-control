namespace LazyControl.Core;

public static class KeyMap
{
    private const int Extended = 0x10000;
    private const int FirstMediaKey = 0xAC, MediaKeyCount = 8;
    private const byte PrintScreen = 0x46;
    private const byte UsageA = 0x04, UsageZ = 0x1D, Usage1 = 0x1E, Usage9 = 0x26, Usage0 = 0x27;

    private static readonly byte[] Base =
    [
        0x00, 0x29, 0x1E, 0x1F, 0x20, 0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x2D, 0x2E, 0x2A, 0x2B,
        0x14, 0x1A, 0x08, 0x15, 0x17, 0x1C, 0x18, 0x0C, 0x12, 0x13, 0x2F, 0x30, 0x28, 0xE0, 0x04, 0x16,
        0x07, 0x09, 0x0A, 0x0B, 0x0D, 0x0E, 0x0F, 0x33, 0x34, 0x35, 0xE1, 0x31, 0x1D, 0x1B, 0x06, 0x19,
        0x05, 0x11, 0x10, 0x36, 0x37, 0x38, 0xE5, 0x55, 0xE2, 0x2C, 0x39, 0x3A, 0x3B, 0x3C, 0x3D, 0x3E,
        0x3F, 0x40, 0x41, 0x42, 0x43, 0x48, 0x47, 0x5F, 0x60, 0x61, 0x56, 0x5C, 0x5D, 0x5E, 0x57, 0x59,
        0x5A, 0x5B, 0x62, 0x63, 0x46, 0x00, 0x64, 0x44, 0x45
    ];

    private static readonly Dictionary<int, byte> ExtendedKeys = new()
    {
        [0x1C] = 0x58, [0x1D] = 0xE4, [0x35] = 0x54, [0x36] = 0xE5, [0x37] = 0x46, [0x38] = 0xE6,
        [0x45] = 0x53, [0x47] = 0x4A, [0x48] = 0x52, [0x49] = 0x4B, [0x4B] = 0x50, [0x4D] = 0x4F,
        [0x4F] = 0x4D, [0x50] = 0x51, [0x51] = 0x4E, [0x52] = 0x49, [0x53] = 0x4C, [0x5B] = 0xE3,
        [0x5C] = 0xE7, [0x5D] = 0x65
    };

    private const string Plain = " -=[]\\;'`,./\n\t";
    private static readonly byte[] PlainUsages =
        [0x2C, 0x2D, 0x2E, 0x2F, 0x30, 0x31, 0x33, 0x34, 0x35, 0x36, 0x37, 0x38, 0x28, 0x2B];

    private const string Shifted = "!@#$%^&*()_+{}|:\"~<>?";
    private static readonly byte[] ShiftedUsages =
    [
        0x1E, 0x1F, 0x20, 0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27,
        0x2D, 0x2E, 0x2F, 0x30, 0x31, 0x33, 0x34, 0x35, 0x36, 0x37, 0x38
    ];

    private static readonly Dictionary<ushort, int> MediaKeys = Enumerable.Range(FirstMediaKey, MediaKeyCount)
        .Select(key => (Key: key, IsMedia: TryGetConsumer(key, out var usage), Usage: usage))
        .Where(entry => entry.IsMedia).ToDictionary(entry => entry.Usage, entry => entry.Key);

    private static readonly Dictionary<byte, int> Keys = Enumerable.Range(0, Base.Length).Select(scan => (Usage: Base[scan], Id: scan))
        .Where(key => key.Usage is not 0 and not PrintScreen)
        .Concat(ExtendedKeys.Select(key => (Usage: key.Value, Id: Id(key.Key, true))))
        .DistinctBy(key => key.Usage).ToDictionary(key => key.Usage, key => key.Id);

    public static int Id(int scan, bool extended) => extended ? scan | Extended : scan;

    public static bool IsExtended(int keyId) => (keyId & Extended) != 0;

    public static bool TryGetKey(byte usage, out int keyId) => Keys.TryGetValue(usage, out keyId);

    public static int VirtualKey(byte usage) => usage switch
    {
        >= UsageA and <= UsageZ => 'A' + usage - UsageA,
        >= Usage1 and <= Usage9 => '1' + usage - Usage1,
        Usage0 => '0',
        _ => 0
    };

    public static int MediaKey(ushort usage) => MediaKeys.GetValueOrDefault(usage);

    public static bool TryGetUsage(int keyId, out byte usage)
    {
        usage = 0;
        if ((keyId & Extended) != 0) return ExtendedKeys.TryGetValue(keyId & 0xFFFF, out usage);
        if (keyId < Base.Length) usage = Base[keyId];
        return usage != 0;
    }

    public static bool TryGetConsumer(int virtualKey, out ushort usage)
    {
        usage = virtualKey switch
        {
            0xAC => 0x0223,
            0xAD => 0x00E2,
            0xAE => 0x00EA,
            0xAF => 0x00E9,
            0xB0 => 0x00B5,
            0xB1 => 0x00B6,
            0xB2 => 0x00B7,
            0xB3 => 0x00CD,
            _ => 0
        };
        return usage != 0;
    }

    public static bool TryMapChar(char c, out byte usage, out Modifiers modifiers)
    {
        var plain = Plain.IndexOf(c);
        var shifted = Shifted.IndexOf(c);
        modifiers = char.IsAsciiLetterUpper(c) || shifted >= 0 ? Modifiers.LeftShift : Modifiers.None;
        if (char.IsAsciiLetter(c)) usage = (byte)(0x04 + char.ToLowerInvariant(c) - 'a');
        else if (c == '0') usage = 0x27;
        else if (char.IsAsciiDigit(c)) usage = (byte)(0x1E + c - '1');
        else if (plain >= 0) usage = PlainUsages[plain];
        else if (shifted >= 0) usage = ShiftedUsages[shifted];
        else usage = 0;
        return usage != 0;
    }
}
