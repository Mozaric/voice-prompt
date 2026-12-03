using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace VoicePrompt.Tray;

/// <summary>Notification-area icon: white microphone on a violet badge (unchanged while recording).</summary>
public sealed class TrayIcon : IDisposable
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr handle);

    private readonly NotifyIcon _notify;
    private readonly Icon _icon;
    private readonly IntPtr _handle;
    private bool _disposed;

    public TrayIcon(Action show, Action exit)
    {
        _icon = CreateIcon(out _handle);

        var menu = new ContextMenuStrip();
        menu.Items.Add("顯示", null, (_, _) => show());
        menu.Items.Add("結束", null, (_, _) => exit());

        _notify = new NotifyIcon
        {
            Icon = _icon,
            Text = "VoicePrompt",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _notify.DoubleClick += (_, _) => show();
    }

    /// <summary>The microphone glyph as a WPF image, for the window icon.</summary>
    public static BitmapSource CreateWindowIcon()
    {
        var icon = CreateIcon(out var handle);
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
        _icon.Dispose();
        DestroyIcon(_handle);
    }

    private static Icon CreateIcon(out IntPtr handle)
    {
        using var bitmap = new Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            DrawGlyph(g);
        }
        handle = bitmap.GetHicon();
        // Icon.FromHandle does not own the handle; the caller destroys it.
        return Icon.FromHandle(handle);
    }

    // A coloured badge keeps the icon distinct from Windows' own grey microphone indicator.
    private static void DrawGlyph(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);
        using (var badge = new SolidBrush(Color.FromArgb(0x7C, 0x3A, 0xED)))
        using (var path = new GraphicsPath())
        {
            const int r = 8; // corner diameter
            path.AddArc(0, 0, r, r, 180, 90);
            path.AddArc(31 - r, 0, r, r, 270, 90);
            path.AddArc(31 - r, 31 - r, r, r, 0, 90);
            path.AddArc(0, 31 - r, r, r, 90, 90);
            path.CloseFigure();
            g.FillPath(badge, path);
        }
        using var white = new SolidBrush(Color.White);
        using var pen = new Pen(Color.White, 2.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        // Capsule body, holder arc, stem and base.
        g.FillRectangle(white, 12, 8, 8, 8);
        g.FillEllipse(white, 12, 4, 8, 8);
        g.FillEllipse(white, 12, 12, 8, 8);
        g.DrawArc(pen, 8, 9, 16, 13, 0, 180);
        g.DrawLine(pen, 16, 22, 16, 26);
        g.DrawLine(pen, 12, 26, 20, 26);
    }
}
