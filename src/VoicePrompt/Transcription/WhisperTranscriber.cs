using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Whisper.net;
using Whisper.net.LibraryLoader;

namespace VoicePrompt.Transcription;

public sealed class WhisperTranscriber : ITranscriber, IDisposable
{
    public const string BasePrompt = "我今天要用 Python 寫一個 API，然後 deploy 到 server 上。";
    private const int MaxPreviousChars = 100;

    private static readonly TimeSpan MinVadSpeech = TimeSpan.FromMilliseconds(100);

    private readonly string _modelPath;
    private readonly string _vadModelPath;
    private readonly SemaphoreSlim _gate = new(1);
    private WhisperFactory? _factory;
    private WhisperVadFactory? _vadFactory;
    private bool _disposed;

    public WhisperTranscriber(string modelPath, string vadModelPath)
    {
        _modelPath = modelPath;
        _vadModelPath = vadModelPath;
    }

    public string Name => "Whisper";
    public string DeviceDescription { get; private set; } = "Not initialized";

    public async Task InitializeAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_factory is not null) return; // already initialized
            await Task.Run(InitializeCore, ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private void InitializeCore()
    {
        if (!File.Exists(_modelPath))
            throw new TranscriberUnavailableException($"Whisper model file not found: {_modelPath}");
        if (!File.Exists(_vadModelPath))
            throw new TranscriberUnavailableException($"Silero VAD model file not found: {_vadModelPath}");

        // Whisper.net aborts the whole process natively if the CUDA runtime is missing, so probe it first.
        if (!NativeLibrary.TryLoad("cudart64_12", out _))
            throw new TranscriberUnavailableException("CUDA runtime could not be loaded by Whisper: cudart64_12.dll was not found on PATH.");

        // CUDA only: never fall back to a CPU runtime. Cuda12 is the build for CUDA 12.x toolkits/drivers.
        // Process-global option: set only before the first factory exists.
        RuntimeOptions.RuntimeLibraryOrder = [RuntimeLibrary.Cuda12];
        try
        {
            _factory = WhisperFactory.FromPath(_modelPath);
        }
        catch (Exception ex)
        {
            throw new TranscriberUnavailableException($"CUDA runtime could not be loaded by Whisper: {ex.Message}", ex);
        }

        var loaded = RuntimeOptions.LoadedLibrary;
        if (loaded != RuntimeLibrary.Cuda12)
        {
            _factory.Dispose();
            _factory = null;
            throw new TranscriberUnavailableException($"CUDA runtime could not be loaded by Whisper: loaded runtime was '{loaded}'.");
        }
        try
        {
            _vadFactory = WhisperVadFactory.FromPath(_vadModelPath);
        }
        catch (Exception ex)
        {
            _factory.Dispose();
            _factory = null;
            throw new TranscriberUnavailableException($"Silero VAD model could not be loaded: {ex.Message}", ex);
        }
        DeviceDescription = "GPU (CUDA)";
    }

    public async Task<string> TranscribeAsync(float[] samples, string? previousText, CancellationToken ct)
    {
        var prompt = BasePrompt;
        if (!string.IsNullOrEmpty(previousText))
        {
            var tail = previousText.Length > MaxPreviousChars ? previousText[^MaxPreviousChars..] : previousText;
            prompt += tail;
        }

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_factory is null || _vadFactory is null)
                throw new InvalidOperationException("InitializeAsync must be called before TranscribeAsync.");
            // Whisper always emits text, even for silence or noise (it echoes the prompt or invents stock
            // phrases), so audio without detected human speech must never reach it.
            using (var vad = _vadFactory.CreateBuilder().WithMinSpeechDuration(MinVadSpeech).Build())
            {
                if (!vad.DetectSpeech(samples).Any()) return "";
            }
            var processor = _factory.CreateBuilder()
                .WithLanguage("zh")
                .WithPrompt(prompt)
                .Build();
            await using var _ = processor.ConfigureAwait(false);
            var sb = new StringBuilder();
            await foreach (var segment in processor.ProcessAsync(samples, ct).ConfigureAwait(false))
                sb.Append(segment.Text);
            return ChineseConverter.FullWidthCommas(ChineseConverter.ToTraditional(sb.ToString().Trim()));
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
        _gate.Wait(); // wait for any in-flight call
        try
        {
            if (_disposed) return;
            _disposed = true;
            _vadFactory?.Dispose();
            _vadFactory = null;
            _factory?.Dispose();
            _factory = null;
        }
        finally
        {
            _gate.Release();
        }
    }
}




