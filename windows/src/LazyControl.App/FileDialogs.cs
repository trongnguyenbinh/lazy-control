using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace LazyControl;

public static class FileDialogs
{
    public static IReadOnlyList<string> ChooseFiles()
    {
        var dialog = new OpenFileDialog { Multiselect = true, DereferenceLinks = false };
        return dialog.ShowDialog(Application.Current.MainWindow) == true ? dialog.FileNames : [];
    }

    public static IReadOnlyList<string> ChooseFolders()
    {
        var dialog = new OpenFolderDialog { Multiselect = true };
        return dialog.ShowDialog(Application.Current.MainWindow) == true ? dialog.FolderNames : [];
    }

    public static string? ChooseFolder(string current)
    {
        var dialog = new OpenFolderDialog { InitialDirectory = Directory.Exists(current) ? current : "" };
        return dialog.ShowDialog(Application.Current.MainWindow) == true ? dialog.FolderName : null;
    }

    public static void Open(string folder)
    {
        Directory.CreateDirectory(folder);
        Process.Start(new ProcessStartInfo(folder + Path.DirectorySeparatorChar) { UseShellExecute = true })?.Dispose();
    }
}
