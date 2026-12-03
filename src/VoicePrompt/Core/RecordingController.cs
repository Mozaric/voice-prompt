using System.Threading.Channels;
using VoicePrompt.Audio;
using VoicePrompt.Transcription;

namespace VoicePrompt.Core;

public sealed class RecordingController
{
    private const double MinSpeechSeconds = 0.3;

    private readonly IAudioSource _audio;
    private readonly ITranscriber _transcriber;
    private readonly Action<string> _insertText;
    private readonly object _lock = new();

    private SilenceSegmenter _segmenter = new();
    private List<float> _buffer = new();
    private Channel<float[]>? _channel;
    private Task? _worker;
    private TaskCompletionSource? _stopTcs;
    private TranscriptionMode _activeMode;
    private volatile ControllerState _state = ControllerState.Idle;
    private string? _previousText;
    private bool _segmentQueued;

    public RecordingController(IAudioSource audio, ITranscriber transcriber, Action<string> insertText)
    {
        _audio = audio;
        _transcriber = transcriber;
        _insertText = insertText;
    }

    public TranscriptionMode Mode { get; set; }

    public ControllerState State => _state;

    public event Action<ControllerState>? StateChanged;
    public event Action<string>? Error;

    public void Start()
    {
        Channel<float[]> channel;
        lock (_lock)
        {
            if (_state != ControllerState.Idle) return;
            _activeMode = Mode;
            _segmenter = new SilenceSegmenter();
            _buffer = new List<float>();
            _previousText = null;
            _segmentQueued = false;
            channel = Channel.CreateUnbounded<float[]>(new UnboundedChannelOptions { SingleReader = true });
            _channel = channel;
            _state = ControllerState.Recording;
        }

        _audio.SamplesAvailable += OnSamples;
        try
        {
            _audio.Start();
        }
        catch (Exception ex)
        {
            _audio.SamplesAvailable -= OnSamples;
            channel.Writer.TryComplete();
            lock (_lock) _state = ControllerState.Idle;
            Error?.Invoke("Could not start audio capture: " + ex.Message);
            return;
        }

        _worker = Task.Run(() => WorkerLoopAsync(channel));
        StateChanged?.Invoke(ControllerState.Recording);
    }

    public Task StopAsync()
    {
        TaskCompletionSource tcs;
        lock (_lock)
        {
            if (_state == ControllerState.Idle) return Task.CompletedTask;
            if (_stopTcs is not null) return _stopTcs.Task;
            tcs = _stopTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        _ = RunStopAsync(tcs);
        return tcs.Task;
    }

    private async Task RunStopAsync(TaskCompletionSource tcs)
    {
        try
        {
            // Stop the device outside the lock: it may wait for a pending audio callback.
            try
            {
                _audio.Stop();
            }
            catch (Exception ex)
            {
                Error?.Invoke("Could not stop audio capture cleanly: " + ex.Message);
            }
            _audio.SamplesAvailable -= OnSamples;

            float[]? tail;
            bool noSpeech;
            lock (_lock)
            {
                _state = ControllerState.Transcribing;
                if (_activeMode == TranscriptionMode.AfterStop)
                {
                    var all = _buffer.ToArray();
                    tail = AudioMath.SpeechSeconds(all) < MinSpeechSeconds ? null : all;
                }
                else
                {
                    tail = _segmenter.Flush();
                }
                noSpeech = tail is null && (_activeMode == TranscriptionMode.AfterStop || !_segmentQueued);
            }
            StateChanged?.Invoke(ControllerState.Transcribing);
            if (noSpeech) Error?.Invoke("No speech detected");

            if (tail is not null) _channel!.Writer.TryWrite(tail);
            _channel!.Writer.TryComplete();
            await _worker!.ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Error?.Invoke("Stopping the recording failed: " + ex.Message);
        }
        finally
        {
            lock (_lock)
            {
                _state = ControllerState.Idle;
                _stopTcs = null;
            }
            StateChanged?.Invoke(ControllerState.Idle);
            tcs.SetResult();
        }
    }

    private void OnSamples(float[] samples)
    {
        lock (_lock)
        {
            if (_state != ControllerState.Recording) return;
            if (_activeMode == TranscriptionMode.AfterStop)
            {
                _buffer.AddRange(samples);
                return;
            }
            foreach (var segment in _segmenter.Push(samples))
            {
                _segmentQueued = true;
                _channel!.Writer.TryWrite(segment);
            }
        }
    }

    private async Task WorkerLoopAsync(Channel<float[]> channel)
    {
        await foreach (var segment in channel.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            try
            {
                var prev = _activeMode == TranscriptionMode.PerPause ? _previousText : null;
                var text = await _transcriber.TranscribeAsync(segment, prev, CancellationToken.None)
                    .ConfigureAwait(false);
                text = text?.Trim() ?? "";
                if (text.Length == 0) continue;
                _previousText = text;
                _insertText(text);
            }
            catch (Exception ex)
            {
                Error?.Invoke("Transcription failed: " + ex.Message);
            }
        }
    }
}
