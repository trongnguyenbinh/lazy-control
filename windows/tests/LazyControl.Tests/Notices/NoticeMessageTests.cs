using System.Text;
using LazyControl.Core;

namespace LazyControl.Tests.Notices;

public sealed class NoticeMessageTests
{
    private const string Icon = "b67f767864529f02a6a25ec7b4eed821";
    private const string Json = """{"id":7,"app":"Messages","appId":"com.example.messages","title":"Lan","text":"Are you coming?","time":1798531200000,"quiet":false,"reply":true,"icon":"b67f767864529f02a6a25ec7b4eed821"}""";
    private static readonly DeviceNotice Lan = new(7, "Messages", "com.example.messages", "Lan", "Are you coming?", 1798531200000, Quiet: false, Reply: true, Icon);

    public static TheoryData<string> Messages => Samples.Names("noticeMessages");
    public static TheoryData<string> Invalid => Samples.Names("noticeInvalid");

    [Theory]
    [MemberData(nameof(Messages))]
    public Task EachSampleIsReadAndWritten(string name) => Samples.IsReadAndWrittenAsync("noticeMessages", name);

    [Theory]
    [MemberData(nameof(Invalid))]
    public Task EachInvalidSampleIsRefused(string name) => Assert.ThrowsAsync<InvalidDataException>(() => Samples.ReadAsync("noticeInvalid", name));

    [Fact]
    public async Task TheFieldsOfANoticeArrive()
    {
        Assert.Equal(Lan, (await Samples.ReadAsync("noticeMessages", "notice")).AsNotice);
        Assert.Equal(new(8, "Messages", "com.example.messages", null, null, 1798531200000, Quiet: false, Reply: false, null),
            (await Samples.ReadAsync("noticeMessages", "notice with only the name of the app")).AsNotice);
        var vietnamese = (await Samples.ReadAsync("noticeMessages", "notice with escaped letters")).AsNotice;
        Assert.Equal(("Tin nhắn", "Trần Lan", "Đi chưa? 🙂"), (vietnamese.App, vietnamese.Title, vietnamese.Text));
        Assert.Equal(vietnamese, (await Samples.ReadAsync("noticeMessages", "notice with the same letters in UTF-8")).AsNotice);
    }

    [Fact]
    public async Task AWrittenNoticeHasTheFieldsOfTheContract()
    {
        Assert.Equal(Json, Encoding.UTF8.GetString(PcJson.Write(Lan)));
        Assert.Equal(Samples.Bytes("noticeMessages", "notice with only the name of the app", "content"),
            PcJson.Write((await Samples.ReadAsync("noticeMessages", "notice with only the name of the app")).AsNotice));
    }

    [Fact]
    public void ControlCharactersAreRemovedAndOnlyTheTextKeepsItsLines()
    {
        var read = DeviceNotice.Read(Encoding.UTF8.GetBytes("""{"id":1,"app":"\u0007","appId":"a","title":"One\nTwo\u0000","text":"One\r\nTwo\u001b","time":0,"quiet":true,"reply":false}"""));
        Assert.Equal(("?", "OneTwo", "One\nTwo"), (read.App, read.Title, read.Text));
        var empty = DeviceNotice.Read(Encoding.UTF8.GetBytes("""{"id":1,"app":"A","appId":"a","title":"\u0007","text":"\u0000\u0001","time":0,"quiet":true,"reply":false}"""));
        Assert.Equal((null, null), (empty.Title, empty.Text));
    }

    [Theory]
    [InlineData("\"title\":\"Lan\"", "\"title\":\"\"")]
    [InlineData("\"title\":\"Lan\"", "\"title\":\"\\ud800\"")]
    [InlineData("\"title\":\"Lan\"", "\"title\":5")]
    [InlineData("1798531200000", "253402300800000")]
    [InlineData("\"id\":7", "\"id\":2147483648")]
    [InlineData("\"id\":7,", "")]
    [InlineData("\"reply\":true", "\"reply\":null")]
    public void AWrongFieldIsRefused(string right, string wrong) =>
        Assert.Throws<InvalidDataException>(() => DeviceNotice.Read(Encoding.UTF8.GetBytes(Json.Replace(right, wrong))));

    [Fact]
    public void TheTextOfAnObjectNamesNoContent()
    {
        Assert.Equal("Notice 7", Lan.ToString());
        Assert.Equal("Reply 1", new NoticeAct(1, 7, NoticeAction.Reply, "Yes").ToString());
    }

