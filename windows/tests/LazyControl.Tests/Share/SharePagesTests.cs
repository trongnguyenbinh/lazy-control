using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using LazyControl.Core;

namespace LazyControl.Tests.Share;

public sealed class SharePagesTests
{
    private static readonly Texts Vietnamese = Texts.For("vi");

    [Fact]
    public void NamesAreEscaped()
    {
        var file = new SharedFile("C:\\x", "<img src=x onerror=\"a\">'&.txt", 5, default);
        var page = Encoding.UTF8.GetString(SharePages.Content("SECRET", new([file], null, 0), Vietnamese));
        Assert.DoesNotContain("<img", page);
        Assert.Contains("&lt;img src=x onerror=&quot;a&quot;&gt;&#39;&amp;.txt", page);
        Assert.Contains("href=\"/SECRET/0\"", page);
        Assert.DoesNotContain("C:\\x", page);
        Assert.DoesNotContain("<script", page);
        Assert.Contains("<html lang=\"vi\">", page);
    }

    [Theory]
    [InlineData("\nfirst\r\nsecond </textarea><script>x</script> & Ti\u1ebfng Vi\u1ec7t")]
    [InlineData("&lt; already")]
    public void ATextComesBackAsItWas(string text)
    {
        var page = Encoding.UTF8.GetString(SharePages.Content("S", ShareContent.OfText(text), Vietnamese));
        var shown = Regex.Match(page, "<textarea[^>]*>\n(.*?)</textarea>", RegexOptions.Singleline).Groups[1].Value;
        Assert.Equal(text, WebUtility.HtmlDecode(shown));
        Assert.Single(Regex.Matches(page, "<script"));
    }

    [Fact]
    public void ThePolicyAllowsOnlyTheOwnStyleAndScript()
    {
        var page = Encoding.UTF8.GetString(SharePages.Content("S", ShareContent.OfText("a"), Vietnamese));
        Assert.DoesNotContain("\r", page);
        var script = Regex.Match(page, "<script>(.*?)</script>", RegexOptions.Singleline).Groups[1].Value;
        var style = Regex.Match(page, "<style>(.*?)</style>", RegexOptions.Singleline).Groups[1].Value;
        Assert.Equal($"default-src 'none'; script-src 'sha256-{Hash(script)}'; style-src 'sha256-{Hash(style)}'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'",
            SharePages.Policy);
        Assert.DoesNotMatch("style=|onclick=|http:|https:", page);
    }

    private static string Hash(string content) => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(content)));
}
