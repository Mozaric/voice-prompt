using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using VoicePrompt.Audio;
using VoicePrompt.Core;
using VoicePrompt.Settings;
using VoicePrompt.Tray;
using VoicePrompt.Transcription;

namespace VoicePrompt;

public partial class MainWindow : Window
{
    private enum UiState { Checking, Loading, Idle, Recording, Transcribing, Unavailable }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    private const int DwmwaUseImmersiveDarkMode = 20;

    private readonly AudioRecorder _recorder = new();
    private readonly PrerequisiteChecker _checker = new(new SystemProbe(), AppPaths.ModelPath, AppPaths.VadModelPath);
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly DispatcherTimer _messageTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly AppSettings _settings = AppSettings.Load(AppPaths.SettingsPath);

    private WhisperTranscriber? _transcriber;
    private RecordingController? _controller;
    private TextInserter? _inserter;
    private DateTime _startedAt;
    private UiState _ui = UiState.Checking;
    private bool _loaded;
    private bool _closing;
    private bool _closeReady;
    private readonly TrayIcon _tray;

    public MainWindow()
    {
        InitializeComponent();
        Icon = TrayIcon.CreateWindowIcon();
        _tray = new TrayIcon(ShowFromTray, Close);
        EngineBox.ItemsSource = new[] { "Whisper" };
        EngineBox.SelectedIndex = 0;
        (_settings.Mode == TranscriptionMode.PerPause ? ModePerPause : ModeAfterStop).IsChecked = true;
        _loaded = true;

        _clock.Tick += (_, _) => UpdateTimer();
        _messageTimer.Tick += (_, _) => { _messageTimer.Stop(); MessageText.Text = ""; };
        _recorder.LevelChanged += level => Dispatcher.BeginInvoke(() =>
        {
            try { LevelBar.Value = Math.Min(1.0, level * 4); } catch { }
        });
        _recorder.RecordingFailed += ex => Dispatcher.BeginInvoke(async () =>
        {
            try
            {
                ShowMessage("Recording failed: " + ex.Message);
                if (_controller != null) await _controller.StopAsync();
            }
            catch (Exception e2) { SafeShow("Stopping after a recording failure failed: " + e2.Message); }
        });

        SetState(UiState.Checking);
        Loaded += async (_, _) => await RunCheckAsync();
    }

    // ---- Startup check and model load ----

    private async Task RunCheckAsync()
    {
        try
        {
            SetState(UiState.Checking);
            MessageText.Text = "";
            var missing = await Task.Run(() => _checker.Check());
            if (_closing) return;
            if (missing.Count > 0)
            {
                ShowUnavailable(missing.Select(m => m.Message));
                return;
            }

            MissingPanel.Visibility = Visibility.Collapsed;
            SetState(UiState.Loading);
            try
            {
                // Whisper is only touched after a clean prerequisite check (it aborts natively without CUDA).
                _transcriber ??= new WhisperTranscriber(AppPaths.ModelPath, AppPaths.VadModelPath);
                await _transcriber.InitializeAsync(CancellationToken.None);
            }
            catch (TranscriberUnavailableException ex)
            {
                if (_closing) return;
                ShowUnavailable([ex.Message]);
                return;
            }

            if (_closing) return;

            EngineBox.ItemsSource = new[] { $"{_transcriber.Name} - {_transcriber.DeviceDescription}" };
            EngineBox.SelectedIndex = 0;
            EnsureController();
            SetState(UiState.Idle);
        }
        catch (Exception ex)
        {
            if (_closing) return;
            ShowUnavailable(["Startup failed: " + ex.Message]);
        }
    }

    private void ShowUnavailable(IEnumerable<string> messages)
    {
        MissingList.ItemsSource = messages.ToList();
        MissingPanel.Visibility = Visibility.Visible;
        SetState(UiState.Unavailable);
    }

    private void EnsureController()
    {
        if (_controller != null) return;
        var controller = new RecordingController(_recorder, _transcriber!, InsertChunk)
        {
            Mode = CurrentMode(),
        };
        controller.StateChanged += state => Dispatcher.BeginInvoke(() =>
        {
            try
            {
                SetState(state switch
                {
                    ControllerState.Recording => UiState.Recording,
                    ControllerState.Transcribing => UiState.Transcribing,
                    _ => UiState.Idle,
                });
            }
            catch (Exception ex) { SafeShow("UI update failed: " + ex.Message); }
        });
        controller.Error += message => Dispatcher.BeginInvoke(() => SafeShow(message));
        _controller = controller;
    }

    // ---- Controller callbacks ----

    private void InsertChunk(string chunk)
    {
        try
        {
            Dispatcher.Invoke(() =>
            {
                try
                {
                    var inserter = _inserter;
                    if (inserter == null) return;
                    var (_, caret, inserted) = inserter.Insert(Editor.Text, chunk);
                    Editor.Select(caret - inserted.Length, 0);
                    Editor.SelectedText = inserted;
                    Editor.CaretIndex = caret;
                    Editor.ScrollToLine(Editor.GetLineIndexFromCharacterIndex(caret));
                }
                catch (Exception ex) { ShowMessage("Inserting text failed: " + ex.Message); }
            });
        }
        catch
        {
            // Never throw into the controller worker (e.g. dispatcher shut down while closing).
        }
    }

