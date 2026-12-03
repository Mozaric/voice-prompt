namespace VoicePrompt.Core;

public sealed class TextInserter
{
    private int _index;

    public TextInserter(int startIndex) => _index = startIndex;

    // Returns the new text, the new caret, and the exact string inserted (chunk plus an optional separating space).
    public (string text, int caret, string inserted) Insert(string current, string chunk)
    {
        int at = Math.Clamp(_index, 0, current.Length);
        // Trimmed segments would glue English words together, so separate two adjacent ASCII letters/digits.
        var inserted = at > 0 && chunk.Length > 0 && IsAsciiAlnum(current[at - 1]) && IsAsciiAlnum(chunk[0])
            ? " " + chunk
            : chunk;
        var text = current.Insert(at, inserted);
        _index = at + inserted.Length;
        return (text, _index, inserted);
    }

    private static bool IsAsciiAlnum(char c) => c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9');
}
