using System.IO;
using System.Text.Json;
using System.Windows.Threading;
using LazyControl.Core;
using Microsoft.Win32;

namespace LazyControl.AppTests;

public sealed class CableStateTests : IDisposable
{
    private readonly string _name = $"T{Guid.NewGuid():N}"[..20];
    private readonly List<JsonElement> _posts = [];
    private readonly AppHost _host;
    private readonly UiBridge _bridge;
    private volatile int _problem = 22;

    public CableStateTests()
    {
        _host = new(Dispatcher.CurrentDispatcher, AppInstance.From(["--instance", _name]),
            adapters: () => [new([@"USB\Class_E0&SubClass_01&Prot_03"], _problem)]);
        _bridge = new(_host, json => _posts.Add(JsonDocument.Parse(json).RootElement), _ => { }, _ => { });
    }

    public void Dispose()
    {
        _bridge.Dispose();
        _host.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree($@"Software\LazyControl-{_name}", throwOnMissingSubKey: false);
        if (Directory.Exists(_host.Instance.DataFolder)) Directory.Delete(_host.Instance.DataFolder, recursive: true);
    }

    [Fact]
    public void ThePageHearsOfADisabledAdapterAndOfItsEnd()
    {
        UiThread.Receive(_bridge, """{"action":"ready"}""");
        Assert.True(UiThread.Until(() => Shown() == true, 10000));
        _problem = 0;
        Assert.True(UiThread.Until(() => Shown() == false, 10000));
    }

    private bool? Shown() => _posts.Where(post => post.GetProperty("type").GetString() == "state")
        .Select(post => (bool?)post.GetProperty("pcs").GetProperty("hasDisabledCable").GetBoolean()).LastOrDefault();
}
