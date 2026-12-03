using System.IO;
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
}
