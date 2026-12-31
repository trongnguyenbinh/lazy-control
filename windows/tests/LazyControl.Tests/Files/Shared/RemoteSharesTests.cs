using System.Text;
using LazyControl.Core;
using LazyControl.Tests.Manage;
using Xunit;

namespace LazyControl.Tests.Files.Shared;

public sealed class RemoteSharesTests : IDisposable
{
    private const string Desk = "pc:1111111111111111111111111111111111111111111111111111111111111111";
    private static readonly ShareOffer Offer = new("Lazy Control Shared", FolderRight.Read, @"DESK\LazyControl-0123abcd", "one");
    private readonly string _folder = Directory.CreateTempSubdirectory("lazycontrol-remote-").FullName;
    private readonly FakePort _port = new();
    private readonly ManualClock _clock = new();
    private readonly DeviceProfileStore _profiles;
    private readonly RemoteShares _shares;
    private int _changes;

    public RemoteSharesTests()
    {
        _profiles = new(Path.Combine(_folder, "devices.json"));
        _profiles.Save(new DeviceProfile(Desk, "Desk") { Approved = true });
        _shares = new(_port, _profiles, _clock);
        _shares.Changed += _ => _changes++;
    }

    public void Dispose()
    {
        _shares.Dispose();
        Directory.Delete(_folder, true);
    }

    [Fact]
    public void An_offer_is_kept_until_it_ends()
    {
        _port.Connect(Desk, 4);
        Send(Offer);
        Send(Offer);
        Assert.Equal(Offer, _shares.For(Desk));
        Assert.Equal(1, _changes);

        Send(null);
        Assert.Null(_shares.For(Desk));
        Assert.Equal(2, _changes);
    }

    [Fact]
    public void A_short_break_keeps_the_offer_and_a_new_session_without_a_message_ends_it()
    {
        _port.Connect(Desk, 4);
        Send(Offer);

        _port.Disconnect(Desk);
        _clock.Advance(60);
        Assert.Equal(Offer, _shares.For(Desk));

        _port.Connect(Desk, 4);
        _clock.Advance(4.9);
        Assert.Equal(Offer, _shares.For(Desk));
        _clock.Advance(0.1);
        Assert.Null(_shares.For(Desk));

        Send(Offer);
        Assert.Equal(Offer, _shares.For(Desk));
    }

    [Fact]
    public void An_offer_in_the_new_session_stops_the_wait()
    {
        _port.Connect(Desk, 4);
        Send(Offer);
        _clock.Advance(10);

        Assert.Equal(Offer, _shares.For(Desk));
    }

    [Fact]
    public void A_session_with_an_older_version_ends_the_offer()
    {
        _port.Connect(Desk, 4);
        Send(Offer);
        _port.Disconnect(Desk);

        _port.Connect(Desk, 3);

        Assert.Null(_shares.For(Desk));
    }

    [Fact]
    public void Removing_the_pc_forgets_the_offer()
    {
        _port.Connect(Desk, 4);
        Send(Offer);

        _profiles.Save(_profiles.For(Desk)!.Revoked());
        Assert.Null(_shares.For(Desk));

        Send(Offer);
        Assert.Null(_shares.For(Desk));
    }

    [Fact]
    public void A_phone_offers_no_folder()
    {
        _profiles.Save(_profiles.For(Desk)! with { Kind = DeviceKind.Phone });
        _port.Connect(Desk, 4);

        Send(Offer);

        Assert.Null(_shares.For(Desk));
    }

    private void Send(ShareOffer? offer) => _port.Receive(Desk, PcMessageType.Share, Encoding.UTF8.GetString(ShareMessage.Write(offer)));
}
