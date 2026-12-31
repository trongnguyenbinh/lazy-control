using System.ComponentModel;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using LazyControl.Core;

namespace LazyControl.Tests.Manage;

public sealed class WindowsMachineTests
{
    [Fact]
    public void TheOutputByItsNameIsTheDefaultOutput()
    {
        var machine = new WindowsMachine();
        if (machine.ReadOutput() is not { } output) return;
        Assert.Equal(output, machine.ReadOutput(output.Id));
        Assert.Null(machine.ReadOutput("unknown"));
    }

    [Fact]
    public void ReadsValuesThatTheContractAllows()
    {
        var machine = new WindowsMachine();
        for (var read = 0; read < 3; read++)
        {
            var status = machine.Read();
            Assert.True(status.Battery is null or >= 0 and <= 100);
            Assert.Equal(status.Battery is null, status.Charging is null);
            Assert.True(status.Volume is null or >= 0 and <= 100);
            Assert.Equal(status.Volume is null, status.Muted is null);
        }
    }

    [Fact]
    public void FindsOnlyAdaptersOfThisPc()
    {
        var wake = new WindowsMachine().Read().Wake;
        var known = NetworkInterface.GetAllNetworkInterfaces()
            .Where(adapter => adapter.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211)
            .Select(adapter => Convert.ToHexStringLower(adapter.GetPhysicalAddress().GetAddressBytes())).ToHashSet();
        Assert.NotEmpty(wake);
        Assert.All(wake, address => Assert.Contains(address, known));
    }

    [Fact]
    public void APartThatCannotBeReadLeavesTheOthers()
    {
        var silent = MachineStatus.From(() => new(70, true), () => throw new COMException(), () => true, () => ["0a1b2c3d4e5f"]);
        Assert.Equal((70, true, null, null, true), (silent.Battery, silent.Charging, silent.Volume, silent.Muted, silent.CanSleep));
        Assert.Equal(["0a1b2c3d4e5f"], silent.Wake);
        var status = MachineStatus.From(() => new(70, true), () => new("speakers", 45, false), () => throw new InvalidOperationException(), () => throw new Win32Exception(5));
        Assert.Equal((70, true, 45, false, false), (status.Battery, status.Charging, status.Volume, status.Muted, status.CanSleep));
        Assert.Empty(status.Wake);
    }
}
