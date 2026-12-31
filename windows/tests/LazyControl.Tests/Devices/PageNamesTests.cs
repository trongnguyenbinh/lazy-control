using System.Text.RegularExpressions;
using LazyControl.Core;
using Xunit;

namespace LazyControl.Tests;

public sealed class PageNamesTests
{
    private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "ui");
    private static readonly string Page = File.ReadAllText(Path.Combine(Folder, "index.html"));
    private static readonly string[] Scripts = [.. Directory.GetFiles(Folder, "*.js").Select(File.ReadAllText)];

    [Fact]
    public void Every_label_has_a_text_and_exactly_one_control()
    {
        var labels = Regex.Matches(Page, @"<label\b([^>]*)>(.*?)</label>", RegexOptions.Singleline);
        Assert.Equal(Regex.Count(Page, @"<label\b"), labels.Count);
        Assert.NotEmpty(labels);
        Assert.All(labels, label =>
        {
            AssertTexts(label.Value);
            var named = Regex.Match(label.Groups[1].Value, @"\bfor=""([^""]+)""");
            if (named.Success) Assert.Matches($@"<(input|select|textarea)\b[^>]*\bid=""{Regex.Escape(named.Groups[1].Value)}""", Page);
            Assert.Equal(named.Success ? 0 : 1, Regex.Count(label.Groups[2].Value, @"<(input|select|textarea)\b"));
        });
    }

    [Fact]
    public void Every_heading_has_a_text_or_gets_it_from_a_script()
    {
        var headings = Regex.Matches(Page, @"<h[1-6]\b[^>]*>(.*?)</h[1-6]>", RegexOptions.Singleline);
        Assert.Equal(Regex.Count(Page, @"<h[1-6]\b"), headings.Count);
        Assert.NotEmpty(headings);
        Assert.All(headings, heading =>
        {
            if (heading.Value.Contains("data-text=")) AssertTexts(heading.Value);
            else if (string.IsNullOrWhiteSpace(Regex.Replace(heading.Groups[1].Value, "<[^>]*>", "")))
            {
                var node = Regex.Escape($@"byId(""{Regex.Match(heading.Value, @"\bid=""([^""]+)""").Groups[1].Value}"")");
                Assert.Contains(Scripts, script => Regex.IsMatch(script, $@"{node}\.textContent = |announce\({node}, "));
            }
        });
    }

    [Fact]
    public void Every_area_that_takes_the_focus_to_scroll_is_a_named_region()
    {
        var areas = Regex.Matches(Page, @"<[^>]*\btabindex=""0""[^>]*>");
        Assert.NotEmpty(areas);
        Assert.All(areas, area =>
        {
            Assert.Contains(@"role=""region""", area.Value);
            AssertTexts(area.Value);
        });
    }

    [Fact]
    public void Every_script_is_strict_so_a_variable_that_is_not_declared_is_an_error() =>
        Assert.All(Scripts, script => Assert.StartsWith("\"use strict\";", script));

    private static void AssertTexts(string html)
    {
        var keys = Regex.Matches(html, @"\bdata-(?:text|label)=""([^""]+)""");
        Assert.NotEmpty(keys);
        foreach (var language in Texts.Languages)
            Assert.All(keys, key => Assert.False(string.IsNullOrWhiteSpace(Texts.For(language)[key.Groups[1].Value])));
    }
}
