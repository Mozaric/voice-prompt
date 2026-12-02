using System.Diagnostics;
using System.Speech.Synthesis;
using System.Globalization;
using VoicePrompt;
using VoicePrompt.Transcription;

namespace VoicePrompt.Tests;

public class WhisperTranscriberIntegrationTests
{
    private const string Sentence = "我今天要用 Python 寫一個 API";

    private static float[] SynthesizeSamples()
    {
        var wavPath = Path.Combine(Path.GetTempPath(), $"voiceprompt-spike-{Guid.NewGuid():N}.wav");
        try
        {
            using (var synth = new SpeechSynthesizer())
            {
                var voice = synth.GetInstalledVoices()
                    .FirstOrDefault(v => v.Enabled && v.VoiceInfo.Culture.Name.Equals("zh-TW", StringComparison.OrdinalIgnoreCase));
                if (voice is null)
                    throw new InvalidOperationException("No zh-TW TTS voice is installed; record a sample manually (Task 7).");
                synth.SelectVoice(voice.VoiceInfo.Name);
                synth.SetOutputToWaveFile(wavPath, new System.Speech.AudioFormat.SpeechAudioFormatInfo(
                    16000, System.Speech.AudioFormat.AudioBitsPerSample.Sixteen, System.Speech.AudioFormat.AudioChannel.Mono));
                synth.Speak(Sentence);
            }

            var bytes = File.ReadAllBytes(wavPath);
            const int headerSize = 44; // canonical PCM WAV header
            var samples = new float[(bytes.Length - headerSize) / 2];
            for (var i = 0; i < samples.Length; i++)
                samples[i] = BitConverter.ToInt16(bytes, headerSize + i * 2) / 32768f;
            return samples;
        }
        finally
        {
            if (File.Exists(wavPath)) File.Delete(wavPath);
        }
    }

    [Fact, Trait("Category", "Integration")]
    public async Task Transcribes_mixed_zh_en_on_gpu_under_two_seconds()
    {
        // Why: per-pause mode is only usable if one ~5 s sentence returns fast on the GTX 1080.
        var samples = SynthesizeSamples();
        using var t = new WhisperTranscriber(AppPaths.ModelPath);
        await t.InitializeAsync(default);
        await t.InitializeAsync(default); // repeated init must be a safe no-op (recheck button)
        Assert.Equal("GPU (CUDA)", t.DeviceDescription);
        await t.TranscribeAsync(samples, null, default); // warm-up
        var sw = Stopwatch.StartNew();
        var text = await t.TranscribeAsync(samples, null, default);
        var elapsed = sw.Elapsed;
        Console.WriteLine($"SPIKE elapsed={elapsed.TotalMilliseconds:F0} ms, samples={samples.Length}, text={text}");
        Assert.True(elapsed < TimeSpan.FromSeconds(2), elapsed.ToString());
        Assert.Contains("Python", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("API", text);
    }
}

