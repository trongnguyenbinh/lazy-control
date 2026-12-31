using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using LazyControl.Core;

namespace LazyControl;

public sealed class SendToMenu(AppInstance instance, Action<IReadOnlyList<string>> received) : IDisposable
{
    private const int AnyProcess = -1;
    private const int ConnectMs = 3000;
    private static readonly TimeSpan ReadLimit = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(1);
    private CancellationTokenSource? _listening;

    private string LinkPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SendTo), $"{instance.LinkName}.lnk");

    public void SetOn(bool on)
    {
        Dispose();
        if (!on)
        {
            File.Delete(LinkPath);
            return;
        }
        _listening = new();
        _ = ListenAsync(_listening.Token);
        CreateLink();
    }

    public void Dispose()
    {
        _listening?.Cancel();
        _listening = null;
    }

    public static bool Hand(AppInstance instance, IReadOnlyList<string> paths)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", PipeName(instance), PipeDirection.Out, PipeOptions.CurrentUserOnly);
            pipe.Connect(ConnectMs);
            _ = AllowSetForegroundWindow(AnyProcess);
            pipe.Write(SentPaths.Write(paths));
            return true;
        }
        catch (Exception error) when (error is IOException or TimeoutException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string PipeName(AppInstance instance)
    {
        using var process = Process.GetCurrentProcess();
        return $"{instance.KeyName}.Send.{process.SessionId}";
    }

    private async Task ListenAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(PipeName(instance), PipeDirection.In, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
                if (await ReadAsync(pipe, cancellationToken).ConfigureAwait(false) is { Count: > 0 } paths) received(paths);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or OperationCanceledException)
            {
                await Task.Delay(RetryDelay, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    private static async Task<IReadOnlyList<string>> ReadAsync(Stream pipe, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(ReadLimit);
        var content = new byte[SentPaths.MaxSize];
        var length = await pipe.ReadAtLeastAsync(content, content.Length, throwOnEndOfStream: false, limit.Token).ConfigureAwait(false);
        return SentPaths.Read(content.AsSpan(0, length));
    }

    private void CreateLink()
    {
        try
        {
            var link = (IShellLink)new ShellLink();
            link.SetPath(Environment.ProcessPath!);
            link.SetArguments(instance.SendArguments);
            ((IPersistFile)link).Save(LinkPath, true);
        }
        catch (COMException error)
        {
            throw new IOException(error.Message, error);
        }
    }

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int process);

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink;

    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLink
    {
        void GetPath();
        void GetIDList();
        void SetIDList();
        void GetDescription();
        void SetDescription();
        void GetWorkingDirectory();
        void SetWorkingDirectory();
        void GetArguments();
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string arguments);
        void GetHotkey();
        void SetHotkey();
        void GetShowCmd();
        void SetShowCmd();
        void GetIconLocation();
        void SetIconLocation();
        void SetRelativePath();
        void Resolve();
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string path);
    }
}
