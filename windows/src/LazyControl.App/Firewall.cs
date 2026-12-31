using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace LazyControl;

internal static class Firewall
{
    private const string RuleName = "Lazy Control";
    private const int CancelledByUser = 1223;

    public static async Task<bool?> AskAsync()
    {
        var program = Environment.ProcessPath!;
        if (program.Contains('%')) return false;
        var netsh = $"\"{Path.Combine(Environment.SystemDirectory, "netsh.exe")}\" advfirewall firewall";
        var remove = $"{netsh} delete rule name=all dir=in program=\"{program}\"";
        var add = $"{netsh} add rule name=\"{RuleName}\" dir=in action=allow program=\"{program}\" profile=private";
        try
        {
            using var elevated = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"))
            {
                Arguments = $"/d /v:off /s /c \"{remove} & {add}\"", Verb = "runas", UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = Environment.SystemDirectory
            });
            if (elevated is null) return false;
            await elevated.WaitForExitAsync();
            return elevated.ExitCode == 0;
        }
        catch (Win32Exception error)
        {
            return error.NativeErrorCode == CancelledByUser ? null : false;
        }
    }
}
