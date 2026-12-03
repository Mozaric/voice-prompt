# VoicePrompt Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A WPF tray app that records the microphone and inserts a local-Whisper transcript (zh + en, Traditional Chinese) at the text box caret, in "after stop" or "per pause" mode.

**Architecture:** Hardware and Whisper sit behind two small interfaces (`IAudioSource`, `ITranscriber`). A `RecordingController` owns the state machine, mode A/B logic and ordered insertion, and is unit-tested with fakes. `MainWindow` code-behind only binds buttons, status and the text box to the controller; `TrayIcon` wraps WinForms `NotifyIcon`.

**Tech Stack:** .NET 8 (`net8.0-windows`), WPF + `UseWindowsForms` (tray only), NAudio, Whisper.net + `Whisper.net.Runtime.Cuda` (no CPU runtime), OpenCCNET, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-03-voiceprompt-design.md`

## Global Constraints

- Root: `C:\Users\germa\claude\VoicePrompt\`. Solution `VoicePrompt.sln`, app `src/VoicePrompt`, tests `tests/VoicePrompt.Tests`.
- Code comments, log, error and missing-tool messages created in code: **English**. Visible UI labels (buttons, radio buttons, tray menu, state values): **Traditional Chinese** as in the spec (`開始錄音`, `停止錄音`, `清空`, `複製全部`, `重新檢查`, `辨識引擎`, `停止後出全文`, `停頓就出一句`, `缺少的工具`, `顯示`, `結束`; states `檢查中`, `載入中`, `閒置`, `錄音中`, `語音辨識中`, `無法使用`).
- The app never installs or downloads anything. Recognition is fully local.
- Audio: 16 kHz, mono, 16-bit PCM capture, converted to `float[]` in [-1, 1].
- Model: only `ggml-large-v3-turbo`, at `%LOCALAPPDATA%\VoicePrompt\models\ggml-large-v3-turbo.bin`, fetched once by `scripts/download-models.ps1` (Hugging Face `ggerganov/whisper.cpp`, `.tmp` then rename). CUDA is mandatory: no CPU runtime, no CPU fallback.
- Whisper: `language = "zh"`; base prompt `我今天要用 Python 寫一個 API，然後 deploy 到 server 上。`; in per-pause mode append the last ≤100 chars of the previous segment's text.
- Every transcript passes simplified→Traditional (Taiwan phrases) conversion; ASCII untouched.
- Per-pause segmentation: cut after ≥0.8 s silence following speech; force-cut at 30 s; drop segments with <0.3 s of speech.
- Settings: `%LOCALAPPDATA%\VoicePrompt\settings.json`, persists the mode only.
- CUDA Toolkit 12.6 (installed via winget) supplies `cudart64_12.dll`, `cublas64_12.dll`, `cublasLt64_12.dll` on PATH. Do not use CUDA 13.
- Git: `git init` in the root during Task 1; one commit per task (user approval of the plan covers these local commits; never push).

## Review Focus

1. **Stop with nothing said** (or only silence) → nothing inserted, no Whisper hallucination like `謝謝觀看` inserted, app returns to Idle. → test in Task 4 + segmenter drop rule in Task 3; mode A also skips Whisper when the whole buffer has <0.3 s of speech.
2. **No microphone / device error at Start** → status shows an English error, state returns to Idle, buttons usable. → test in Task 4.
3. **Transcriber throws mid-queue (per-pause)** → error shown, remaining segments still processed in order, state ends Idle. → test in Task 4.
4. **A required tool is missing at startup (model file absent or a truncated <1 GB file, CUDA DLL missing, no mic)** → state `無法使用`, all controls locked except `重新檢查`, every missing item listed (not just the first); after fixing, `重新檢查` unlocks without restart. Start is disabled during `檢查中`/`載入中`. → tests in Task 6, manual in Task 7.
5. **Caret in the middle of existing text, or a selection exists** → insert at `CaretIndex` (selection is not replaced); following segments go after the previous insertion, never at the end of the box. → test in Task 4 (`TextInserter`).

---

### Task 1: Scaffold + Whisper/CUDA spike (risk first)

**Files:**
- Create: `VoicePrompt.sln`, `.gitignore` (dotnet template), `scripts/download-models.ps1`, `src/VoicePrompt/VoicePrompt.csproj`, `src/VoicePrompt/AppPaths.cs`, `src/VoicePrompt/Transcription/ITranscriber.cs`, `src/VoicePrompt/Transcription/WhisperTranscriber.cs`
- Create: `tests/VoicePrompt.Tests/VoicePrompt.Tests.csproj`, `tests/VoicePrompt.Tests/WhisperTranscriberIntegrationTests.cs`

**Interfaces:**
- Produces:
```csharp
public interface ITranscriber {
    string Name { get; }                 // "Whisper"
    string DeviceDescription { get; }    // "GPU (CUDA)"; valid after InitializeAsync
    Task InitializeAsync(CancellationToken ct); // loads the model; throws TranscriberUnavailableException (English message) if the loaded runtime is not CUDA or the model fails to load
    Task<string> TranscribeAsync(float[] samples, string? previousText, CancellationToken ct);
}
public sealed class TranscriberUnavailableException : Exception { public TranscriberUnavailableException(string message, Exception? inner = null); }
public sealed class WhisperTranscriber : ITranscriber, IDisposable {
    public WhisperTranscriber(string modelPath);
    public const string BasePrompt = "我今天要用 Python 寫一個 API，然後 deploy 到 server 上。";
}
public static class AppPaths {
    public static string DataDir { get; }    // %LOCALAPPDATA%\VoicePrompt
    public static string ModelPath { get; }  // DataDir\models\ggml-large-v3-turbo.bin
    public static string SettingsPath { get; } // DataDir\settings.json
}
```

- [ ] **Step 1:** Confirm the CUDA install: `where cudart64_12.dll` and `where cublas64_12.dll` both resolve under `C:\Program Files\NVIDIA GPU Computing Toolkit\CUDA\v12.6\bin`. If not, stop and report.
- [ ] **Step 2:** `git init`; create the solution, WPF app (`net8.0-windows`, `<UseWPF>true</UseWPF>`, `<UseWindowsForms>true</UseWindowsForms>`, `<Nullable>enable</Nullable>`) and xUnit test project referencing it. Add packages to the app: `Whisper.net`, `Whisper.net.Runtime.Cuda`, `NAudio` (no `Whisper.net.Runtime` CPU package).
- [ ] **Step 2b:** Write `scripts/download-models.ps1`: downloads `https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo.bin` to `AppPaths.ModelPath` via `.tmp` + rename, skips if the file exists and is >1 GB, English output. Run it once so the integration test has the model.
- [ ] **Step 3: Write the integration test** (trait `Category=Integration`), using `System.Speech.Synthesis.SpeechSynthesizer` (add `System.Speech` package to tests) with a zh-TW voice to render `我今天要用 Python 寫一個 API` to a 16 kHz mono WAV, convert to `float[]`:
```csharp
[Fact, Trait("Category","Integration")]
public async Task Transcribes_mixed_zh_en_on_gpu_under_two_seconds() {
    // Why: per-pause mode is only usable if one ~5 s sentence returns fast on the GTX 1080.
    var t = new WhisperTranscriber(AppPaths.ModelPath);
    await t.InitializeAsync(default);
    Assert.Equal("GPU (CUDA)", t.DeviceDescription);
    await t.TranscribeAsync(samples, null, default);          // warm-up
    var sw = Stopwatch.StartNew();
    var text = await t.TranscribeAsync(samples, null, default);
    Assert.True(sw.Elapsed < TimeSpan.FromSeconds(2), sw.Elapsed.ToString());
    Assert.Contains("Python", text, StringComparison.OrdinalIgnoreCase);
    Assert.Contains("API", text);
}
```
If no zh-TW TTS voice is installed, skip with a clear message and instead let the user record one sentence manually in Task 7.
- [ ] **Step 4:** Run `dotnet test --filter Category=Integration` → FAIL (type missing).
- [ ] **Step 5: Implement `WhisperTranscriber`.** Set `RuntimeOptions.RuntimeLibraryOrder = [Cuda]` before the first factory. `InitializeAsync`: never downloads; create `WhisperFactory` from `modelPath`; if the loaded runtime is not CUDA or loading throws, throw `TranscriberUnavailableException("CUDA runtime could not be loaded by Whisper: ...")`. `TranscribeAsync`: build a processor with `WithLanguage("zh")` and `WithPrompt(BasePrompt + last ≤100 chars of previousText)`, concatenate segment texts, `Trim()`. Serialize calls with a `SemaphoreSlim(1)`.
- [ ] **Step 6:** Run the integration test → PASS. Record the measured time in the commit message. If CUDA fails to load or time ≥2 s, stop and report to the user (spec requirement).
- [ ] **Step 7:** Commit `feat: scaffold and Whisper transcriber with CUDA`.

### Task 2: Simplified → Traditional conversion

**Files:**
- Create: `src/VoicePrompt/Transcription/ChineseConverter.cs`, `tests/VoicePrompt.Tests/ChineseConverterTests.cs`
- Modify: `WhisperTranscriber.TranscribeAsync` (apply conversion to its return value)

**Interfaces:**
- Produces: `public static class ChineseConverter { public static string ToTraditional(string text); }`

- [ ] **Step 1: Write failing tests:**
```csharp
// Why: large-v3-turbo often emits Simplified; the user pastes this into prompts and wants Taiwan usage.
[Fact] public void Converts_to_taiwan_phrases() => Assert.Equal("我用這個軟體寫程式", ChineseConverter.ToTraditional("我用这个软件写程序"));
[Fact] public void Keeps_english_untouched() => Assert.Equal("部署到 server 上的 API", ChineseConverter.ToTraditional("部署到 server 上的 API"));
[Fact] public void Already_traditional_is_unchanged() => Assert.Equal("今天天氣很好", ChineseConverter.ToTraditional("今天天氣很好"));
```
- [ ] **Step 2:** Run → FAIL.
- [ ] **Step 3:** Add `OpenCCNET`; implement with its Hans→TW conversion with idiom/phrase conversion on (initialize dictionaries once, thread-safe). If the package's phrase table yields `程序` instead of `程式`, adjust the first test only if OpenCC's s2twp output differs — s2twp is the reference.
- [ ] **Step 4:** Run → PASS. Commit `feat: convert transcripts to Traditional Chinese`.

### Task 3: Audio math + silence segmenter

**Files:**
- Create: `src/VoicePrompt/Audio/AudioMath.cs`, `src/VoicePrompt/Audio/SilenceSegmenter.cs`, `tests/VoicePrompt.Tests/SilenceSegmenterTests.cs`, `tests/VoicePrompt.Tests/AudioMathTests.cs`

**Interfaces:**
- Produces:
```csharp
public static class AudioMath {
    public static float[] Pcm16ToFloat(byte[] buffer, int bytesRecorded);
    public static float Rms(ReadOnlySpan<float> samples);
    public static double SpeechSeconds(float[] samples, float threshold = SilenceSegmenter.DefaultThreshold); // 30 ms frames above threshold
}
public sealed class SilenceSegmenter {
    public const int SampleRate = 16000;
    public const float DefaultThreshold = 0.02f;  // RMS per 30 ms frame; tunable
    public SilenceSegmenter(float threshold = DefaultThreshold);
    public IReadOnlyList<float[]> Push(float[] samples); // completed segments, possibly empty
    public float[]? Flush();                              // remaining audio if it holds ≥0.3 s speech, else null
}
```

- [ ] **Step 1: Write failing tests** (helpers build speech = sine 0.3 amplitude, silence = zeros):
  - `Pcm16ToFloat` maps `short.MaxValue` → ~1.0, `short.MinValue` → -1.0.
  - `Cuts_after_0_8s_silence_following_speech`: 2 s speech + 0.9 s silence → `Push` returns 1 segment.
  - `Does_not_cut_on_short_pause`: 1 s speech + 0.5 s silence + 1 s speech → 0 segments; `Flush` returns one segment ≥2 s.
  - `Force_cuts_at_30_seconds`: 31 s continuous speech pushed in 100 ms chunks → exactly 1 segment of 30 s (±1 chunk).
  - `Drops_segment_with_little_speech` (Why: Whisper hallucinates text on near-silence): 0.2 s speech + 1 s silence → 0 segments; `Flush` → null.
  - `Pure_silence_produces_nothing`: 5 s zeros → 0 segments, `Flush` → null.
- [ ] **Step 2:** Run → FAIL.
- [ ] **Step 3:** Implement: frame-level (30 ms) RMS; state "in speech" after first loud frame; accumulate; count trailing silent frames; on ≥0.8 s trailing silence or 30 s length emit if speech ≥0.3 s, else discard; leading silence before speech is not kept beyond 0.3 s.
- [ ] **Step 4:** Run → PASS. Commit `feat: audio helpers and silence segmenter`.

### Task 4: Recording controller + text insertion

**Files:**
- Create: `src/VoicePrompt/Audio/IAudioSource.cs`, `src/VoicePrompt/Core/TranscriptionMode.cs`, `src/VoicePrompt/Core/RecordingController.cs`, `src/VoicePrompt/Core/TextInserter.cs`
- Test: `tests/VoicePrompt.Tests/RecordingControllerTests.cs`, `tests/VoicePrompt.Tests/TextInserterTests.cs` (with `FakeAudioSource`, `FakeTranscriber` in the test project)

**Interfaces:**
- Consumes: `ITranscriber` (Task 1), `SilenceSegmenter`, `AudioMath` (Task 3).
- Produces:
```csharp
public interface IAudioSource { event Action<float[]> SamplesAvailable; event Action<float> LevelChanged; void Start(); void Stop(); } // Start throws on device error
public enum TranscriptionMode { AfterStop, PerPause }
public enum ControllerState { Idle, Recording, Transcribing }
public sealed class RecordingController {
    public RecordingController(IAudioSource audio, ITranscriber transcriber, Action<string> insertText); // insertText called in segment order
    public TranscriptionMode Mode { get; set; }       // ignored while not Idle
    public ControllerState State { get; }
    public event Action<ControllerState>? StateChanged;
    public event Action<string>? Error;               // English message
    public void Start();
    public Task StopAsync();                          // completes when all transcription is done and State == Idle
}
public sealed class TextInserter {                    // tracks where the next chunk goes
    public TextInserter(int startIndex);
    public (string text, int caret) Insert(string current, string chunk); // inserts at tracked index, advances it
}
```

- [ ] **Step 1: Write failing tests** (each with a one-line `// Why:`):
  - `AfterStop_transcribes_once_on_stop`: push 2 s speech, `StopAsync` → transcriber called once with all samples; one insert.
  - `AfterStop_does_not_transcribe_while_recording`: push audio → transcriber call count 0 before stop.
  - `PerPause_inserts_each_segment_in_order`: push speech+silence twice; fake transcriber delays the first call longer than the second → inserts arrive `["一", "二"]` in order; second call gets `previousText == "一"`.
  - `PerPause_flushes_tail_on_stop`: speech with no trailing silence then stop → one insert.
  - `Silence_only_inserts_nothing` (Review Focus 1): both modes, push 3 s zeros, stop → 0 transcriber calls, 0 inserts, State Idle.
  - `Empty_transcript_is_not_inserted`: fake returns `""` / whitespace → no insert.
  - `Device_error_on_start_returns_to_idle` (Review Focus 2): `Start` throws → `Error` raised, State Idle, no exception escapes.
  - `Transcriber_error_keeps_processing_rest` (Review Focus 3): first segment throws → `Error` raised, second still inserted, ends Idle.
  - `States_go_Idle_Recording_Transcribing_Idle`.
  - `TextInserter_inserts_at_caret_in_middle` (Review Focus 5): `"AAA|BBB"` with start 3, chunks `"x"`, `"y"` → `"AAAxyBBB"`, caret 5.
