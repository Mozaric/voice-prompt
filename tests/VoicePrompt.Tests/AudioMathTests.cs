using VoicePrompt.Audio;

namespace VoicePrompt.Tests;

public class AudioMathTests
{
    // Why: recorder delivers 16-bit PCM bytes; Whisper needs floats in [-1, 1] or the model hears distorted audio.
    [Fact]
    public void Pcm16ToFloat_maps_extremes_to_unit_range()
    {
        var bytes = new byte[4];
        BitConverter.GetBytes(short.MaxValue).CopyTo(bytes, 0);
        BitConverter.GetBytes(short.MinValue).CopyTo(bytes, 2);
        var f = AudioMath.Pcm16ToFloat(bytes, 4);
        Assert.Equal(2, f.Length);
        Assert.Equal(1.0f, f[0], 3);
        Assert.Equal(-1.0f, f[1], 3);
    }

    // Why: the capture buffer is larger than the bytes actually recorded; stale bytes must not become audio.
    [Fact]
    public void Pcm16ToFloat_honours_bytesRecorded()
    {
        Assert.Single(AudioMath.Pcm16ToFloat(new byte[10], 2));
    }

    [Fact]
    public void Rms_of_constant_signal_is_its_magnitude() => Assert.Equal(0.5f, AudioMath.Rms(new[] { 0.5f, -0.5f, 0.5f }), 4);

    [Fact]
    public void Rms_of_empty_is_zero() => Assert.Equal(0f, AudioMath.Rms(ReadOnlySpan<float>.Empty));

    // Why: SpeechSeconds gates whether a segment is worth sending to Whisper.
    [Fact]
    public void SpeechSeconds_counts_only_loud_frames()
    {
        var s = new float[16000 * 2];
        for (int i = 0; i < 16000; i++) s[i] = 0.3f * MathF.Sin(2 * MathF.PI * 440 * i / 16000f);
        Assert.InRange(AudioMath.SpeechSeconds(s), 0.95, 1.05);
    }
}
