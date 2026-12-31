using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace ScreenTrial;

internal sealed class Page : IDisposable
{
    private const string Host = "trial.lazycontrol";
    private const int DeleteTries = 10;
    private const int DeletePause = 200;
    private const int ExitWait = 5000;
    private const int ClockTries = 20;

    private readonly CoreWebView2Environment _environment;
    private readonly CoreWebView2Controller _controller;
    private readonly string _folder;
    private TaskCompletionSource<double>? _clock;
    private double _offset;

    private Page(CoreWebView2Environment environment, CoreWebView2Controller controller, string folder)
    {
        _environment = environment;
        _controller = controller;
        _folder = folder;
    }

    public event Action<JsonElement>? Received;

    public static async Task<Page> OpenAsync(string name, nint parent, int width, int height)
    {
        var folder = Path.Combine(Path.GetTempPath(), $"ScreenTrial-{Environment.ProcessId}-{name}");
        var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: folder);
        var controller = await environment.CreateCoreWebView2ControllerAsync(parent);
        controller.Bounds = new System.Drawing.Rectangle(0, 0, width, height);
        var page = new Page(environment, controller, folder);
        var core = controller.CoreWebView2;
        core.SetVirtualHostNameToFolderMapping(Host, Path.Combine(AppContext.BaseDirectory, "ui"), CoreWebView2HostResourceAccessKind.DenyCors);
        var address = $"https://{Host}/{name}.html";
        core.NavigationStarting += (_, args) => args.Cancel = args.Uri != address;
        core.WebMessageReceived += (_, args) =>
        {
            if (args.Source == address) page.Receive(JsonDocument.Parse(args.WebMessageAsJson).RootElement);
        };
        var loaded = new TaskCompletionSource();
        core.NavigationCompleted += (_, _) => loaded.TrySetResult();
        core.Navigate(address);
        await loaded.Task;
        return page;
    }

    public async Task SetClockAsync()
    {
        var best = double.MaxValue;
        for (var index = 0; index < ClockTries; index++)
        {
            _clock = new TaskCompletionSource<double>();
            var sent = Clock.Now;
            Post(new { type = "ping" });
            var there = await _clock.Task;
            var back = Clock.Now;
            if (back - sent >= best) continue;
            best = back - sent;
            _offset = (sent + back) / 2 - there;
        }
    }

    public double ToHostTime(double pageTime) => pageTime + _offset;

    public CoreWebView2SharedBuffer Share(ulong size, bool isWritable, object about)
    {
        var buffer = _environment.CreateSharedBuffer(size);
        _controller.CoreWebView2.PostSharedBufferToScript(buffer,
            isWritable ? CoreWebView2SharedBufferAccess.ReadWrite : CoreWebView2SharedBufferAccess.ReadOnly, JsonSerializer.Serialize(about));
        return buffer;
    }

    public void Post(object message) => _controller.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(message));

    public double ProcessorTime()
    {
        var total = 0.0;
        foreach (var info in _environment.GetProcessInfos())
        {
            using var process = Process.GetProcessById(info.ProcessId);
            total += process.TotalProcessorTime.TotalMilliseconds;
        }
        return total;
    }

    private void Receive(JsonElement message)
    {
        if (message.GetProperty("type").GetString() == "clock") _clock?.TrySetResult(message.GetProperty("at").GetDouble());
        else Received?.Invoke(message);
    }

    public void Dispose()
    {
        using var browser = Process.GetProcessById((int)_controller.CoreWebView2.BrowserProcessId);
        _controller.Close();
        browser.WaitForExit(ExitWait);
        for (var index = 0; index < DeleteTries; index++)
        {
            try
            {
                Directory.Delete(_folder, true);
                return;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(DeletePause);
            }
        }
        Console.Error.WriteLine($"Left behind: {_folder}");
    }
}