- [ ] **Step 2:** Run → FAIL.
- [ ] **Step 3:** Implement. Audio callbacks may arrive on another thread: lock the buffer/segmenter. Per-pause segments go through a single sequential worker (`Channel<float[]>` read by one loop) so order holds. In AfterStop mode skip transcription when `AudioMath.SpeechSeconds(buffer) < 0.3`. `insertText` is invoked from the worker; the UI marshals it (Task 7).
- [ ] **Step 4:** Run `dotnet test --filter Category!=Integration` → all PASS. Commit `feat: recording controller and text insertion`.

### Task 5: NAudio recorder + settings

**Files:**
- Create: `src/VoicePrompt/Audio/AudioRecorder.cs`, `src/VoicePrompt/Settings/AppSettings.cs`, `tests/VoicePrompt.Tests/AppSettingsTests.cs`

**Interfaces:**
- Produces: `public sealed class AudioRecorder : IAudioSource, IDisposable` (default device, `WaveInEvent` with `WaveFormat(16000,16,1)`, 100 ms buffers; raises `LevelChanged` with RMS per buffer; `public static int DeviceCount => WaveInEvent.DeviceCount;`). `public sealed class AppSettings { public TranscriptionMode Mode { get; set; } = TranscriptionMode.AfterStop; public static AppSettings Load(string path); public void Save(string path); }`

