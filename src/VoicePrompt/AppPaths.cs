using System.IO;

namespace VoicePrompt;

public static class AppPaths
{
    public static string DataDir { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VoicePrompt");

    public static string ModelPath { get; } = Path.Combine(DataDir, "models", "ggml-large-v3-turbo.bin");

    public static string VadModelPath { get; } = Path.Combine(DataDir, "models", "ggml-silero-v6.2.0.bin");

    public static string SettingsPath { get; } = Path.Combine(DataDir, "settings.json");
}

