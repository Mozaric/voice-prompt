using VoicePrompt.Audio;
using VoicePrompt.Core;
using VoicePrompt.Transcription;

namespace VoicePrompt.Tests;

public sealed class FakeAudioSource : IAudioSource
{
    public event Action<float[]>? SamplesAvailable;
    public event Action<float>? LevelChanged;
    public Exception? StartException { get; set; }
    public void Start() { if (StartException is not null) throw StartException; }
    public void Stop() { }
    public void Push(float[] samples) { SamplesAvailable?.Invoke(samples); LevelChanged?.Invoke(0f); }
}

public sealed class FakeTranscriber : ITranscriber
{
    private readonly Queue<Func<Task<string>>> _calls = new();
    public List<(float[] samples, string? previous)> Calls { get; } = new();
    public string Name => "fake";
    public string DeviceDescription => "fake";
    public Task InitializeAsync(CancellationToken ct) => Task.CompletedTask;

    public void Enqueue(string result) => _calls.Enqueue(() => Task.FromResult(result));
    public void Enqueue(Task<string> result) => _calls.Enqueue(() => result);
    public void EnqueueThrow(Exception ex) => _calls.Enqueue(() => Task.FromException<string>(ex));

    public Task<string> TranscribeAsync(float[] samples, string? previousText, CancellationToken ct)
    {
        Calls.Add((samples, previousText));
        return _calls.Count > 0 ? _calls.Dequeue()() : Task.FromResult("text");
    }
}

public class RecordingControllerTests
{
    private static float[] Speech(double seconds) => Enumerable.Repeat(0.1f, (int)(16000 * seconds)).ToArray();
    private static float[] Silence(double seconds) => new float[(int)(16000 * seconds)];

    private static (RecordingController c, FakeAudioSource a, FakeTranscriber t, List<string> inserts) Make(TranscriptionMode mode)
    {
        var a = new FakeAudioSource();
        var t = new FakeTranscriber();
        var inserts = new List<string>();
        var c = new RecordingController(a, t, s => { lock (inserts) inserts.Add(s); }) { Mode = mode };
        return (c, a, t, inserts);
    }

    [Fact]
    public async Task AfterStop_transcribes_once_on_stop()
    {
        // Why: after-stop mode must send the whole recording as a single context-rich Whisper call.
        var (c, a, t, inserts) = Make(TranscriptionMode.AfterStop);
        t.Enqueue("hello");
        c.Start();
        a.Push(Speech(1));
        a.Push(Speech(1));
        await c.StopAsync();
        Assert.Single(t.Calls);
        Assert.Equal(32000, t.Calls[0].samples.Length);
        Assert.Null(t.Calls[0].previous);
        Assert.Equal(new[] { "hello" }, inserts);
    }

    [Fact]
    public async Task AfterStop_does_not_transcribe_while_recording()
    {
        // Why: after-stop mode must not spend GPU time or insert text until the user stops.
        var (c, a, t, inserts) = Make(TranscriptionMode.AfterStop);
        c.Start();
        a.Push(Speech(1));
        Assert.Empty(t.Calls);
        Assert.Empty(inserts);
        await c.StopAsync();
    }

    [Fact]
    public async Task PerPause_inserts_each_segment_in_order()
    {
        // Why: a slow first transcription must never let the second segment's text overtake it.
        var (c, a, t, inserts) = Make(TranscriptionMode.PerPause);
        var gate = new TaskCompletionSource<string>();
        t.Enqueue(gate.Task);
        t.Enqueue("二");
        c.Start();
        a.Push(Speech(1)); a.Push(Silence(1));
        a.Push(Speech(1)); a.Push(Silence(1));
        gate.SetResult("一");
        await c.StopAsync();
        Assert.Equal(new[] { "一", "二" }, inserts);
        Assert.Null(t.Calls[0].previous);
        Assert.Equal("一", t.Calls[1].previous);
    }

    [Fact]
    public async Task PerPause_flushes_tail_on_stop()
    {
        // Why: words spoken right before pressing stop (no trailing pause) must not be lost.
        var (c, a, t, inserts) = Make(TranscriptionMode.PerPause);
        t.Enqueue("tail");
        c.Start();
        a.Push(Speech(1));
        Assert.Empty(inserts);
        await c.StopAsync();
        Assert.Equal(new[] { "tail" }, inserts);
    }

