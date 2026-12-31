using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Share;

[Collection("Share over the network")]
public sealed class ShareServerTests : IDisposable
{
    private const int Large = 40_000_000;
    private readonly string _folder = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"share-{Guid.NewGuid():N}")).FullName;
    private readonly ManualClock _clock = new();
    private readonly HttpClient _client = new(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false });
    private QuickShare? _share;

    public void Dispose()
    {
        _share?.Dispose();
        _client.Dispose();
        for (var attempt = 0; attempt < 20; attempt++)
        {
            try
            {
                Directory.Delete(_folder, recursive: true);
                return;
            }
            catch (IOException)
            {
                Thread.Sleep(50);
            }
        }
    }

    [Fact]
    public async Task ThePageListsTheFilesAndEachIsDownloaded()
    {
        var link = Open(File("Ti\u1ebfng <Vi\u1ec7t>.txt".Replace("<", "(").Replace(">", ")"), Bytes(300_000)), File("empty.bin", []));
        var page = await _client.GetAsync(link);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Equal("text/html; charset=utf-8", page.Content.Headers.ContentType!.ToString());
        var html = await page.Content.ReadAsStringAsync();
        var paths = Regex.Matches(html, "href=\"([^\"]+)\"").Select(match => match.Groups[1].Value).ToList();
        Assert.Equal(2, paths.Count);
        Assert.Contains("300 kB", html);

        var file = await _client.GetAsync(new Uri(new(link), paths[0]));
        Assert.Equal(Bytes(300_000), await file.Content.ReadAsByteArrayAsync());
        Assert.Equal("Ti\u1ebfng (Vi\u1ec7t).txt", file.Content.Headers.ContentDisposition!.FileNameStar);
        Assert.Equal("attachment", file.Content.Headers.ContentDisposition.DispositionType);
        Assert.Equal("application/octet-stream", file.Content.Headers.ContentType!.ToString());
        Assert.Equal("bytes", file.Headers.AcceptRanges.Single());
        Assert.Empty(await _client.GetByteArrayAsync(new Uri(new(link), paths[1])));
        await Until(() => _share!.View is { Finished: 2, Running: 0 });
    }

    [Fact]
    public async Task EveryAnswerHasTheSafetyHeaders()
    {
        var link = Open(File("a.txt", Bytes(10)));
        foreach (var address in new[] { link, $"{link}/0", $"{link}/9", new Uri(new(link), "/").ToString() })
        {
            var answer = await _client.GetAsync(address);
            Assert.True(answer.Headers.CacheControl!.NoStore);
            Assert.Equal("nosniff", answer.Headers.GetValues("X-Content-Type-Options").Single());
            Assert.Equal("no-referrer", answer.Headers.GetValues("Referrer-Policy").Single());
            Assert.StartsWith("default-src 'none';", answer.Headers.GetValues("Content-Security-Policy").Single());
            Assert.DoesNotContain(answer.Headers, header => header.Key is "Server" or "Access-Control-Allow-Origin");
        }
    }

    [Fact]
    public async Task ABrokenDownloadGoesOn()
    {
        var content = Bytes(500_000);
        var link = $"{Open(File("a.bin", content))}/0";
        var tag = (await _client.GetAsync(link)).Headers.ETag!;
        var rest = await Get(link, request => { request.Headers.Range = new(200_000, null); request.Headers.IfRange = new(tag); });
        Assert.Equal(HttpStatusCode.PartialContent, rest.StatusCode);
        Assert.Equal("bytes 200000-499999/500000", rest.Content.Headers.ContentRange!.ToString());
        Assert.Equal(content[200_000..], await rest.Content.ReadAsByteArrayAsync());
        Assert.Equal(tag, rest.Headers.ETag);

        var other = await Get(link, request => { request.Headers.Range = new(200_000, null); request.Headers.IfRange = new(new EntityTagHeaderValue("\"other\"")); });
        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
        Assert.Equal(500_000, other.Content.Headers.ContentLength);

        var outside = await Get(link, request => request.Headers.Range = new(500_000, null));
        Assert.Equal(HttpStatusCode.RequestedRangeNotSatisfiable, outside.StatusCode);
        Assert.Equal("bytes */500000", outside.Content.Headers.ContentRange!.ToString());
    }

    [Fact]
    public async Task AFileOverFourGigabytesIsStreamed()
    {
        var path = Path.Combine(_folder, "large.bin");
        const long size = 5_000_000_000;
        System.IO.File.WriteAllBytes(path, []);
        using (var mark = Process.Start(new ProcessStartInfo("fsutil", ["sparse", "setflag", path]) { CreateNoWindow = true, UseShellExecute = false })!) mark.WaitForExit();
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Write))
        {
            stream.SetLength(size);
            stream.Position = size - 4;
            stream.Write("last"u8);
        }
        var link = $"{Open(path)}/0";
        var head = await _client.SendAsync(new(HttpMethod.Head, link));
        Assert.Equal(size, head.Content.Headers.ContentLength);
        var end = await Get(link, request => request.Headers.Range = new(size - 4, null));
        Assert.Equal("last", await end.Content.ReadAsStringAsync());

        var before = GC.GetTotalAllocatedBytes();
        using var whole = await _client.GetAsync(link, HttpCompletionOption.ResponseHeadersRead);
        await using var body = await whole.Content.ReadAsStreamAsync();
        var buffer = new byte[1_000_000];
        for (var read = 0L; read < 200_000_000;)
        {
            var count = await body.ReadAsync(buffer);
            Assert.NotEqual(0, count);
            read += count;
        }
        Assert.InRange(GC.GetTotalAllocatedBytes() - before, 0, 50_000_000);
    }

    [Fact]
    public async Task HeadSendsNoContentAndCountsNoDownload()
    {
        var link = Open(File("a.bin", Bytes(100)));
        var answer = await Raw(link, $"HEAD {new Uri(link).AbsolutePath}/0 HTTP/1.1\r\nHost: {new Uri(link).Authority}\r\n\r\n");
        Assert.Contains("Content-Length: 100\r\n", answer);
        Assert.EndsWith("\r\n\r\n", answer);
        Assert.Equal(0, _share!.View.Finished);
    }

    [Fact]
    public async Task EveryUnknownRequestGetsTheSameAnswer()
    {
        var link = new Uri(Open(File("a.txt", Bytes(10))));
        var host = link.Authority;
        var answers = new List<string>();
        foreach (var start in new[]
        {
            $"GET / HTTP/1.1\r\nHost: {host}", $"GET /favicon.ico HTTP/1.1\r\nHost: {host}", $"GET {link.AbsolutePath}/1 HTTP/1.1\r\nHost: {host}",
            $"GET {link.AbsolutePath[..^1]} HTTP/1.1\r\nHost: {host}", $"GET {link.AbsolutePath}/../../a.txt HTTP/1.1\r\nHost: {host}",
            $"GET /..%2f..%2fWindows/win.ini HTTP/1.1\r\nHost: {host}", $"GET {link.AbsolutePath}/0 HTTP/1.1\r\nHost: evil.example:{link.Port}",
            $"GET {link.AbsolutePath}/0 HTTP/1.1\r\nHost: localhost:{link.Port}", $"GET {link.AbsolutePath}/0 HTTP/1.1\r\nHost: {link.Host}",
            $"POST {link.AbsolutePath}/0 HTTP/1.1\r\nHost: {host}", $"OPTIONS {link.AbsolutePath} HTTP/1.1\r\nHost: {host}"
        }) answers.Add(Regex.Replace(await Raw(link.ToString(), $"{start}\r\n\r\n"), "Date: [^\r]*", ""));
        Assert.StartsWith("HTTP/1.1 404 ", answers[0]);
        Assert.Single(answers.Distinct());
    }

    [Theory]
    [InlineData("nonsense\r\n\r\n")]
    [InlineData("GET / HTTP/1.1\r\n\r\n")]
    [InlineData("\u0016\u0003\u0001\u0002\r\n\r\n")]
    public async Task AMalformedRequestIsRefused(string request) =>
        Assert.StartsWith("HTTP/1.1 400 ", await Raw(Open(File("a.txt", Bytes(10))), request));

    [Fact]
    public async Task HeadersOver8KilobytesAreRefused()
    {
        var link = Open(File("a.txt", Bytes(10)));
        Assert.StartsWith("HTTP/1.1 400 ", await Raw(link, $"GET / HTTP/1.1\r\nHost: a\r\nX: {new string('a', 9000)}\r\n\r\n"));
        Assert.True((await _client.GetAsync(link)).IsSuccessStatusCode);
    }

    [Fact]
    public async Task ASlowRequestIsCutOffThoughBytesKeepComing()
    {
        var link = Open(new ShareLimits { RequestTime = TimeSpan.FromMilliseconds(400) }, File("a.txt", Bytes(10)));
        using var socket = await Connect(link);
        var watch = Stopwatch.StartNew();
        var reading = socket.ReceiveAsync(new byte[10]);
        try
        {
            while (!reading.IsCompleted && watch.ElapsedMilliseconds < 5000)
            {
                await socket.SendAsync("G"u8.ToArray());
                await Task.Delay(50);
            }
            Assert.Equal(0, await reading);
        }
        catch (SocketException)
        {
            Assert.InRange(watch.ElapsedMilliseconds, 0, 4900);
        }
        Assert.InRange(watch.ElapsedMilliseconds, 300, 4900);
    }

    [Fact]
    public async Task ConnectionsAreLimited()
    {
        var link = Open(new ShareLimits { ConnectionsPerDevice = 3 }, File("a.txt", Bytes(10)));
        var idle = new List<Socket>();
        for (var number = 0; number < 3; number++) idle.Add(await Connect(link));
        await Task.Delay(200);
        await Assert.ThrowsAnyAsync<HttpRequestException>(() => _client.GetAsync(link));
        idle[0].Dispose();
        await Until(async () =>
        {
            try
            {
                return (await _client.GetAsync(link)).IsSuccessStatusCode;
            }
            catch (HttpRequestException)
            {
                return false;
            }
        });
        idle.ForEach(socket => socket.Dispose());
    }

    [Fact]
    public async Task AChangedOrMissingFileGivesAClearAnswer()
    {
        var changed = File("a.txt", Bytes(10));
        var missing = File("b.txt", Bytes(10));
        var link = Open(changed, missing);
        System.IO.File.WriteAllBytes(changed, Bytes(11));
        System.IO.File.Delete(missing);
        foreach (var number in new[] { 0, 1 })
        {
            var answer = await _client.GetAsync($"{link}/{number}");
            Assert.Equal(HttpStatusCode.Gone, answer.StatusCode);
            Assert.Contains("This file was changed", await answer.Content.ReadAsStringAsync());
            Assert.Null(answer.Content.Headers.ContentDisposition);
        }
    }

    [Fact]
    public async Task AFileThatChangesDuringTheDownloadBreaksIt()
    {
        var path = File("a.bin", new byte[Large]);
        var link = Open(path);
        using var answer = await _client.GetAsync($"{link}/0", HttpCompletionOption.ResponseHeadersRead);
        System.IO.File.WriteAllBytes(path, Bytes(Large));
        await Assert.ThrowsAnyAsync<Exception>(() => answer.Content.CopyToAsync(Stream.Null));
        await Until(() => _share!.View is { Running: 0, Finished: 0 });
    }

    [Fact]
    public async Task ARunningDownloadOutlivesTheLinkAndNothingNewStarts()
    {
        var link = Open(File("a.bin", new byte[Large]));
        using var answer = await _client.GetAsync($"{link}/0", HttpCompletionOption.ResponseHeadersRead);
        _clock.Advance(599);
        Assert.True((await _client.GetAsync(link)).IsSuccessStatusCode);
        _clock.Advance(1);
        Assert.True(_share!.View is { HasExpired: true, Running: 1, Link: null });
        await Assert.ThrowsAnyAsync<HttpRequestException>(() => _client.GetAsync(link));
        Assert.Equal(Large, (await answer.Content.ReadAsByteArrayAsync()).Length);
        await Until(() => _share.View is { HasExpired: true, Content: null });
    }

    [Fact]
    public async Task AConnectionFromBeforeTheEndGetsNothingAfterIt()
    {
        var link = Open(File("a.bin", Bytes(10)));
        using var socket = await Connect(link);
        await Task.Delay(100);
        _clock.Jump(601);
        try
        {
            await socket.SendAsync(Encoding.ASCII.GetBytes($"GET {new Uri(link).AbsolutePath} HTTP/1.1\r\nHost: {new Uri(link).Authority}\r\n\r\n"));
            Assert.DoesNotContain("200", await ReadAll(socket));
        }
        catch (SocketException)
        {
        }
    }

    [Fact]
    public async Task StoppingEndsARunningDownloadAtOnce()
    {
        var link = Open(File("a.bin", new byte[Large]));
        using var answer = await _client.GetAsync($"{link}/0", HttpCompletionOption.ResponseHeadersRead);
        _share!.Stop();
        await Assert.ThrowsAnyAsync<Exception>(() => answer.Content.CopyToAsync(Stream.Null));
        await Assert.ThrowsAnyAsync<HttpRequestException>(() => _client.GetAsync(link));
        Assert.True(_share.View is { Content: null, Link: null, HasExpired: false, Running: 0 });
    }

    [Fact]
    public async Task ATextIsShownInTheLanguageOfTheApp()
    {
        var language = "vi";
        _share = new(() => Core.Texts.For(language), () => [new("127.0.0.1", "Test", true)], _clock);
        _share.ShareText("m\u1ed9t <b>");
        var page = await _client.GetStringAsync(_share.View.Link);
        Assert.Contains("<html lang=\"vi\">", page);
        Assert.Contains("m\u1ed9t &lt;b&gt;", page);
        language = "en";
        Assert.Contains(">Copy</button>", await _client.GetStringAsync(_share.View.Link));
    }

    [Fact]
    public void WhatCannotBeSharedGivesAReasonAndOpensNothing()
    {
        IReadOnlyList<ShareNetwork> networks = [];
        _share = new(() => Core.Texts.For("en"), () => networks, _clock);
        _share.ShareText(" \r\n ");
        Assert.True(_share.View is { Problem: ShareProblem.NoText, Link: null });
        _share.ShareText(new string('a', 100_001));
        Assert.Equal(ShareProblem.TextTooLong, _share.View.Problem);
        _share.ShareFiles([_folder]);
        Assert.Equal(ShareProblem.NoFiles, _share.View.Problem);
        _share.ShareFiles(Enumerable.Repeat(File("a.txt", Bytes(1)), 201).ToList());
        Assert.Equal(ShareProblem.TooManyFiles, _share.View.Problem);
        _share.ShareText("a");
        Assert.True(_share.View is { Problem: ShareProblem.NoNetwork, Link: null });
        networks = [new("203.0.113.7", "Gone", true)];
        _share.ShareText("a");
        Assert.True(_share.View is { Problem: ShareProblem.NotOpened, Link: null, Content: null });
        networks = [new("127.0.0.1", "Test", true)];
        _share.ShareText("a");
        Assert.True(_share.View is { Problem: null, Link: not null });
    }

    [Fact]
    public async Task AnotherNetworkMovesTheLinkAndUnknownOnesAreRefused()
    {
        _share = new(() => Core.Texts.For("en"), () => [new("127.0.0.1", "One", true), new("127.0.0.2", "Two", true)], _clock);
        _share.ShareText("a");
        var first = _share.View.Link!;
        _share.Choose("8.8.8.8");
        Assert.Equal(first, _share.View.Link);
        _share.Choose("127.0.0.2");
        var second = new Uri(_share.View.Link!);
        Assert.Equal("127.0.0.2", second.Host);
        Assert.Equal(new Uri(first).AbsolutePath, second.AbsolutePath);
        Assert.True((await _client.GetAsync(second)).IsSuccessStatusCode);
        await Assert.ThrowsAnyAsync<HttpRequestException>(() => _client.GetAsync(first));
    }

    [Fact]
    public async Task ANewLinkEndsTheOldOne()
    {
        var first = Open(File("a.txt", Bytes(1)));
        _share!.ShareText("b");
        Assert.NotEqual(new Uri(first).AbsolutePath, new Uri(_share.View.Link!).AbsolutePath);
        await Assert.ThrowsAnyAsync<HttpRequestException>(() => _client.GetAsync(first));
    }

    [Fact]
    public void NothingIsSharedAfterTheEnd()
    {
        Open(File("a.txt", Bytes(1)));
        _share!.Dispose();
        _share.ShareText("b");
        Assert.True(_share.View is { Link: null, Content: null });
    }

    private string Open(params string[] paths) => Open(new ShareLimits(), paths);

    private string Open(ShareLimits limits, params string[] paths)
    {
        _share = new(() => Core.Texts.For("en"), () => [new("127.0.0.1", "Test", true)], _clock, limits);
        _share.ShareFiles(paths);
        return _share.View.Link!;
    }

    private string File(string name, byte[] content)
    {
        var path = Path.Combine(_folder, name);
        System.IO.File.WriteAllBytes(path, content);
        return path;
    }

    private static byte[] Bytes(int count) => Enumerable.Range(0, count).Select(index => (byte)(index * 31 + index / 251)).ToArray();

    private async Task<HttpResponseMessage> Get(string link, Action<HttpRequestMessage> change)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, link);
        change(request);
        return await _client.SendAsync(request);
    }

    private static async Task<Socket> Connect(string link)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        await socket.ConnectAsync(IPAddress.Loopback, new Uri(link).Port);
        return socket;
    }

    private static async Task<string> Raw(string link, string request)
    {
        using var socket = await Connect(link);
        await socket.SendAsync(Encoding.Latin1.GetBytes(request));
        return await ReadAll(socket);
    }

    private static async Task<string> ReadAll(Socket socket)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var all = new MemoryStream();
        var buffer = new byte[4096];
        while (await socket.ReceiveAsync(buffer, limit.Token) is > 0 and var count) all.Write(buffer, 0, count);
        return Encoding.UTF8.GetString(all.ToArray());
    }

    private static Task Until(Func<bool> isTrue) => Until(() => Task.FromResult(isTrue()));

    private static async Task Until(Func<Task<bool>> isTrue)
    {
        var watch = Stopwatch.StartNew();
        while (!await isTrue())
        {
            Assert.True(watch.ElapsedMilliseconds < 10_000, "It did not happen in time.");
            await Task.Delay(20);
        }
    }
}
