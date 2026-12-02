using VoicePrompt.Core;

namespace VoicePrompt.Tests;

public class TextInserterTests
{
    [Fact]
    public void TextInserter_inserts_at_caret_in_middle()
    {
        // Why: dictated chunks must land where the caret was, in order, not at the end of the text.
        var inserter = new TextInserter(3);
        var (t1, _, _) = inserter.Insert("甲乙丙丁戊己", "一");
        var (t2, caret, _) = inserter.Insert(t1, "二");
        Assert.Equal("甲乙丙一二丁戊己", t2);
        Assert.Equal(5, caret);
    }

    [Fact]
    public void Adjacent_english_chunks_get_a_space()
    {
        // Why: trimmed segments would otherwise glue English words together ("deployto server").
        var inserter = new TextInserter(0);
        var (t1, _, _) = inserter.Insert("", "deploy");
        var (t2, caret, inserted) = inserter.Insert(t1, "to server");
        Assert.Equal("deploy to server", t2);
        Assert.Equal(" to server", inserted);
        Assert.Equal(t2.Length, caret);
    }

    [Fact]
    public void Space_is_added_between_existing_english_and_chunk_in_middle()
    {
        // Why: after-stop text inserted right after existing English must not fuse with it.
        var inserter = new TextInserter(5);
        var (t, caret, _) = inserter.Insert("helloworld", "big");
        Assert.Equal("hello bigworld", t);
        Assert.Equal(9, caret);
    }

    [Theory]
    [InlineData("我要", "部署", "我要部署")]
    [InlineData("API", "部署", "API部署")]
    [InlineData("", "deploy", "deploy")]
    public void No_space_when_either_side_is_not_ascii_alphanumeric(string existing, string chunk, string expected)
    {
        // Why: Chinese text needs no separators and the start of an empty box must not get a leading space.
        var inserter = new TextInserter(existing.Length);
        var (t, caret, _) = inserter.Insert(existing, chunk);
        Assert.Equal(expected, t);
        Assert.Equal(expected.Length, caret);
    }
}