- [ ] **Step 1: Write failing tests:** round-trip `PerPause` through Save/Load; `Load` of missing file returns default `AfterStop`; `Load` of corrupt JSON returns default (Why: a bad settings file must never stop the app from starting).
- [ ] **Step 2:** Run → FAIL. **Step 3:** Implement both (`System.Text.Json`; `AudioRecorder.Start` throws `InvalidOperationException("No microphone found")` when `WaveInEvent.DeviceCount == 0`). **Step 4:** Run → PASS. Commit `feat: NAudio recorder and settings`.

### Task 6: Startup prerequisite check

**Files:**
- Create: `src/VoicePrompt/Core/PrerequisiteChecker.cs`, `tests/VoicePrompt.Tests/PrerequisiteCheckerTests.cs`

**Interfaces:**
- Consumes: `AppPaths.ModelPath` (Task 1), `AudioRecorder.DeviceCount` (Task 5).
- Produces:
```csharp
public sealed record MissingTool(string Name, string Message);   // English
public interface ISystemProbe { int MicrophoneCount { get; } bool CanLoadLibrary(string name); long? FileSize(string path); }
public sealed class SystemProbe : ISystemProbe { }               // WaveInEvent.DeviceCount, NativeLibrary.TryLoad (+Free), FileInfo
public sealed class PrerequisiteChecker {
    public const long MinModelBytes = 1_000_000_000;
    public static readonly string[] CudaLibraries = ["nvcuda.dll", "cudart64_12.dll", "cublas64_12.dll", "cublasLt64_12.dll"];
    public PrerequisiteChecker(ISystemProbe probe, string modelPath);
    public IReadOnlyList<MissingTool> Check();                     // empty = all present; never throws
}
```
Messages (exact): `No microphone found: connect a microphone`; `NVIDIA driver (nvcuda.dll) not found: install the NVIDIA display driver`; `CUDA 12 runtime ({dll}) not found: install NVIDIA CUDA Toolkit 12.6`; `Whisper model ggml-large-v3-turbo.bin not found: run scripts/download-models.ps1`; `Whisper model file is incomplete ({size} bytes): run scripts/download-models.ps1`.

