using System.Text;
using LazyControl.Core;
using LazyControl.Tests.Manage;
using Xunit;

namespace LazyControl.Tests.Files.Shared;

public sealed class ShareOffersTests : IDisposable
{
    private const string Laptop = "pc:1111111111111111111111111111111111111111111111111111111111111111";
    private const string Other = "pc:2222222222222222222222222222222222222222222222222222222222222222";
    private const string Place = @"D:\Lazy Control Shared";
    private readonly string _folder = Directory.CreateTempSubdirectory("lazycontrol-offers-").FullName;
    private readonly FakePort _port = new();
    private readonly ManualClock _clock = new();
    private readonly DeviceProfileStore _profiles;
    private readonly SharedFolder _shared;
    private readonly ShareOffers _offers;

    public ShareOffersTests()
    {
        _profiles = new(Path.Combine(_folder, "devices.json"));
        _profiles.Save(new DeviceProfile(Laptop, "Laptop") { Approved = true });
        _profiles.Save(new DeviceProfile(Other, "Other") { Approved = true });
        _shared = new(new SharedFolderStore(Path.Combine(_folder, "shared-folder.json")), new QuietSystem(), isOn: true, _clock);
        _offers = new(_port, _profiles, _shared, "DESK", _clock);
    }

    public void Dispose()
    {
        _offers.Dispose();
        _shared.Dispose();
        Directory.Delete(_folder, true);
    }

    [Fact]
    public async Task Only_the_pc_with_a_right_gets_the_access_at_the_start_of_a_session()
    {
        var account = await GiveAsync(FolderRight.Read);

        _port.Connect(Other, 4);
        _port.Connect(Laptop, 4);

        var (address, offer) = await NextAsync();
        Assert.Equal(Laptop, address);
        Assert.Equal(new ShareOffer("Lazy Control Shared", FolderRight.Read, $@"DESK\{account.Name}", account.Password), offer);
    }

    [Fact]
    public async Task Access_that_ends_is_told_at_once_and_only_once()
    {
        await GiveAsync(FolderRight.Read);
        _port.Connect(Laptop, 4);
        await NextAsync();

        _shared.SetRight(Laptop, "Laptop", null);
        Assert.Equal((Laptop, null), await NextAsync());
        await _shared.Settled();

        await _port.StaysSilentAsync();
    }

    [Fact]
    public async Task A_second_message_waits_for_a_second_and_the_newest_one_counts()
    {
        await GiveAsync(FolderRight.Read);
        _port.Connect(Laptop, 4);
        await NextAsync();

        _shared.SetRight(Laptop, "Laptop", FolderRight.Change);
        await _shared.Settled();
        _shared.RenewPassword(_shared.Devices.Single().Account);
        await _shared.Settled();
        await _port.StaysSilentAsync();
        _clock.Advance(1);

        var (_, offer) = await NextAsync();
        Assert.Equal(FolderRight.Change, offer!.Right);
        Assert.Equal(_shared.AccessFor(Laptop)!.Password, offer.Password);
        await _port.StaysSilentAsync();
    }

    [Fact]
    public async Task An_end_drops_a_message_that_waits()
    {
        await GiveAsync(FolderRight.Read);
        _port.Connect(Laptop, 4);
        await NextAsync();
        _shared.SetRight(Laptop, "Laptop", FolderRight.Change);
        await _shared.Settled();

        _shared.SetOn(false);
        Assert.Equal((Laptop, null), await NextAsync());
        await _shared.Settled();
        _clock.Advance(5);

        await _port.StaysSilentAsync();
    }

    [Fact]
    public async Task Access_that_comes_later_in_the_session_is_told()
    {
        _port.Connect(Laptop, 4);
        await _port.StaysSilentAsync();

        await GiveAsync(FolderRight.Change);

        Assert.Equal(FolderRight.Change, (await NextAsync()).Offer!.Right);
    }

    [Fact]
    public async Task Removing_a_pc_takes_its_access_away()
    {
        await GiveAsync(FolderRight.Change);
        _port.Connect(Laptop, 4);
        await NextAsync();

        _profiles.Save(_profiles.For(Laptop)!.Revoked());
        Assert.Equal((Laptop, null), await NextAsync());
        await _shared.Settled();

        Assert.Null(_shared.AccessFor(Laptop));

        Assert.Empty(_shared.Devices);
        Assert.True(_shared.NeedsSetup);
    }

    [Theory]
    [InlineData(3, false)]
    [InlineData(4, true)]
    public async Task An_older_pc_and_a_phone_get_nothing(int version, bool isPhone)
    {
        await GiveAsync(FolderRight.Read);
        if (isPhone) _profiles.Save(_profiles.For(Laptop)! with { Kind = DeviceKind.Phone });

        _port.Connect(Laptop, version);

        await _port.StaysSilentAsync();
    }

    private async Task<ShareAccount> GiveAsync(FolderRight right)
    {
        _shared.SetFolder(Place);
        _shared.SetRight(Laptop, "Laptop", right);
        var plan = _shared.PlanSetup();
        _shared.SetupDone(plan);
        await _shared.Settled();
        return plan.Accounts.Single();
    }

    private async Task<(string Address, ShareOffer? Offer)> NextAsync()
    {
        var (address, type, json) = await _port.NextAsync();
        Assert.Equal(PcMessageType.Share, type);
        return (address, ShareMessage.Parse(Encoding.UTF8.GetBytes(json)));
    }
}
