using LazyControl.Core;

namespace LazyControl.Tests.Content;

public sealed class JpegWalkTests
{
    private const string Frame = "ffc0000b080001000201011100";
    private const string Scan = "ffda0008010100003f00";

    public static TheoryData<string> Pictures => ContentSamples.Names("contentPictures");

    [Theory]
    [MemberData(nameof(Pictures))]
    public async Task EachSampleIsWalked(string name)
    {
        var sample = ContentSamples.Find("contentPictures", name);
        var size = sample.GetProperty("size").GetInt32() == 1 ? PictureSize.Small : PictureSize.Large;
        var jpeg = (await ContentSamples.ReadAsync("contentPictures", name)).AsPictureGiven.Jpeg;

        if (sample.GetProperty("accepted").GetBoolean()) Assert.Equal(sample.GetProperty("walk").GetBoolean(), JpegWalk.Passes(jpeg, size));
        else Assert.Throws<InvalidDataException>(() => JpegWalk.Passes(jpeg, size));
    }

    [Theory]
    [InlineData(PictureSize.Small, 65536, true)]
    [InlineData(PictureSize.Small, 65537, false)]
    [InlineData(PictureSize.Large, 2097152, true)]
    [InlineData(PictureSize.Large, 2097153, false)]
    public void TheLargestJpegDependsOnTheSize(PictureSize size, int length, bool isAccepted)
    {
        var jpeg = new byte[length];
        Convert.FromHexString("ffd8" + Frame + Scan).CopyTo(jpeg, 0);
        (jpeg[^2], jpeg[^1]) = (0xff, 0xd9);

        if (isAccepted) Assert.True(JpegWalk.Passes(jpeg, size));
        else Assert.Throws<InvalidDataException>(() => JpegWalk.Passes(jpeg, size));
    }

    [Theory]
    [InlineData("00ffd9", true)]
    [InlineData("ffd9", true)]
    [InlineData("00ffc4000300" + Scan + "00ffd9", true)]
    [InlineData("00ffc400030000ffd9", false)]
    [InlineData("00ffc4000300ff00ffd9", false)]
    [InlineData("00ffc40001ffd9", false)]
    [InlineData("00ffc4ffffffd9", false)]
    [InlineData("00ffc400", false)]
    [InlineData("00ff", false)]
    [InlineData("", false)]
    [InlineData("00ffd900", false)]
    [InlineData("00" + Frame + "ffd9", false)]
    public void TheDataIsWalkedToItsEnd(string data, bool passes) =>
        Assert.Equal(passes, JpegWalk.Passes(Convert.FromHexString("ffd8" + Frame + Scan + data), PictureSize.Small));

    [Fact]
    public async Task EachCutOfAPictureEndsWithoutAnotherError()
    {
        var jpeg = (await ContentSamples.ReadAsync("contentPictures", "2 by 1 pixels, small")).AsPictureGiven.Jpeg;
        for (var length = 0; length < jpeg.Length; length++)
        {
            try
            {
                Assert.False(JpegWalk.Passes(jpeg.AsSpan(0, length), PictureSize.Small));
            }
            catch (InvalidDataException)
            {
                continue;
            }
        }
    }
}