    [Fact]
    public async Task ActionsArrive()
    {
        Assert.Equal(new(1, 7, NoticeAction.Dismiss, null), (await Samples.ReadAsync("noticeMessages", "noticeAct dismiss")).AsNoticeAct);
        Assert.Equal(new(2, 7, NoticeAction.Reply, "Yes.\nAt 7."), (await Samples.ReadAsync("noticeMessages", "noticeAct reply with a line feed")).AsNoticeAct);
        Assert.Equal(new(3, 7, NoticeAction.Unknown, null), (await Samples.ReadAsync("noticeMessages", "noticeAct with an unknown action")).AsNoticeAct);
        Assert.Equal("""{"request":1,"id":7,"action":"dismiss"}""", Encoding.UTF8.GetString(new NoticeAct(1, 7, NoticeAction.Dismiss, null).ToBytes()));
        Assert.Equal("""{"request":2,"id":7,"action":"reply","text":"Yes"}""", Encoding.UTF8.GetString(new NoticeAct(2, 7, NoticeAction.Reply, "Yes").ToBytes()));
    }

    [Theory]
    [InlineData("Yes", "Yes")]
    [InlineData("a\r\nb\rc\nd", "a\nb\nc\nd")]
    [InlineData("a\tb\u0007", "a b")]
    [InlineData("\u0007", null)]
    [InlineData(" \n ", null)]
    [InlineData("", null)]
    public void AReplyIsPreparedAsTheContractSays(string typed, string? sent) => Assert.Equal(sent, NoticeAct.PrepareReply(typed));

    [Fact]
    public void ALongReplyIsCutWithoutSplittingAnEmoji() =>
        Assert.Equal(new string('a', 999), NoticeAct.PrepareReply(new string('a', 999) + "🙂 and more"));

    [Fact]
    public async Task ResultsAndNumbersArrive()
    {
        Assert.Equal(new(1, NoticeResult.Done), (await Samples.ReadAsync("noticeMessages", "noticeDone done")).AsNoticeDone);
        Assert.Equal(new(2, NoticeResult.NotAllowed), (await Samples.ReadAsync("noticeMessages", "noticeDone not allowed")).AsNoticeDone);
        Assert.Equal(new(3, NoticeResult.NotPossible), (await Samples.ReadAsync("noticeMessages", "noticeDone not possible")).AsNoticeDone);
        Assert.Equal([3, 0, 0, 0, 3], new NoticeDone(3, NoticeResult.NotPossible).ToBytes());
        Assert.Equal(7, (await Samples.ReadAsync("noticeMessages", "noticeGone")).AsNoticeGone);
        Assert.Equal(0, (await Samples.ReadAsync("noticeMessages", "noticeGone for all")).AsNoticeGone);
        Assert.Equal([7, 0, 0, 0], PcMessage.Number(7));
    }

    [Fact]
    public async Task PicturesHaveTheNameOfTheirContent()
    {
        var (name, png) = (await Samples.ReadAsync("noticeMessages", "image, icon of an app")).AsImage;
        Assert.Equal(Icon, name);
        Assert.Equal(Icon, SmallPicture.NameOf(png));
        Assert.Equal(Samples.Bytes("noticeMessages", "image, icon of an app", "content"), SmallPicture.Pack(name, png));
        Assert.Equal(Icon, (await Samples.ReadAsync("noticeMessages", "imageAsk")).AsImageAsk);
        Assert.Equal(Samples.Bytes("noticeMessages", "imageAsk", "content"), SmallPicture.BytesOf(Icon));
    }

    [Fact]
    public void OnlySmallPicturesHaveAName()
    {
        var png = SmallPicture.Read(Samples.Bytes("noticeMessages", "image, 128 by 128 pixels", "content")).Png;
        Assert.Equal("3c58373676a22a0280f7a2072f58c830", SmallPicture.NameOf(png));
        Assert.Null(SmallPicture.NameOf([1, 2, 3]));
        Assert.Null(SmallPicture.NameOf(Changed(19, 129)));
        Assert.Null(SmallPicture.NameOf(Changed(23, 0)));
        Assert.Null(SmallPicture.NameOf([.. png, .. new byte[65_536 - 16 - png.Length + 1]]));

        byte[] Changed(int at, byte value)
        {
            byte[] other = [.. png];
            other[at] = value;
            return other;
        }
    }
}
