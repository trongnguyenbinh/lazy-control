using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace LazyControl.Trial.Lan;

public delegate Task<string> RunAdb(IReadOnlyList<string> arguments, CancellationToken cancellationToken);

public sealed partial class Adb(RunAdb run)
{
    private const string Page = "io.github.hlgaukll.lazycontrol/.touchtest.TouchTestActivity";
    private const string Socket = "localabstract:lazycontrol.touchtest";
    private const string SeveralDevices = "more than one device";
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

    public static Adb At(string path) => new((arguments, cancellationToken) => RunAsync(path, arguments, cancellationToken));

    public Task StartAsync(CancellationToken cancellationToken) => run(["start-server"], cancellationToken);

    public async Task<string> AddressAsync(CancellationToken cancellationToken)
    {
        var shown = await run(["shell", "ip", "-f", "inet", "addr", "show", "wlan0"], cancellationToken).ConfigureAwait(false);
        return InetAddress().Match(shown) is { Success: true } match
            ? match.Groups[1].Value
            : throw new TrialException("The device has no Wi-Fi address. Turn on Wi-Fi there.");
    }

    public Task OpenPageAsync(CancellationToken cancellationToken) =>
        run(["shell", "am", "start", "--activity-single-top", "-n", Page], cancellationToken);

    public async Task<int> ForwardAsync(CancellationToken cancellationToken)
    {
        var shown = await run(["forward", "tcp:0", Socket], cancellationToken).ConfigureAwait(false);
        return int.TryParse(shown.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var port)
            ? port
            : throw new TrialException("adb did not name the port it forwards.");
    }

    public Task RemoveAsync(int port) =>
        run(["forward", "--remove", string.Create(CultureInfo.InvariantCulture, $"tcp:{port}")], CancellationToken.None);

    public static string Explain(IReadOnlyList<string> arguments, string error)
    {
        var text = $"adb {string.Join(' ', arguments)} failed. {error.Trim()}";
        return error.Contains(SeveralDevices, StringComparison.Ordinal)
            ? text + Environment.NewLine + "Unplug the others, or set the variable ANDROID_SERIAL to one of the names that adb devices shows."
            : text;
    }

    private static async Task<string> RunAsync(string path, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var isStart = arguments is ["start-server"];
        var start = new ProcessStartInfo(path, arguments) { UseShellExecute = false, RedirectStandardOutput = !isStart, RedirectStandardError = !isStart };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Limit);
        Process? process = null;
        try
        {
            process = Process.Start(start) ?? throw new TrialException("adb did not start.");
            var output = isStart ? Task.FromResult("") : process.StandardOutput.ReadToEndAsync(timeout.Token);
            var error = isStart ? Task.FromResult("") : process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            if (process.ExitCode != 0) throw new TrialException(Explain(arguments, await error.ConfigureAwait(false)));
            return await output.ConfigureAwait(false);
        }
        catch (Win32Exception failure)
        {
            throw new TrialException($"adb could not be started at {path}: {failure.Message}");
        }
        catch (OperationCanceledException)
        {
            if (process is { HasExited: false }) process.Kill();
            if (cancellationToken.IsCancellationRequested) throw;
            throw new TrialException($"adb {string.Join(' ', arguments)} did not end within {Limit.TotalSeconds} s.");
        }
        finally
        {
            process?.Dispose();
        }
    }

    [GeneratedRegex(@"inet (\d+\.\d+\.\d+\.\d+)")]
    private static partial Regex InetAddress();
}
