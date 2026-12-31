using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using LazyControl.Core;
using Microsoft.Win32;

namespace LazyControl;

public sealed class AppInstance
{
    public const string TrayArgument = "--tray";
    private const string Argument = "--instance";
    private const string SendArgument = "--send";
    private const int MaxNameLength = 20;
    private readonly string _suffix;

    private AppInstance(string suffix)
    {
        _suffix = suffix;
        DataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), KeyName);
    }

    public string DataFolder { get; }
    public string KeyName => $"LazyControl{_suffix}";
    public string ReceivingFolder => Path.Combine(Downloads(), LinkName);
    public string MutexName => $@"Local\LazyControl.App{_suffix}";
    public PcNetworkOptions Network => _suffix.Length == 0 ? new() : new() { Bind = IPAddress.Loopback, Port = 0, Discover = false };
    public string StartArguments => _suffix.Length == 0 ? TrayArgument : $"{TrayArgument} {Argument} {_suffix[1..]}";
    public string LinkName => $"Lazy Control{_suffix}";
    public string SendArguments => _suffix.Length == 0 ? SendArgument : $"{Argument} {_suffix[1..]} {SendArgument}";
    private string SettingsKey => $@"Software\{KeyName}";

    public static AppInstance From(string[] args)
    {
        var own = args.TakeWhile(arg => arg != SendArgument).ToList();
        if (!own.Contains(Argument)) return new("");
        var name = own.SkipWhile(arg => arg != Argument).Skip(1).FirstOrDefault() ?? "";
        if (name.Length is 0 or > MaxNameLength || !name.All(char.IsAsciiLetterOrDigit))
            throw new ArgumentException($"{Argument} needs a name of 1 to {MaxNameLength} letters or digits.");
        return new($"-{name}");
    }

    public static IReadOnlyList<string>? SentPaths(string[] args) =>
        args.Contains(SendArgument) ? args.SkipWhile(arg => arg != SendArgument).Skip(1).ToList() : null;

    public string? ReadText(string name)
    {
        using var settings = Registry.CurrentUser.OpenSubKey(SettingsKey);
        return settings?.GetValue(name) as string;
    }

    public bool ReadSwitch(string name)
    {
        using var settings = Registry.CurrentUser.OpenSubKey(SettingsKey);
        return settings?.GetValue(name) is 1;
    }

    public void Write(string name, object value)
    {
        using var settings = Registry.CurrentUser.CreateSubKey(SettingsKey);
        settings.SetValue(name, value);
    }

    private static string Downloads()
    {
        var result = SHGetKnownFolderPath(new("374DE290-123F-4565-9164-39C4925E467B"), 0, 0, out var path);
        try
        {
            return result == 0
                ? Marshal.PtrToStringUni(path)!
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        }
        finally
        {
            Marshal.FreeCoTaskMem(path);
        }
    }

    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath(in Guid folder, uint flags, nint token, out nint path);
}
