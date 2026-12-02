using VoicePrompt.Transcription;

namespace VoicePrompt.Tests;

public class ChineseConverterTests
{
    // Why: large-v3-turbo often emits Simplified; the user pastes this into prompts and wants Taiwan usage.
    [Fact] public void Converts_to_taiwan_phrases() => Assert.Equal("我用這個軟體寫程式", ChineseConverter.ToTraditional("我用这个软件写程序"));
    [Fact] public void Keeps_english_untouched() => Assert.Equal("部署到 server 上的 API", ChineseConverter.ToTraditional("部署到 server 上的 API"));
    [Fact] public void Already_traditional_is_unchanged() => Assert.Equal("今天天氣很好", ChineseConverter.ToTraditional("今天天氣很好"));
}
