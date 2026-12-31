using System.IO;
using System.Text.Json;
using System.Windows.Threading;
using LazyControl.Core;
using Microsoft.Win32;

namespace LazyControl.AppTests;

public sealed class MouseTests : IDisposable
{
    private readonly string _name = $"T{Guid.NewGuid():N}"[..20];
    private readonly List<JsonElement> _posts = [];
    private readonly AppHost _host;
    private readonly UiBridge _bridge;

    public MouseTests()
    {
        _host = new(Dispatcher.CurrentDispatcher, Instance());
        _bridge = new(_host, json => _posts.Add(JsonDocument.Parse(json).RootElement), _ => { }, _ => { });
        Receive("""{"action":"ready"}""");
    }

    public void Dispose()
    {
        _bridge.Dispose();
        _host.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree($@"Software\LazyControl-{_name}", throwOnMissingSubKey: false);
        if (Directory.Exists(_host.Instance.DataFolder)) Directory.Delete(_host.Instance.DataFolder, recursive: true);
    }

    [Fact]
    public void EverythingIsOffAtFirst() => AssertShown(false, "None", false);

    [Theory]
    [InlineData(null, CrossingKey.None)]
    [InlineData("", CrossingKey.None)]
    [InlineData("None", CrossingKey.None)]
    [InlineData("Ctrl", CrossingKey.Ctrl)]
    [InlineData("Shift", CrossingKey.Shift)]
    [InlineData("Alt", CrossingKey.Alt)]
    [InlineData("ctrl", CrossingKey.None)]
    [InlineData("1", CrossingKey.None)]
    [InlineData("Ctrl, Shift", CrossingKey.None)]
    [InlineData("Win", CrossingKey.None)]
    public void ASavedKeyIsChecked(string? saved, CrossingKey key)
    {
        if (saved is not null) Instance().Write("CrossingKey", saved);
        using var next = new AppHost(Dispatcher.CurrentDispatcher, Instance());
        Assert.Equal(key, next.Controller.CrossingKey);
    }

    [Theory]
    [InlineData("1")]
    [InlineData(2)]
    [InlineData("on")]
    public void AWrongSavedSwitchIsOff(object saved)
    {
        Instance().Write("FindPointer", saved);
        using var next = new AppHost(Dispatcher.CurrentDispatcher, Instance());
        Assert.False(next.Mouse.FindsPointer);
    }

    [Fact]
    public void TheChoicesAreShownAndKept()
    {
        Receive("""{"action":"crossingKey","key":"Shift"}""");
        Receive("""{"action":"findPointer","enabled":true}""");
        AssertShown(false, "Shift", true);
        Assert.Equal(CrossingKey.Shift, _host.Controller.CrossingKey);
        using (var next = new AppHost(Dispatcher.CurrentDispatcher, Instance()))
        {
            Assert.Equal(CrossingKey.Shift, next.Controller.CrossingKey);
            Assert.True(next.Mouse.FindsPointer);
        }
        Receive("""{"action":"crossingKey","key":"None"}""");
        Receive("""{"action":"findPointer","enabled":false}""");
        AssertShown(false, "None", false);
    }

    [Fact]
    public void TheLockIsShownAndNotKept()
    {
        Receive("""{"action":"pointerLock","enabled":true}""");
        AssertShown(true, "None", false);
        Assert.True(_host.Controller.Locked);
        using (var next = new AppHost(Dispatcher.CurrentDispatcher, Instance())) Assert.False(next.Controller.Locked);
        _host.Controller.SetLocked(false);
        Receive("""{"action":"returnLocal"}""");
        AssertShown(false, "None", false);
    }

    [Theory]
    [InlineData("""{"action":"crossingKey"}""")]
    [InlineData("""{"action":"crossingKey","key":"Win"}""")]
    [InlineData("""{"action":"crossingKey","key":2}""")]
    [InlineData("""{"action":"findPointer"}""")]
    [InlineData("""{"action":"findPointer","enabled":"yes"}""")]
    [InlineData("""{"action":"pointerLock"}""")]
    public void AWrongCommandChangesNothing(string json)
    {
        Receive(json);
        Receive("""{"action":"ready"}""");
        AssertShown(false, "None", false);
        Assert.Null(Instance().ReadText("CrossingKey"));
    }

    [Fact]
    public void AShakeIsReportedOnlyWhileTheSwitchIsOn()
    {
        var shaken = 0;
        _host.Mouse.Shaken += () => shaken++;
        Shake();
        Assert.Equal(0, shaken);
        Receive("""{"action":"findPointer","enabled":true}""");
        Shake();
        Assert.Equal(1, shaken);
    }

    [Fact]
    public void AShakeWithAHeldButtonIsNotReported()
    {
        var shaken = 0;
        _host.Mouse.Shaken += () => shaken++;
        Receive("""{"action":"findPointer","enabled":true}""");
        _host.Controller.Router.Button(MouseButtons.Left, true);
        Shake();
        Assert.Equal(0, shaken);
    }

    private void Shake()
    {
        for (var stroke = 0; stroke < 8; stroke++) _host.Mouse.Moved(stroke % 2 == 0 ? 400 : 700, 300);
    }

    private AppInstance Instance() => AppInstance.From(["--instance", _name]);

    private void Receive(string json) => UiThread.Receive(_bridge, json);

    private void AssertShown(bool isLocked, string key, bool findsPointer)
    {
        var mouse = _posts.Last(json => json.GetProperty("type").GetString() == "state").GetProperty("mouse");
        Assert.Equal(isLocked, mouse.GetProperty("locked").GetBoolean());
        Assert.Equal(key, mouse.GetProperty("crossingKey").GetString());
        Assert.Equal(findsPointer, mouse.GetProperty("findsPointer").GetBoolean());
    }
}
