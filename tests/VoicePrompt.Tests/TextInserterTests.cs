using VoicePrompt.Core;

namespace VoicePrompt.Tests;

public class TextInserterTests
{
    [Fact]
    public void TextInserter_inserts_at_caret_in_middle()
    {
        // Why: dictated chunks must land where the caret was, in order, not at the end of the text.
        var inserter = new TextInserter(3);
        var (t1, _) = inserter.Insert("AAABBB", "x");
        var (t2, caret) = inserter.Insert(t1, "y");
        Assert.Equal("AAAxyBBB", t2);
        Assert.Equal(5, caret);
    }
}
