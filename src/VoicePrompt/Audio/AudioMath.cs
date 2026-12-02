namespace VoicePrompt.Audio;

public static class AudioMath
{
    public const int FrameSamples = SilenceSegmenter.SampleRate * 30 / 1000; // 30 ms

    public static float[] Pcm16ToFloat(byte[] buffer, int bytesRecorded)
    {
        var result = new float[bytesRecorded / 2];
        for (int i = 0; i < result.Length; i++)
            result[i] = BitConverter.ToInt16(buffer, i * 2) / 32768f;
        return result;
    }

    public static float Rms(ReadOnlySpan<float> samples)
    {
        if (samples.IsEmpty) return 0f;
        double sum = 0;
        foreach (var s in samples) sum += (double)s * s;
        return (float)Math.Sqrt(sum / samples.Length);
    }

    public static double SpeechSeconds(float[] samples, float threshold = SilenceSegmenter.DefaultThreshold)
    {
        int loud = 0;
        for (int i = 0; i + FrameSamples <= samples.Length; i += FrameSamples)
            if (Rms(samples.AsSpan(i, FrameSamples)) >= threshold) loud++;
        return loud * 0.03;
    }
}
