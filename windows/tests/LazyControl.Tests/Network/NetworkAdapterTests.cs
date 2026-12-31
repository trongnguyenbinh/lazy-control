using LazyControl.Core;

namespace LazyControl.Tests.Network;

public sealed class NetworkAdapterTests
{
    private const int Disabled = 22;

    [Theory]
    [InlineData(@"USB\Class_E0&SubClass_01&Prot_03")]
    [InlineData(@"USB\Class_e0&SubClass_01&Prot_03")]
    [InlineData(@"USB\Class_EF&SubClass_04&Prot_01")]
    [InlineData(@"USB\MS_COMP_RNDIS&MS_SUBCOMP_5162001")]
    [InlineData(@"USB\Class_02&SubClass_0d&Prot_00")]
    [InlineData(@"USB\MS_COMP_WINNCM")]
    public void ADisabledUsbNetworkOfADeviceIsRecognised(string id) =>
        Assert.True(new NetworkAdapter([@"USB\VID_1234&PID_5678&MI_00", id, @"USB\Class_FF"], Disabled).IsDisabledCable);

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    [InlineData(28)]
    [InlineData(45)]
    public void OnlyTheProblemDisabledCounts(int problem) =>
        Assert.False(new NetworkAdapter([@"USB\Class_E0&SubClass_01&Prot_03"], problem).IsDisabledCable);

    [Theory]
    [InlineData(@"PCI\VEN_1234&DEV_5678")]
    [InlineData(@"USB\VID_1234&PID_5678")]
    [InlineData(@"USB\Class_E0&SubClass_01&Prot_01")]
    [InlineData(@"USB\Class_02&SubClass_06&Prot_00")]
    [InlineData(@"ROOT\USB\Class_E0&SubClass_01&Prot_03")]
    public void AnotherDisabledAdapterDoesNotCount(string id) =>
        Assert.False(new NetworkAdapter([id], Disabled).IsDisabledCable);

    [Fact]
    public void AnAdapterWithoutIdsDoesNotCount() => Assert.False(new NetworkAdapter([], Disabled).IsDisabledCable);

    [Fact]
    public void WindowsListsItsAdaptersWithTheirIds() => Assert.Contains(WindowsAdapters.Read()!, adapter => adapter.Ids.Count > 0);
}
