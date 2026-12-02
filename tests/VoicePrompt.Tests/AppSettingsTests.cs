using VoicePrompt.Core;
using VoicePrompt.Settings;

namespace VoicePrompt.Tests;

public class AppSettingsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "VoicePromptTests-" + Guid.NewGuid());

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    // Why: the user's chosen mode must survive an app restart, including when the data dir does not exist yet.
    [Fact]
    public void Save_then_Load_round_trips_mode_and_creates_directory()
    {
        var path = Path.Combine(_dir, "sub", "settings.json");
        new AppSettings { Mode = TranscriptionMode.PerPause }.Save(path);
        Assert.Equal(TranscriptionMode.PerPause, AppSettings.Load(path).Mode);
    }

    // Why: first run has no settings file; the app must start with the default mode.
    [Fact]
    public void Load_missing_file_returns_default()
    {
        Assert.Equal(TranscriptionMode.AfterStop, AppSettings.Load(Path.Combine(_dir, "nope.json")).Mode);
    }

    // Why: a bad settings file must never stop the app from starting.
    [Fact]
    public void Load_corrupt_json_returns_default()
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, "{ not json");
        Assert.Equal(TranscriptionMode.AfterStop, AppSettings.Load(path).Mode);
    }
}
