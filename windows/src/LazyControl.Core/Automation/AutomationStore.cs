using System.Text.Json;
using System.Text.Json.Serialization;

namespace LazyControl.Core;

public sealed class AutomationStore(string path)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(null, allowIntegerValues: false) }
    };

    private bool _isUnread;

    public IReadOnlyList<AutomationRule> Load()
    {
        try
        {
            return Read();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            _isUnread = true;
            return [];
        }
    }

    public void Save(IReadOnlyList<AutomationRule> rules)
    {
        if (_isUnread) throw new IOException("The saved rules could not be read, so they are not replaced.");
        SafeFile.Write(path, JsonSerializer.Serialize(rules.Select(rule => new SavedRule(rule.When, rule.Device, rule.Do, rule.IsOn)), Options));
    }

    private IReadOnlyList<AutomationRule> Read()
    {
        try
        {
            var saved = JsonSerializer.Deserialize<List<JsonElement>>(File.ReadAllText(path), Options) ?? throw new JsonException();
            var read = saved.Select(Read).OfType<AutomationRule>().Take(Automations.MaxRules).Select((rule, index) => rule with { Number = index + 1 }).ToList();
            var rules = read.Where((rule, index) => !read.Take(index).Any(rule.IsSame)).ToList();
            if (rules.Count != saved.Count) KeepCopy();
            return rules;
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return [];
        }
        catch (JsonException)
        {
            KeepCopy();
            return [];
        }
    }

    private static AutomationRule? Read(JsonElement entry)
    {
        try
        {
            return entry.Deserialize<SavedRule>(Options) is { When: { } when, Do: { } action } saved && saved.Device is null or { Length: > 0 }
                ? new(0, when, saved.Device, action, saved.IsOn)
                : null;
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    private void KeepCopy() => File.Copy(path, path + ".bad", overwrite: true);

    private sealed record SavedRule(AutomationEvent? When, string? Device, AutomationAction? Do, bool IsOn);
}
