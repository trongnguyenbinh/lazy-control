using System.Net;
using System.Text;
using LazyControl.Core;

namespace LazyControl.Tests.Share;

public sealed class ShareRequestTests
{
    [Fact]
    public void ABrowserRequestIsRead()
    {
        var request = Parse("GET /abc/0 HTTP/1.1\r\nhost: 10.0.0.2:5000\r\nUser-Agent: caf\u00e9\r\nRange:  bytes=5- \r\nIf-Range: \"x\"");
        Assert.Equal(new("GET", "/abc/0", "10.0.0.2:5000", "bytes=5-", "\"x\""), request);
    }

    [Fact]
    public void HeadersThatAreMissingStayEmpty() =>
        Assert.Equal(new("HEAD", "/", "a", null, null), Parse("HEAD / HTTP/1.0\r\nHost: a"));

    [Theory]
    [InlineData("")]
    [InlineData("GET /")]
    [InlineData("GET / HTTP/1.1")]
    [InlineData("GET / HTTP/2.0\r\nHost: a")]
    [InlineData("GET  / HTTP/1.1\r\nHost: a")]
    [InlineData("GET / x HTTP/1.1\r\nHost: a")]
    [InlineData("GET http://a/ HTTP/1.1\r\nHost: a")]
    [InlineData("GET * HTTP/1.1\r\nHost: a")]
    [InlineData("GET / HTTP/1.1\r\nHost: a\r\nHost: b")]
    [InlineData("GET / HTTP/1.1\r\nHost: a\r\nRange: bytes=0-1\r\nRange: bytes=0-2")]
    [InlineData("GET / HTTP/1.1\r\nHost : a")]
    [InlineData("GET / HTTP/1.1\r\nHost: a\r\n folded")]
    [InlineData("GET / HTTP/1.1\r\nHost: a\r\nno colon")]
    [InlineData("GET / HTTP/1.1\r\nHost: a\r\n: empty")]
    [InlineData("GET / HTTP/1.1\nHost: a")]
    [InlineData("GET / HTTP/1.1\r\nHost: a\0b")]
    [InlineData("GET /\u00e9 HTTP/1.1\r\nHost: a")]
    [InlineData("\r\nGET / HTTP/1.1\r\nHost: a")]
    public void AMalformedRequestIsRefused(string head) => Assert.Null(Parse(head));

    [Theory]
    [InlineData(null, 100, null, null)]
    [InlineData("bytes=0-", 100, 0L, 100L)]
    [InlineData("bytes=10-19", 100, 10L, 10L)]
    [InlineData("BYTES=10-19", 100, 10L, 10L)]
    [InlineData("bytes=90-500", 100, 90L, 10L)]
    [InlineData("bytes=99-99", 100, 99L, 1L)]
    [InlineData("bytes=-10", 100, 90L, 10L)]
    [InlineData("bytes=-500", 100, 0L, 100L)]
    [InlineData("bytes=5000000000-", 6000000000, 5000000000L, 1000000000L)]
    [InlineData("bytes=0-99999999999999999999999", 100, 0L, 100L)]
    [InlineData("bytes=100-", 100, 0L, 0L)]
    [InlineData("bytes=99999999999999999999999-", 100, 0L, 0L)]
    [InlineData("bytes=-0", 100, 0L, 0L)]
    [InlineData("bytes=0-", 0, 0L, 0L)]
    [InlineData("bytes=20-10", 100, null, null)]
    [InlineData("bytes=0-1,5-6", 100, null, null)]
    [InlineData("bytes=", 100, null, null)]
    [InlineData("bytes=-", 100, null, null)]
    [InlineData("bytes=+1-2", 100, null, null)]
    [InlineData("bytes= 1-2", 100, null, null)]
    [InlineData("bytes=1--2", 100, null, null)]
    [InlineData("items=0-1", 100, null, null)]
    [InlineData("bytes=a-b", 100, null, null)]
    public void RangesFollowTheStandard(string? header, long size, long? first, long? length)
    {
        var range = ByteRange.Read(header, size);
        Assert.Equal(first, range?.First);
        Assert.Equal(length, range?.Length);
    }

    [Theory]
    [InlineData("Report 2026.pdf", "attachment; filename=\"Report 2026.pdf\"; filename*=UTF-8''Report%202026.pdf")]
    [InlineData("Ti\u1ebfng Vi\u1ec7t.txt", "attachment; filename=\"Ti_ng Vi_t.txt\"; filename*=UTF-8''Ti%E1%BA%BFng%20Vi%E1%BB%87t.txt")]
    [InlineData("a\"b\\c%41;'(1).txt", "attachment; filename=\"a_b_c_41;'(1).txt\"; filename*=UTF-8''a%22b%5Cc%2541%3B%27%281%29.txt")]
    [InlineData("a\r\nSet-Cookie: x", "attachment; filename=\"a__Set-Cookie: x\"; filename*=UTF-8''a%0D%0ASet-Cookie%3A%20x")]
    [InlineData("\ud83d\ude00.png", "attachment; filename=\"__.png\"; filename*=UTF-8''%F0%9F%98%80.png")]
    public void NamesAreSafeInTheHeader(string name, string expected) => Assert.Equal(expected, ShareHead.Attachment(name));

    [Theory]
    [InlineData("10.0.0.1", true)]
    [InlineData("10.255.255.255", true)]
    [InlineData("172.16.0.1", true)]
    [InlineData("172.31.9.9", true)]
    [InlineData("192.168.0.4", true)]
    [InlineData("169.254.3.4", true)]
    [InlineData("172.15.0.1", false)]
    [InlineData("172.32.0.1", false)]
    [InlineData("192.169.0.1", false)]
    [InlineData("100.64.0.1", false)]
    [InlineData("8.8.8.8", false)]
    [InlineData("127.0.0.1", false)]
    [InlineData("0.0.0.0", false)]
    [InlineData("fe80::1", false)]
    [InlineData("::ffff:10.0.0.1", false)]
    public void OnlyPrivateAddressesAreOffered(string address, bool isOffered) =>
        Assert.Equal(isOffered, ShareNetwork.IsPrivate(IPAddress.Parse(address)));

    [Fact]
    public void ANetworkWithAGatewayComesFirstAndASelfGivenAddressLast()
    {
        var hotspot = new ShareNetwork("192.168.137.1", "Hotspot", false);
        var alone = new ShareNetwork("169.254.1.1", "Cable", true);
        var home = new ShareNetwork("192.168.1.5", "Wi-Fi", true);
        Assert.Equal([home, hotspot, alone], ShareNetwork.Ordered([alone, hotspot, home, home]));
    }

    [Theory]
    [InlineData(0, "en", "0 bytes")]
    [InlineData(999, "en", "999 bytes")]
    [InlineData(1000, "en", "1 kB")]
    [InlineData(1500000, "en", "2 MB")]
    [InlineData(4720000000, "en", "4.72 GB")]
    [InlineData(4720000000, "vi", "4,72 GB")]
    public void SizesAreShort(long size, string language, string expected) => Assert.Equal(expected, SharePages.SizeOf(size, Core.Texts.For(language)));

    private static ShareRequest? Parse(string head) => ShareRequest.Parse(Encoding.Latin1.GetBytes(head));
}
