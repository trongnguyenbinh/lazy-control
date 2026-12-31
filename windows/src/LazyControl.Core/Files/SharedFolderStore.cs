using System.Text.Json;
using System.Text.Json.Serialization;

namespace LazyControl.Core;

public sealed class SharedFolderStore(string path)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(null, allowIntegerValues: false) }
    };

    public SharedFolderState Load()
    {
        try
        {
            var saved = JsonSerializer.Deserialize<SavedState>(File.ReadAllText(path), Options) ?? throw new JsonException();
            var devices = (saved.Devices ?? []).Select(Read).OfType<SharedDevice>().DistinctBy(device => device.Account).ToList();
            var toClose = (saved.ToClose ?? []).Where(SharePlace.IsSharedFolder).Select(folder => folder!).ToList();
            var state = new SharedFolderState(Checked(saved.Folder), Checked(saved.SharedAt), toClose, devices);
            if (state.Folder != saved.Folder || state.SharedAt != saved.SharedAt || devices.Count != saved.Devices?.Count
                || toClose.Count != saved.ToClose?.Count) KeepCopy();
            return state;
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return SharedFolderState.Empty;
        }
        catch (JsonException)
        {
            KeepCopy();
            return SharedFolderState.Empty;
        }
    }

    public void Save(SharedFolderState state)
    {
        var devices = state.Devices.Select(device => JsonSerializer.SerializeToElement(new SavedDevice(device.Account, device.Name, device.PcId,
            device.Right, UserSecret.Protect(device.Password), device.NewPassword is { } next ? UserSecret.Protect(next) : null, device.HasAccount),
            Options)).ToList();
        SafeFile.Write(path, JsonSerializer.Serialize(new SavedState(state.Folder, state.SharedAt, [.. state.ToClose], devices), Options));
    }

    private static string? Checked(string? folder) => SharePlace.IsSharedFolder(folder) ? folder : null;

    private static SharedDevice? Read(JsonElement entry)
    {
        try
        {
            if (entry.Deserialize<SavedDevice>(Options) is not { Account: not null, Name: not null, Password: not null } saved) return null;
            var device = new SharedDevice(saved.Account, saved.Name, saved.PcId, saved.Right, UserSecret.Unprotect(saved.Password),
                saved.NewPassword is { } next ? UserSecret.Unprotect(next) : null, saved.HasAccount);
            return device.IsValid ? device : null;
        }
        catch (Exception error) when (error is JsonException or InvalidDataException)
        {
            return null;
        }
    }

    private void KeepCopy() => File.Copy(path, path + ".bad", overwrite: true);

    private sealed record SavedState(string? Folder, string? SharedAt, List<string?>? ToClose, List<JsonElement>? Devices);

    private sealed record SavedDevice(string? Account, string? Name, string? PcId, FolderRight? Right, string? Password, string? NewPassword,
        bool HasAccount);
}
