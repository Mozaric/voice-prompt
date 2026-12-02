using NAudio.Wave;

namespace VoicePrompt.Audio;

public sealed class AudioRecorder : IAudioSource, IDisposable
{
    private WaveInEvent? _waveIn;

    public static int DeviceCount => WaveInEvent.DeviceCount;

    public event Action<float[]>? SamplesAvailable;
    public event Action<float>? LevelChanged;

    /// <summary>Raised when the device fails while recording (not part of IAudioSource).</summary>
    public event Action<Exception>? RecordingFailed;

    public void Start()
    {
        if (_waveIn != null) return;
        if (WaveInEvent.DeviceCount == 0)
            throw new InvalidOperationException("No microphone found");

        var waveIn = new WaveInEvent
        {
            WaveFormat = new WaveFormat(16000, 16, 1),
            BufferMilliseconds = 100,
        };
        waveIn.DataAvailable += OnData;
        waveIn.RecordingStopped += OnStopped;
        _waveIn = waveIn;
        try
        {
            waveIn.StartRecording();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Stop() => _waveIn?.StopRecording();

    private void OnData(object? sender, WaveInEventArgs e)
    {
        var samples = AudioMath.Pcm16ToFloat(e.Buffer, e.BytesRecorded);
        SamplesAvailable?.Invoke(samples);
        LevelChanged?.Invoke(AudioMath.Rms(samples));
    }

    private void OnStopped(object? sender, StoppedEventArgs e)
    {
        Dispose();
        if (e.Exception != null) RecordingFailed?.Invoke(e.Exception);
    }

    public void Dispose()
    {
        var waveIn = _waveIn;
        _waveIn = null;
        if (waveIn == null) return;
        waveIn.DataAvailable -= OnData;
        waveIn.RecordingStopped -= OnStopped;
        waveIn.Dispose();
    }
}
