using System.Security.Cryptography;
using LazyControl.Core;
using Xunit;

namespace LazyControl.Tests;

public sealed class HidTests
{
    [Fact]
    public void Report_map_matches_the_reports_we_send()
    {
        var bits = new Dictionary<int, int>();
        int depth = 0, id = 0, size = 0, count = 0;
        for (var i = 0; i < Hid.ReportMap.Length;)
        {
            var prefix = Hid.ReportMap[i++];
            var length = (prefix & 3) == 3 ? 4 : prefix & 3;
            var value = 0;
            for (var n = 0; n < length; n++) value |= Hid.ReportMap[i++] << (8 * n);
            switch (prefix & 0xFC)
            {
                case 0x74: size = value; break;
                case 0x94: count = value; break;
                case 0x84: id = value; break;
                case 0x80: bits[id] = bits.GetValueOrDefault(id) + size * count; break;
                case 0xA0: depth++; break;
                case 0xC0: depth--; break;
            }
        }

        Assert.Equal(0, depth);
        Assert.Equal(8 * Hid.Keyboard(Modifiers.None).Length, bits[Hid.KeyboardId]);
        Assert.Equal(8 * Hid.Mouse(MouseButtons.None, 0, 0).Length, bits[Hid.MouseId]);
        Assert.Equal(8 * Hid.Consumer(0).Length, bits[Hid.ConsumerId]);
    }

    [Fact]
    public void Report_map_never_changes() =>
        Assert.Equal("255EED30E3E532ACBF26781C0A004E09A493985781BC292BCD59CC2CA81E8630",
            Convert.ToHexString(SHA256.HashData(Hid.ReportMap)));

    [Fact]
    public void Mouse_report_is_signed_little_endian_and_clamped() =>
        Assert.Equal(new byte[] { 0x18, 0xFE, 0xFF, 0xFF, 0x7F, 0x81, 0x05 },
            Hid.Mouse(MouseButtons.Back | MouseButtons.Forward, -2, 99999, -300, 5));

    [Fact]
    public void Swapping_ctrl_and_cmd_leaves_other_modifiers()
    {
        var report = Hid.Keyboard(Modifiers.LeftCtrl | Modifiers.LeftShift | Modifiers.RightGui, 4);

        Assert.Equal((byte)(Modifiers.LeftGui | Modifiers.LeftShift | Modifiers.RightCtrl), Hid.SwapCtrlCmd(report)[0]);
    }

    [Theory]
    [InlineData(0x1E, false, 0x04)]
    [InlineData(0x1C, false, 0x28)]
    [InlineData(0x1C, true, 0x58)]
    [InlineData(0x1D, true, 0xE4)]
    [InlineData(0x36, true, 0xE5)]
    [InlineData(0x48, true, 0x52)]
    [InlineData(0x56, false, 0x64)]
    [InlineData(0x58, false, 0x45)]
    public void Scan_code_becomes_usage(int scan, bool extended, int usage)
    {
        Assert.True(KeyMap.TryGetUsage(KeyMap.Id(scan, extended), out var actual));
        Assert.Equal(usage, actual);
    }

    [Fact]
    public void Fake_ctrl_of_altgr_is_ignored() =>
        Assert.False(KeyMap.TryGetUsage(KeyMap.Id(0x21D, false), out _));

    [Theory]
    [InlineData('a', 0x04, Modifiers.None)]
    [InlineData('Z', 0x1D, Modifiers.LeftShift)]
    [InlineData('0', 0x27, Modifiers.None)]
    [InlineData('@', 0x1F, Modifiers.LeftShift)]
    [InlineData('/', 0x38, Modifiers.None)]
    [InlineData('?', 0x38, Modifiers.LeftShift)]
    public void Character_becomes_key(char c, int usage, Modifiers modifiers)
    {
        Assert.True(KeyMap.TryMapChar(c, out var actual, out var actualModifiers));
        Assert.Equal(usage, actual);
        Assert.Equal(modifiers, actualModifiers);
    }
}
