namespace VoicePrompt.Transcription;

public interface ITranscriber
{
    string Name { get; }
    string DeviceDescription { get; }
    Task InitializeAsync(CancellationToken ct);
    Task<string> TranscribeAsync(float[] samples, string? previousText, CancellationToken ct);
}

public sealed class TranscriberUnavailableException : Exception
{
    public TranscriberUnavailableException(string message, Exception? inner = null) : base(message, inner) { }
}
