namespace VoicePrompt.Audio;

public interface IAudioSource
{
    event Action<float[]> SamplesAvailable;
    event Action<float> LevelChanged;
    void Start(); // throws on device error
    void Stop();
}
