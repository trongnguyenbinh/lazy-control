using System.Text.Json;
using System.Text.RegularExpressions;

namespace LazyControl.Core;

public sealed partial record ShareOffer(string Name, FolderRight Right, string User, string Password)
{
    private const int MaxPassword = 127;
    private const char FirstPrintable = ' ';
    private const char LastPrintable = '~';

    public bool IsValid => Name.Length > 0 && UserPattern().IsMatch(User)
        && Password.Length is > 0 and <= MaxPassword && Password.All(letter => letter is >= FirstPrintable and <= LastPrintable);

    public override string ToString() => $"{User}, {Right}";

    [GeneratedRegex(@"\A[A-Za-z0-9_-]{1,15}\\LazyControl-[0-9a-f]{8}\z")]
    private static partial Regex UserPattern();
}

public static class ShareMessage
{
    public const int MaxSize = 2048;
    private const string Ready = "ready";
    private const string Off = "off";
    private const string Read = "read";
    private const string Change = "change";
    private const string NoName = "?";

    public static byte[] Write(ShareOffer? offer) => PcJson.Write(offer is null
        ? new Fields(Off)
        : new Fields(Ready, offer.Name, offer.Right == FolderRight.Change ? Change : Read, offer.User, offer.Password));

    public static ShareOffer? Parse(byte[] content)
    {
        var fields = PcJson.Read<JsonElement>(content);
        if (fields.ValueKind != JsonValueKind.Object) throw Invalid();
        var state = TextOf(fields, "state");
        if (state == Off) return null;
        if (state != Ready) throw Invalid();
        var right = TextOf(fields, "access") switch
        {
            Read => FolderRight.Read,
            Change => FolderRight.Change,
            _ => throw Invalid()
        };
        var offer = new ShareOffer(TextOf(fields, "name"), right, TextOf(fields, "user"), TextOf(fields, "password"));
        return offer.IsValid ? offer with { Name = RemoteDevice.FromReportedName(NoName, offer.Name).Name } : throw Invalid();
    }

    private static string TextOf(JsonElement fields, string name)
    {
        try
        {
            return fields.TryGetProperty(name, out var field) && field.ValueKind == JsonValueKind.String ? field.GetString()! : throw Invalid();
        }
        catch (InvalidOperationException)
        {
            throw Invalid();
        }
    }

    private static InvalidDataException Invalid() => new("The message about the shared folder is not valid.");

    private sealed record Fields(string State, string? Name = null, string? Access = null, string? User = null, string? Password = null);
}
