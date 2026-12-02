namespace VoicePrompt.Core;

public sealed class TextInserter
{
    private int _index;

    public TextInserter(int startIndex) => _index = startIndex;

    public (string text, int caret) Insert(string current, string chunk)
    {
        int at = Math.Clamp(_index, 0, current.Length);
        var text = current.Insert(at, chunk);
        _index = at + chunk.Length;
        return (text, _index);
    }
}
