using System.Diagnostics;

namespace LazyControl.Core;

public static class SafeFile
{
    private const int ReplaceLimitMs = 200;
    private const int ReplaceRetryMs = 20;

    public static void Write(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, content);
        var waited = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                File.Move(temporary, path, overwrite: true);
                return;
            }
            catch (Exception error) when (waited.ElapsedMilliseconds + ReplaceRetryMs < ReplaceLimitMs
                && error is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(ReplaceRetryMs);
            }
        }
    }
}