- [ ] **Step 1: Write failing tests** with a fake probe (each with `// Why:`):
  - `All_present_returns_empty`.
  - `Reports_every_missing_item_not_just_first` (Review Focus 4): no mic + missing `cublas64_12.dll` + no model → 3 items, in order mic, CUDA, model.
  - `Truncated_model_is_reported_as_incomplete`: size 500 MB → incomplete message.
  - `Probe_exception_is_reported_not_thrown`: probe throws on `MicrophoneCount` → item reported, `Check` does not throw.
- [ ] **Step 2:** Run → FAIL. **Step 3:** Implement. **Step 4:** Run → PASS. Commit `feat: startup prerequisite check`.

### Task 7: Main window

**Files:**
- Modify: `src/VoicePrompt/MainWindow.xaml`, `MainWindow.xaml.cs`, `App.xaml.cs`

**Interfaces:**
- Consumes: `RecordingController`, `TextInserter`, `WhisperTranscriber`, `TranscriberUnavailableException`, `AudioRecorder`, `AppSettings`, `PrerequisiteChecker`, `AppPaths`.

- [ ] **Step 1:** Layout per spec sketch: engine `ComboBox` bound to a list containing the `ITranscriber.Name` (`Whisper`), two mode `RadioButton`s, buttons `開始錄音 / 停止錄音 / 清空 / 複製全部`, status line (state value, `mm:ss` timer via `DispatcherTimer`, `ProgressBar` 0–1 for level, device `GPU (CUDA)`, message area for transient notes/errors), a `缺少的工具` panel (list + `重新檢查` button) visible only when the check fails, large `TextBox` (`AcceptsReturn`, `TextWrapping=Wrap`, vertical scroll, font size 16).
- [ ] **Step 2:** Behaviour:
  - State value mapping: startup check `檢查中` → model load `載入中` → controller `Idle`=`閒置`, `Recording`=`錄音中`, `Transcribing`=`語音辨識中`; failed check or `TranscriberUnavailableException` = `無法使用`.
  - On load and on `重新檢查`: run `PrerequisiteChecker.Check()` off the UI thread; if missing items → `無法使用`, show panel, all controls disabled except `重新檢查`, text box read-only. Else hide panel and `InitializeAsync`; on `TranscriberUnavailableException` add its message to the panel and lock the same way. Start enabled only in `閒置`.
  - Start: `inserter = new TextInserter(textBox.CaretIndex)`; `IsReadOnly = true` + light background tint; mode radios, Clear, Copy disabled.
  - `insertText` → `Dispatcher.Invoke`: `textBox.Select(index, 0); textBox.SelectedText = chunk;` (keeps undo) then set caret to the end of the inserted text and `ScrollToCaret`-equivalent (`textBox.ScrollToLine(textBox.GetLineIndexFromCharacterIndex(caret))`). Use `TextInserter` only to track the index.
  - Read-only lasts until `StateChanged(Idle)` (spec §7).
  - Clear: `SelectAll(); SelectedText = "";` (undoable). Copy all: `Clipboard.SetText(textBox.Text)` (skip when empty), message area shows `已複製` for 2 s (state value unchanged).
  - Mode change saves settings.
