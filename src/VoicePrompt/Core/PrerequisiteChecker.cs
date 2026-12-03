using System.IO;
using System.Runtime.InteropServices;
using VoicePrompt.Audio;

namespace VoicePrompt.Core;

public sealed record MissingTool(string Name, string Message);

public interface ISystemProbe
{
    int MicrophoneCount { get; }
    bool CanLoadLibrary(string name);
    long? FileSize(string path);
}

public sealed class SystemProbe : ISystemProbe
{
    public int MicrophoneCount => AudioRecorder.DeviceCount;

    public bool CanLoadLibrary(string name)
    {
        try
        {
            if (!NativeLibrary.TryLoad(name, out var handle)) return false;
            NativeLibrary.Free(handle);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public long? FileSize(string path)
    {
        var info = new FileInfo(path);
        return info.Exists ? info.Length : null;
    }
}

public sealed class PrerequisiteChecker
{
    public const long MinModelBytes = 1_000_000_000;
    public const long MinVadModelBytes = 500_000;

    public static readonly string[] CudaLibraries = ["nvcuda.dll", "cudart64_12.dll", "cublas64_12.dll", "cublasLt64_12.dll"];

    private const string NoMicrophone = "No microphone found: connect a microphone";
    private const string NoDriver = "NVIDIA driver (nvcuda.dll) not found: install the NVIDIA display driver";
    private const string NoModel = "Whisper model ggml-large-v3-turbo.bin not found: run scripts/download-models.ps1";
    private const string NoVadModel = "Silero VAD model ggml-silero-v6.2.0.bin not found: run scripts/download-models.ps1";

    private readonly ISystemProbe _probe;
    private readonly string _modelPath;
    private readonly string _vadModelPath;

    public PrerequisiteChecker(ISystemProbe probe, string modelPath, string vadModelPath)
    {
        _probe = probe;
        _modelPath = modelPath;
        _vadModelPath = vadModelPath;
    }

    public IReadOnlyList<MissingTool> Check()
    {
        var missing = new List<MissingTool>();

        if (!Safe(() => _probe.MicrophoneCount > 0))
            missing.Add(new MissingTool("Microphone", NoMicrophone));

        foreach (var dll in CudaLibraries)
        {
            if (Safe(() => _probe.CanLoadLibrary(dll))) continue;
            missing.Add(dll == "nvcuda.dll"
                ? new MissingTool(dll, NoDriver)
                : new MissingTool(dll, $"CUDA 12 runtime ({dll}) not found: install NVIDIA CUDA Toolkit 12.6"));
        }

        long? size = null;
        try { size = _probe.FileSize(_modelPath); } catch { }
        if (size == null)
            missing.Add(new MissingTool("Whisper model", NoModel));
        else if (size < MinModelBytes)
            missing.Add(new MissingTool("Whisper model",
                $"Whisper model file is incomplete ({size} bytes): run scripts/download-models.ps1"));

        long? vadSize = null;
        try { vadSize = _probe.FileSize(_vadModelPath); } catch { }
        if (vadSize == null)
            missing.Add(new MissingTool("Silero VAD model", NoVadModel));
        else if (vadSize < MinVadModelBytes)
            missing.Add(new MissingTool("Silero VAD model",
                $"Silero VAD model file is incomplete ({vadSize} bytes): run scripts/download-models.ps1"));

        return missing;
    }

    // A probe that throws counts as "missing": the app must never crash before the UI can explain why.
    private static bool Safe(Func<bool> check)
    {
        try { return check(); }
        catch { return false; }
    }
}
