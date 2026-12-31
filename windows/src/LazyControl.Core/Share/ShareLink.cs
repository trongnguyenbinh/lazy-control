using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace LazyControl.Core;

public sealed record ShareTarget(SharedFile? File)
{
    public bool IsPage => File is null;
}

public sealed class ShareLink(ShareContent content)
{
    private const int SecretSize = 32;
    private const int TagSize = 8;
    private readonly byte[] _start = Encoding.ASCII.GetBytes($"/{Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(SecretSize))}");
    private readonly string _tag = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(TagSize));
    private readonly Dictionary<string, SharedFile> _files = content.Files.Select((file, index) => (file, index))
        .ToDictionary(entry => string.Create(CultureInfo.InvariantCulture, $"/{entry.index}"), entry => entry.file);

    public ShareContent Content => content;
    public string Secret => Encoding.ASCII.GetString(_start.AsSpan(1));
    public string Tag => $"\"{_tag}\"";

    public ShareTarget? Find(string target)
    {
        var asked = Encoding.UTF8.GetBytes(target);
        if (asked.Length < _start.Length || !CryptographicOperations.FixedTimeEquals(asked.AsSpan(0, _start.Length), _start)) return null;
        var rest = target[_start.Length..];
        if (rest.Length == 0) return new(File: null);
        return _files.TryGetValue(rest, out var file) ? new(file) : null;
    }
}
