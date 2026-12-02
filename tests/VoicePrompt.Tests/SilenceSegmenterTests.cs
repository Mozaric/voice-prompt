using VoicePrompt.Audio;

namespace VoicePrompt.Tests;

public class SilenceSegmenterTests
{
    private const int Sr = SilenceSegmenter.SampleRate;

    private static float[] Speech(double sec)
    {
        var s = new float[(int)(sec * Sr)];
        for (int i = 0; i < s.Length; i++) s[i] = 0.3f * MathF.Sin(2 * MathF.PI * 440 * i / Sr);
        return s;
    }

    private static float[] Silence(double sec) => new float[(int)(sec * Sr)];

    private static float[] Cat(params float[][] parts) => parts.SelectMany(p => p).ToArray();

    // Why: a sentence ends at a real pause; per-pause mode must emit it without waiting for stop.
    [Fact]
    public void Cuts_after_0_8s_silence_following_speech()
    {
        var seg = new SilenceSegmenter();
        var result = seg.Push(Cat(Speech(2), Silence(0.9)));
        Assert.Single(result);
        Assert.True(result[0].Length >= 2 * Sr);
    }

    // Why: thinking pauses inside a sentence must not split it.
    [Fact]
    public void Does_not_cut_on_short_pause()
    {
        var seg = new SilenceSegmenter();
        Assert.Empty(seg.Push(Cat(Speech(1), Silence(0.5), Speech(1))));
        var rest = seg.Flush();
        Assert.NotNull(rest);
        Assert.True(rest!.Length >= 2 * Sr);
    }

    // Why: Whisper input is limited to 30 s; endless speech must still be emitted.
    [Fact]
    public void Force_cuts_at_30_seconds()
    {
        var seg = new SilenceSegmenter();
        var all = Speech(31);
        var segments = new List<float[]>();
        int chunk = Sr / 10;
        for (int i = 0; i + chunk <= all.Length; i += chunk)
            segments.AddRange(seg.Push(all[i..(i + chunk)]));
        Assert.Single(segments);
        Assert.InRange(segments[0].Length, 30 * Sr - chunk, 30 * Sr + chunk);
    }

    // Why: Whisper hallucinates text on near-silence, so clicks/breaths must be dropped.
    [Fact]
    public void Drops_segment_with_little_speech()
    {
        var seg = new SilenceSegmenter();
        Assert.Empty(seg.Push(Cat(Speech(0.2), Silence(1))));
        Assert.Null(seg.Flush());
    }

    [Fact]
    public void Pure_silence_produces_nothing()
    {
        var seg = new SilenceSegmenter();
        Assert.Empty(seg.Push(Silence(5)));
        Assert.Null(seg.Flush());
    }

    // Why: long silence before speech must not bloat the segment sent to Whisper.
    [Fact]
    public void Leading_silence_is_capped_at_0_3s()
    {
        var seg = new SilenceSegmenter();
        var result = seg.Push(Cat(Silence(3), Speech(1), Silence(0.9)));
        Assert.Single(result);
        Assert.True(result[0].Length <= (int)(0.3 * Sr) + Sr + (int)(0.9 * Sr) + 480);
    }
}
