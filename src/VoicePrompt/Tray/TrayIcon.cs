using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace VoicePrompt.Tray;

/// <summary>Notification-area icon with a runtime-drawn microphone glyph (red dot while recording).</summary>
public sealed class TrayIcon : IDisposable
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr handle);

    private readonly NotifyIcon _notify;
    private readonly Icon _idleIcon;
    private readonly Icon _recordingIcon;
    private readonly IntPtr _idleHandle;
    private readonly IntPtr _recordingHandle;
    private bool _disposed;

    public TrayIcon(Action show, Action exit)
    {
        _idleIcon = CreateIcon(false, out _idleHandle);
        _recordingIcon = CreateIcon(true, out _recordingHandle);

        var menu = new ContextMenuStrip();
        menu.Items.Add("顯示", null, (_, _) => show());
        menu.Items.Add("結束", null, (_, _) => exit());

        _notify = new NotifyIcon
        {
            Icon = _idleIcon,
            Text = "VoicePrompt",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _notify.DoubleClick += (_, _) => show();
    }

    public void SetRecording(bool recording)
    {
        if (_disposed) return;
        _notify.Icon = recording ? _recordingIcon : _idleIcon;
    }

    /// <summary>The idle microphone glyph as a WPF image, for the window icon.</summary>
    public static BitmapSource CreateWindowIcon()
    {
        var icon = CreateIcon(false, out var handle);
        try
        {
            var source = Imaging.CreateBitmapSourceFromHIcon(
                icon.Handle, System.Windows.Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        finally
        {
            icon.Dispose();
            DestroyIcon(handle);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _notify.Visible = false;
        _notify.ContextMenuStrip?.Dispose();
        _notify.Dispose();
        _idleIcon.Dispose();
        _recordingIcon.Dispose();
        DestroyIcon(_idleHandle);
        DestroyIcon(_recordingHandle);
    }

    private static Icon CreateIcon(bool recording, out IntPtr handle)
    {
        using var bitmap = new Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var dark = new SolidBrush(Color.FromArgb(0x33, 0x3D, 0x4A));
            using var pen = new Pen(Color.FromArgb(0x33, 0x3D, 0x4A), 2.5f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
            };
            // Capsule body, holder arc, stem and base.
            g.FillRectangle(dark, 11, 4, 10, 12);
            g.FillEllipse(dark, 11, 1, 10, 7);
            g.FillEllipse(dark, 11, 12, 10, 7);
            g.DrawArc(pen, 7, 8, 18, 14, 0, 180);
            g.DrawLine(pen, 16, 22, 16, 28);
            g.DrawLine(pen, 11, 28, 21, 28);
            if (recording)
            {
                using var red = new SolidBrush(Color.FromArgb(0xE5, 0x20, 0x20));
                g.FillEllipse(red, 18, 18, 13, 13);
            }
        }
        handle = bitmap.GetHicon();
        // Icon.FromHandle does not own the handle; the caller destroys it.
        return Icon.FromHandle(handle);
    }
}