    [Theory]
    [InlineData(TranscriptionMode.AfterStop)]
    [InlineData(TranscriptionMode.PerPause)]
    public async Task Silence_only_inserts_nothing(TranscriptionMode mode)
    {
        // Why: Whisper hallucinates text on silence, so silent recordings must never reach it.
        var (c, a, t, inserts) = Make(mode);
        c.Start();
        a.Push(Silence(3));
        await c.StopAsync();
        Assert.Empty(t.Calls);
        Assert.Empty(inserts);
        Assert.Equal(ControllerState.Idle, c.State);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Empty_transcript_is_not_inserted(string result)
    {
        // Why: inserting blank text would move the tracked caret and add noise for no spoken content.
        var (c, a, t, inserts) = Make(TranscriptionMode.AfterStop);
        t.Enqueue(result);
        c.Start();
        a.Push(Speech(1));
        await c.StopAsync();
        Assert.Single(t.Calls);
        Assert.Empty(inserts);
    }

    [Fact]
    public void Device_error_on_start_returns_to_idle()
    {
        // Why: a missing microphone must surface as a message, not crash the app or leave it stuck recording.
        var (c, a, _, _) = Make(TranscriptionMode.AfterStop);
        a.StartException = new InvalidOperationException("no mic");
        var errors = new List<string>();
        c.Error += errors.Add;
        c.Start();
        Assert.Single(errors);
        Assert.Contains("no mic", errors[0]);
        Assert.Equal(ControllerState.Idle, c.State);
    }

    [Fact]
    public async Task Transcriber_error_keeps_processing_rest()
    {
        // Why: one failed segment must not drop the rest of a long dictation.
        var (c, a, t, inserts) = Make(TranscriptionMode.PerPause);
        t.EnqueueThrow(new InvalidOperationException("boom"));
        t.Enqueue("二");
        var errors = new List<string>();
        c.Error += errors.Add;
        c.Start();
        a.Push(Speech(1)); a.Push(Silence(1));
        a.Push(Speech(1)); a.Push(Silence(1));
        await c.StopAsync();
        Assert.Single(errors);
        Assert.Equal(new[] { "二" }, inserts);
        Assert.Equal(ControllerState.Idle, c.State);
    }

    [Fact]
    public async Task States_go_Idle_Recording_Transcribing_Idle()
    {
        // Why: the UI drives its indicator and buttons from these transitions.
        var (c, a, t, _) = Make(TranscriptionMode.AfterStop);
        var states = new List<ControllerState>();
        c.StateChanged += states.Add;
        Assert.Equal(ControllerState.Idle, c.State);
        c.Start();
        a.Push(Speech(1));
        await c.StopAsync();
        Assert.Equal(new[] { ControllerState.Recording, ControllerState.Transcribing, ControllerState.Idle }, states);
    }

    [Theory]
    [InlineData(TranscriptionMode.AfterStop)]
    [InlineData(TranscriptionMode.PerPause)]
    public async Task Silence_only_reports_no_speech_detected(TranscriptionMode mode)
    {
        // Why: a too-quiet mic must give visible feedback instead of silently doing nothing.
        var (c, a, _, _) = Make(mode);
        var errors = new List<string>();
        c.Error += errors.Add;
        c.Start();
        a.Push(Silence(3));
        await c.StopAsync();
        Assert.Equal(new[] { "No speech detected" }, errors);
    }

    [Fact]
    public async Task PerPause_does_not_report_no_speech_when_segment_was_already_sent()
    {
        // Why: speech followed by a pause is processed mid-recording; the empty tail at stop is not "no speech".
        var (c, a, t, _) = Make(TranscriptionMode.PerPause);
        t.Enqueue("hi");
        var errors = new List<string>();
        c.Error += errors.Add;
        c.Start();
        a.Push(Speech(1)); a.Push(Silence(1));
        await c.StopAsync();
        Assert.Empty(errors);
    }
}
