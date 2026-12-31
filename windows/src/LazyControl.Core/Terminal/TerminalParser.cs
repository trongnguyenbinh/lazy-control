using System.Buffers;
using System.Text;

namespace LazyControl.Core;

internal sealed class TerminalParser(TerminalInterpreter interpreter)
{
    private const int MaxSequence = 4096;
    private const int MaxNumbers = 32;
    private const int MaxNumber = 32_767;
    private const int LongestLetter = 4;
    private const char EscapeKey = '\u001b', Cancel = '\u0018', Substitute = '\u001a', Bell = '\a', Delete = '\u007f';
    private const char None = '\0';
    private const char SeveralMarks = '\uffff';
    private readonly byte[] _open = new byte[LongestLetter];
    private readonly int[] _numbers = new int[MaxNumbers];
    private int _openCount;
    private int _count;
    private int _size;
    private char _prefix;
    private char _mark;
    private bool _isDropped;
    private Place _place;

    private enum Place { Text, Escape, Sequence, String }

    public void Read(ReadOnlySpan<byte> bytes)
    {
        while (bytes.Length > 0)
        {
            var plain = _place == Place.Text && _openCount == 0 ? PlainLength(bytes) : 0;
            if (plain > 0) interpreter.Print(bytes[..plain]);
            else Take(bytes[0]);
            bytes = bytes[Math.Max(1, plain)..];
        }
    }

    private static int PlainLength(ReadOnlySpan<byte> bytes) =>
        bytes.IndexOfAnyExceptInRange((byte)' ', (byte)'~') is >= 0 and var length ? length : bytes.Length;

    private void Take(byte next)
    {
        _open[_openCount++] = next;
        while (_openCount > 0)
        {
            if (Rune.DecodeFromUtf8(_open.AsSpan(0, _openCount), out var letter, out var size) == OperationStatus.NeedMoreData) return;
            _openCount -= size;
            _open.AsSpan(size, _openCount).CopyTo(_open);
            Accept(letter, size);
        }
    }

    private void Accept(Rune letter, int size)
    {
        if (_place != Place.Text) _size += size;
        if (_place != Place.Text && _size > MaxSequence) _place = Place.Text;
        if (letter.Value == EscapeKey) Begin(size);
        else if (letter.Value is Cancel or Substitute) _place = Place.Text;
        else if (_place == Place.String) _place = letter.Value == Bell ? Place.Text : Place.String;
        else if (Rune.IsControl(letter)) interpreter.Control((char)letter.Value);
        else if (_place == Place.Text || !letter.IsAscii) Print(letter);
        else if (_place == Place.Escape) InEscape((char)letter.Value);
        else InSequence((char)letter.Value);
    }

    private void Begin(int size)
    {
        (_place, _size, _count, _prefix, _mark, _isDropped) = (Place.Escape, size, 0, None, None, false);
    }

    private void Print(Rune letter)
    {
        _place = Place.Text;
        if (letter.IsAscii) interpreter.Print([(byte)letter.Value]);
        else interpreter.Print(letter);
    }

    private void InEscape(char letter)
    {
        if (letter < '0') AddMark(letter);
        else if (_mark == None && letter == '[') _place = Place.Sequence;
        else if (_mark == None && letter is ']' or 'P' or 'X' or '^' or '_') _place = Place.String;
        else
        {
            _place = Place.Text;
            interpreter.Escape(_mark, letter);
        }
    }

    private void InSequence(char letter)
    {
        if (letter >= '@')
        {
            _place = Place.Text;
            if (!_isDropped) interpreter.Sequence(_prefix, _mark, _numbers.AsSpan(0, _count), letter);
        }
        else if (letter < '0') AddMark(letter);
        else if (_mark != None || letter == ':') _isDropped = true;
        else if (letter == ';') NextNumber();
        else if (letter <= '9') AddDigit(letter - '0');
        else if (_count == 0 && _prefix == None) _prefix = letter;
        else _isDropped = true;
    }

    private void AddMark(char letter) => _mark = _mark == None ? letter : SeveralMarks;

    private void NextNumber()
    {
        if (_count == 0) _numbers[_count++] = 0;
        if (_count == MaxNumbers) _isDropped = true;
        else _numbers[_count++] = 0;
    }

    private void AddDigit(int digit)
    {
        if (_count == 0) _numbers[_count++] = 0;
        ref var number = ref _numbers[_count - 1];
        number = Math.Min(number * 10 + digit, MaxNumber);
    }
}
