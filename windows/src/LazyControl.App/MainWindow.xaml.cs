using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Shell;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace LazyControl;

public partial class MainWindow : Window
{
    private const string UiHost = "lazycontrol.example";
    private const string HomePage = $"https://{UiHost}/index.html";
    private const double ZoomStep = 1.1;
    private const double MinZoom = 0.25;
    private const double MaxZoom = 5;
    private static readonly string UiFolder = Path.Combine(AppContext.BaseDirectory, "ui");
    private const double MaximizedOverhang = 7;
    private static readonly WindowChrome PageDrawsTitleBar = new()
    {
        CaptionHeight = 0, NonClientFrameEdges = NonClientFrameEdges.Left | NonClientFrameEdges.Right | NonClientFrameEdges.Bottom
    };
    private readonly AppHost _host;
    private WebView2? _view;
    private UiBridge? _bridge;

    public MainWindow(AppHost host)
    {
        _host = host;
        InitializeComponent();
        IsVisibleChanged += async (_, _) =>
        {
            if (IsVisible) await OpenViewAsync();
            else CloseView();
        };
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        e.Cancel = true;
        Hide();
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        ViewHost.Margin = new Thickness(0, WindowState == WindowState.Maximized ? MaximizedOverhang : 0, 0, 0);
        _bridge?.SetMinimized(WindowState == WindowState.Minimized);
    }

    private async Task OpenViewAsync()
    {
        ErrorText.Text = "";
        WindowChrome.SetWindowChrome(this, PageDrawsTitleBar);
        var view = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.Transparent };
        _view = view;
        ViewHost.Children.Add(view);
        try
        {
            var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: Path.Combine(_host.Instance.DataFolder, "WebView2"));
            if (_view != view) return;
            await view.EnsureCoreWebView2Async(environment);
            if (_view != view) return;
            Connect(view, view.CoreWebView2);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            if (_view == view) ShowError(_host.Texts["app.noWebView"]);
        }
        catch (Exception error)
        {
            if (_view == view) ShowError(_host.Texts.Format("app.viewFailed", error.Message));
        }
    }

    private void Connect(WebView2 view, CoreWebView2 core)
    {
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsNonClientRegionSupportEnabled = true;
        core.Settings.IsGeneralAutofillEnabled = false;
        core.SetVirtualHostNameToFolderMapping(UiHost, UiFolder, CoreWebView2HostResourceAccessKind.DenyCors);
        core.NavigationStarting += (_, args) => args.Cancel = args.Uri != HomePage;
        core.NavigationCompleted += (_, args) =>
        {
            if (!args.IsSuccess && args.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
                Fail(args.WebErrorStatus.ToString());
        };
        core.NewWindowRequested += (_, args) => args.Handled = true;
        core.ProcessFailed += (_, args) =>
        {
            if (args.ProcessFailedKind is not (CoreWebView2ProcessFailedKind.BrowserProcessExited
                or CoreWebView2ProcessFailedKind.RenderProcessExited
                or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive)) return;
            Fail(args.ProcessFailedKind.ToString());
        };

        var bridge = new UiBridge(_host, Post, Zoom, command => Dispatcher.BeginInvoke(() => Apply(command)));
        _bridge = bridge;
        bridge.SetMinimized(WindowState == WindowState.Minimized);
        core.WebMessageReceived += (_, args) =>
        {
            if (args.Source == HomePage)
                bridge.Receive(args.WebMessageAsJson, (args.AdditionalObjects ?? []).OfType<CoreWebView2File>().Select(file => file.Path).ToList());
        };
        view.Source = new Uri(HomePage);

        void Post(string json)
        {
            try
            {
                core.PostWebMessageAsJson(json);
            }
            catch (Exception error)
            {
                Fail(error.Message);
            }
        }

        void Zoom(int direction) => view.ZoomFactor = direction == 0
            ? 1
            : Math.Clamp(view.ZoomFactor * Math.Pow(ZoomStep, direction), MinZoom, MaxZoom);

        void Fail(string reason) => Dispatcher.BeginInvoke(() =>
        {
            if (_view == view) ShowError(_host.Texts.Format("app.viewFailed", reason));
        });
    }

    private void Apply(WindowCommand command)
    {
        if (command == WindowCommand.Close) Close();
        else if (command == WindowCommand.Minimize) SystemCommands.MinimizeWindow(this);
        else if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
        else SystemCommands.MaximizeWindow(this);
    }

    private void ShowError(string message)
    {
        CloseView();
        WindowChrome.SetWindowChrome(this, null);
        ErrorText.Text = message;
    }

    private void CloseView()
    {
        _bridge?.Dispose();
        _bridge = null;
        ViewHost.Children.Clear();
        _view?.Dispose();
        _view = null;
    }
}
