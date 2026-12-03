using VoicePrompt.Core;

namespace VoicePrompt.Tests;

public class PrerequisiteCheckerTests
{
    private sealed class FakeProbe : ISystemProbe
    {
        public int Mics = 1;
        public HashSet<string> MissingLibs = new();
        public long? ModelSize = 1_600_000_000;
        public long? VadSize = 885_098;
        public bool ThrowOnMic;

        public int MicrophoneCount => ThrowOnMic ? throw new InvalidOperationException("boom") : Mics;
        public bool CanLoadLibrary(string name) => !MissingLibs.Contains(name);
        public long? FileSize(string path) => path == "vad.bin" ? VadSize : ModelSize;
    }

    private static IReadOnlyList<MissingTool> Run(FakeProbe p) => new PrerequisiteChecker(p, "model.bin", "vad.bin").Check();

    // Why: a fully equipped machine must not lock the UI.
    [Fact]
    public void All_present_returns_empty()
    {
        Assert.Empty(Run(new FakeProbe()));
    }

    // Why: the user should fix everything in one pass, so every missing item is listed, not just the first.
    [Fact]
    public void Reports_every_missing_item_not_just_first()
    {
        var p = new FakeProbe { Mics = 0, ModelSize = null };
        p.MissingLibs.Add("cublas64_12.dll");

        var result = Run(p);

        Assert.Equal(3, result.Count);
        Assert.Equal("No microphone found: connect a microphone", result[0].Message);
        Assert.Equal("CUDA 12 runtime (cublas64_12.dll) not found: install NVIDIA CUDA Toolkit 12.6", result[1].Message);
        Assert.Equal("Whisper model ggml-large-v3-turbo.bin not found: run scripts/download-models.ps1", result[2].Message);
    }

    // Why: an interrupted download leaves a partial file that would crash Whisper at load time.
    [Fact]
    public void Truncated_model_is_reported_as_incomplete()
    {
        var result = Run(new FakeProbe { ModelSize = 500_000_000 });

        var item = Assert.Single(result);
        Assert.Equal("Whisper model file is incomplete (500000000 bytes): run scripts/download-models.ps1", item.Message);
    }

    // Why: the checker runs before any native load; a throwing probe must not crash startup or hide later checks.
    [Fact]
    public void Probe_exception_is_reported_not_thrown()
    {
        var p = new FakeProbe { ThrowOnMic = true, ModelSize = null };

        var result = Run(p);

        Assert.Equal(2, result.Count);
        Assert.Equal("No microphone found: connect a microphone", result[0].Message);
        Assert.Contains("not found", result[1].Message);
    }

    // Why: without the VAD model, silence and noise reach Whisper and come back as invented sentences.
    [Fact]
    public void Missing_vad_model_is_reported()
    {
        var item = Assert.Single(Run(new FakeProbe { VadSize = null }));
        Assert.Equal("Silero VAD model ggml-silero-v6.2.0.bin not found: run scripts/download-models.ps1", item.Message);
    }

    // Why: a partial VAD download would fail to load after the UI already reported ready.
    [Fact]
    public void Truncated_vad_model_is_reported_as_incomplete()
    {
        var item = Assert.Single(Run(new FakeProbe { VadSize = 1000 }));
        Assert.Equal("Silero VAD model file is incomplete (1000 bytes): run scripts/download-models.ps1", item.Message);
    }
}
