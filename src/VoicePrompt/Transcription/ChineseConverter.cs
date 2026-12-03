using System.IO;
using System.Text.RegularExpressions;
using OpenCCNET;

namespace VoicePrompt.Transcription;

// Simplified -> Taiwan Traditional with phrase/idiom conversion (equivalent to OpenCC s2twp).
public static class ChineseConverter
{
    // Dictionaries are copied next to the executable by the OpenCCNET package.
    // Lazy<T> guarantees the one-time Initialize runs exactly once, even under concurrent callers.
    private static readonly Lazy<bool> Initialized = new(() =>
    {
        ZhConverter.Initialize(
            Path.Combine(AppContext.BaseDirectory, "Dictionary"),
            Path.Combine(AppContext.BaseDirectory, "JiebaResource"),
            isParallelEnabled: false,
            segmentMode: SegmentMode.MaxMatch);
        return true;
    });

    public static string ToTraditional(string text)
    {
        _ = Initialized.Value;
        return ZhConverter.ToTWFromHans(text, isIdiomConvert: true);
    }

    private static readonly Regex Cjk = new(@"\p{IsCJKUnifiedIdeographs}");
    private static readonly Regex Comma = new(@" *, *");

    // In a segment containing Chinese, ASCII commas become '，' (padding spaces dropped);
    // thousands separators (digit,digit) and English-only segments are left alone.
    public static string FullWidthCommas(string text)
    {
        if (!Cjk.IsMatch(text)) return text;
        return Comma.Replace(text, m =>
        {
            int before = m.Index + m.Value.IndexOf(',') - 1;
            int after = m.Index + m.Value.IndexOf(',') + 1;
            bool thousands = before >= 0 && after < text.Length && char.IsAsciiDigit(text[before]) && char.IsAsciiDigit(text[after]);
            return thousands ? m.Value : "，";
        });
    }
}
