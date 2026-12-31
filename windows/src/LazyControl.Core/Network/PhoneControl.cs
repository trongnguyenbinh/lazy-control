using System.Text;
using System.Text.Json.Serialization;

namespace LazyControl.Core;

public enum PhoneState { Off, Locked, Ready }

[JsonNumberHandling(JsonNumberHandling.Strict)]
public sealed record PhoneControl([property: JsonRequired] string State, [property: JsonRequired] bool Typing)
{
    private const string Off = "off";
    private const string Locked = "locked";
    private const string Ready = "ready";

    public static PhoneControl Of(PhoneState state) => new(state switch
    {
        PhoneState.Ready => Ready,
        PhoneState.Locked => Locked,
        _ => Off
    }, state != PhoneState.Off);

    [JsonIgnore]
    public PhoneState Known => State switch
    {
        Ready => PhoneState.Ready,
        Locked => PhoneState.Locked,
        _ => PhoneState.Off
    };

    [JsonIgnore]
    public bool IsReady => Known == PhoneState.Ready;

    [JsonIgnore]
    public bool CanType => IsReady && Typing;

    [JsonIgnore]
    public bool IsMouseOnly => IsReady && !Typing;

    public PhoneControl Checked() => State is not null ? this : throw new InvalidDataException("The state of control is not valid.");
}

public static class PhoneText
{
    public const int MaxLength = 5000;
    public const int MaxSize = 15_000;
    private static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static string Clean(string text, out bool isCut)
    {
        var clean = string.Concat(text.Replace("\r\n", "\n").Replace('\r', '\n').Where(IsAllowed));
        isCut = clean.Length > MaxLength;
        if (!isCut) return clean;
        return clean[..(char.IsHighSurrogate(clean[MaxLength - 1]) ? MaxLength - 1 : MaxLength)];
    }

    public static string Read(byte[] content)
    {
        try
        {
            var text = Strict.GetString(content);
            return text.Length is > 0 and <= MaxLength && text.All(IsAllowed)
                ? text
                : throw new InvalidDataException("The text to write is not valid.");
        }
        catch (DecoderFallbackException)
        {
            throw new InvalidDataException("The text to write is not valid.");
        }
    }

    private static bool IsAllowed(char character) => character is '\n' or '\t' || !char.IsControl(character);
}
