using VoicePrompt.Transcription;

namespace VoicePrompt.Tests;

public class ChineseConverterTests
{
    // Why: large-v3-turbo often emits Simplified; the user pastes this into prompts and wants Taiwan usage.
    [Fact] public void Converts_to_taiwan_phrases() => Assert.Equal("我用這個軟體寫程式", ChineseConverter.ToTraditional("我用这个软件写程序"));
    [Fact] public void Keeps_english_untouched() => Assert.Equal("部署到 server 上的 API", ChineseConverter.ToTraditional("部署到 server 上的 API"));
    [Fact] public void Already_traditional_is_unchanged() => Assert.Equal("今天天氣很好", ChineseConverter.ToTraditional("今天天氣很好"));
}

public class FullWidthCommaTests
{
    // Why: Whisper emits ASCII ',' but '。' in Chinese text; the user wants consistent full-width Chinese punctuation.
    [Fact] public void Chinese_comma_becomes_full_width() => Assert.Equal("我先寫程式，然後測試。", ChineseConverter.FullWidthCommas("我先寫程式,然後測試。"));
    // Why: Whisper sometimes pads the comma with spaces; a full-width comma needs none.
    [Fact] public void Spaces_around_comma_are_dropped() => Assert.Equal("用 Python，然後 deploy", ChineseConverter.FullWidthCommas("用 Python , 然後 deploy"));
    // Why: in a Chinese sentence even a comma between two English words is Chinese punctuation.
    [Fact] public void Comma_between_english_words_in_chinese_sentence_converts() => Assert.Equal("我會 Python，Java 跟 Go", ChineseConverter.FullWidthCommas("我會 Python, Java 跟 Go"));
    // Why: a thousands separator is part of the number, not punctuation.
    [Fact] public void Thousands_separator_is_kept() => Assert.Equal("大約 1,000 個", ChineseConverter.FullWidthCommas("大約 1,000 個"));
    // Why: a pure English segment should stay normal English.
    [Fact] public void English_only_segment_is_unchanged() => Assert.Equal("Hello, world", ChineseConverter.FullWidthCommas("Hello, world"));
}