    // ---- UI state ----

    private void SetState(UiState state)
    {
        _ui = state;
        StateText.Text = state switch
        {
            UiState.Checking => "檢查中",
            UiState.Loading => "載入中",
            UiState.Idle => "閒置",
            UiState.Recording => "錄音中",
            UiState.Transcribing => "語音辨識中",
            _ => "無法使用",
        };

        bool idle = state == UiState.Idle;
        StartButton.IsEnabled = idle;
        StopButton.IsEnabled = state == UiState.Recording;
        ClearButton.IsEnabled = idle;
        UndoButton.IsEnabled = idle;
        CopyButton.IsEnabled = idle;
        ModeAfterStop.IsEnabled = idle;
        ModePerPause.IsEnabled = idle;
        RecheckButton.IsEnabled = state == UiState.Unavailable;

        // Read-only from Start until the controller reports Idle (spec section 7).
        Editor.IsReadOnly = !idle;
        if (state is UiState.Recording or UiState.Transcribing)
            Editor.Background = (System.Windows.Media.Brush)FindResource("RecordingTintBrush");
        else
            Editor.ClearValue(BackgroundProperty);

        if (state == UiState.Recording)
        {
            _startedAt = DateTime.UtcNow;
            UpdateTimer();
            _clock.Start();
        }
        else
        {
            _clock.Stop();
        }
        if (state == UiState.Idle || state == UiState.Unavailable) LevelBar.Value = 0;
    }

    private void UpdateTimer()
    {
        var t = DateTime.UtcNow - _startedAt;
        TimerText.Text = $"{(int)t.TotalMinutes:00}:{t.Seconds:00}";
    }

    private void ShowMessage(string text)
    {
        MessageText.Text = text;
        _messageTimer.Stop();
    }

    private void SafeShow(string text)
    {
        try { ShowMessage(text); } catch { }
    }

    private TranscriptionMode CurrentMode() =>
        ModePerPause.IsChecked == true ? TranscriptionMode.PerPause : TranscriptionMode.AfterStop;

    // ---- Button handlers ----

    private void OnStart(object sender, RoutedEventArgs e)
    {
        if (_ui != UiState.Idle || _controller == null) return;
        _controller.Mode = CurrentMode();
        var insertAt = Editor.CaretIndex;
        _inserter = new TextInserter(insertAt);
        // Show where the transcript will go: caret visible (read-only caret enabled in XAML) and scrolled into view.
        Editor.Focus();
        Editor.Select(insertAt, 0);
        Editor.ScrollToLine(Editor.GetLineIndexFromCharacterIndex(insertAt));
        TimerText.Text = "00:00";
        MessageText.Text = "";
        _controller.Start();
    }

    private async void OnStop(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_controller != null) await _controller.StopAsync();
        }
        catch (Exception ex) { SafeShow("Stop failed: " + ex.Message); }
    }

    private void OnClear(object sender, RoutedEventArgs e)
    {
        Editor.SelectAll();
        Editor.SelectedText = "";
    }

    // Same as Ctrl+Z: steps back one edit, whether it was Clear, typing or inserted transcript.
    private void OnUndo(object sender, RoutedEventArgs e) => Editor.Undo();

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        if (Editor.Text.Length == 0) return;
        try
        {
            System.Windows.Clipboard.SetText(Editor.Text);
            MessageText.Text = "已複製";
            _messageTimer.Stop();
            _messageTimer.Start();
        }
        catch (Exception ex) { SafeShow("Copy failed: " + ex.Message); }
    }

    private async void OnRecheck(object sender, RoutedEventArgs e) => await RunCheckAsync();

    private void OnModeChanged(object sender, RoutedEventArgs e)
    {
        if (!_loaded) return;
        var mode = CurrentMode();
        if (_controller != null) _controller.Mode = mode;
        _settings.Mode = mode;
        try
        {
            _settings.Save(AppPaths.SettingsPath);
        }
        catch (Exception ex) { ShowMessage("Saving settings failed: " + ex.Message); }
    }

    // Dark title bar to match the dark theme (Windows 10 2004+; ignored on older builds).
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        int on = 1;
        try { DwmSetWindowAttribute(new System.Windows.Interop.WindowInteropHelper(this).Handle, DwmwaUseImmersiveDarkMode, ref on, sizeof(int)); }
        catch { }
    }

    // ---- Tray ----

    private void ShowFromTray()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (WindowState == WindowState.Minimized) Hide();
    }

    // ---- Shutdown ----

    protected override async void OnClosing(CancelEventArgs e)
    {
        if (_closeReady)
        {
            base.OnClosing(e);
            return;
        }
        e.Cancel = true;
        if (_closing) return;
        _closing = true;
        Hide();
        try
        {
            if (_controller != null && _controller.State != ControllerState.Idle)
                await _controller.StopAsync();
        }
        catch { }
        try
        {
            _recorder.Dispose();
            // Dispose waits for an in-flight model load, so keep it off the UI thread.
            var transcriber = _transcriber;
            if (transcriber != null) await Task.Run(() => transcriber.Dispose());
        }
        catch { }
        try { _tray.Dispose(); } catch { }
        _closeReady = true;
        // Defer: when nothing above yielded, the first Close() is still on the stack and re-entering it throws.
        _ = Dispatcher.BeginInvoke(Close);
    }
}