- [ ] **Step 3: Manual verification** (`dotnet run --project src/VoicePrompt`), each must hold:
  - Rename the model file → launch shows `無法使用` + model message, everything locked; rename back → `重新檢查` → `載入中` → `閒置` without restart (Review Focus 4).
  - State shows `閒置` whenever nothing is happening; `錄音中` / `語音辨識中` during work.
  - Mode A: speak ~10 s mixed zh/en → timer runs, level moves; after stop text appears at caret in Traditional Chinese with English words kept.
  - Mode B: sentences appear after each pause; box is read-only during recording, editable after.
  - Caret placed mid-text before Start → insertion there.
  - Stop without speaking → nothing inserted.
  - Clear then Ctrl+Z restores; Copy all puts text on clipboard.
  - Restart app → mode remembered.
- [ ] **Step 4:** Commit `feat: main window`.

### Task 8: Tray icon

**Files:**
- Create: `src/VoicePrompt/Tray/TrayIcon.cs`
- Modify: `MainWindow.xaml.cs` (window `StateChanged` / `Closing`), app window icon

**Interfaces:**
- Produces: `public sealed class TrayIcon : IDisposable { public TrayIcon(Action show, Action exit); public void SetRecording(bool recording); }`

- [ ] **Step 1:** Implement with `System.Windows.Forms.NotifyIcon`; icons drawn at runtime with `System.Drawing` (microphone glyph on transparent 32×32; recording variant adds a red dot) → `Icon.FromHandle` (destroy handles on dispose). Tooltip `VoicePrompt`. Double-click → `show`; context menu `顯示` / `結束`. Use the same mic icon as the window icon.
- [ ] **Step 2:** Minimize → `Hide()`; show → `Show(); WindowState = Normal; Activate()`. Window X → exit: stop recording if active, dispose tray icon (so no ghost icon), `Application.Current.Shutdown()`. Controller `StateChanged` → `SetRecording(state == Recording)`.
- [ ] **Step 3: Manual verification:** minimize hides to tray; double-click and `顯示` restore; red dot while recording; `結束` and X exit with no leftover tray icon; recording continues while hidden.
- [ ] **Step 4:** Commit `feat: tray icon`.
