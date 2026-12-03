# Generates src/VoicePrompt/app.ico (the .exe icon) with the same glyph as Tray/TrayIcon.cs DrawGlyph.
# Keep the drawing below in sync with DrawGlyph if the tray icon changes.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
public static class IconMaker
{
    static byte[] Render(int size)
    {
        using (var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                g.ScaleTransform(size / 32f, size / 32f);
                using (var badge = new SolidBrush(Color.FromArgb(0x7C, 0x3A, 0xED)))
                using (var path = new GraphicsPath())
                {
                    const int r = 8;
                    path.AddArc(0, 0, r, r, 180, 90);
                    path.AddArc(31 - r, 0, r, r, 270, 90);
                    path.AddArc(31 - r, 31 - r, r, r, 0, 90);
                    path.AddArc(0, 31 - r, r, r, 90, 90);
                    path.CloseFigure();
                    g.FillPath(badge, path);
                }
                using (var white = new SolidBrush(Color.White))
                using (var pen = new Pen(Color.White, 2.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.FillRectangle(white, 12, 8, 8, 8);
                    g.FillEllipse(white, 12, 4, 8, 8);
                    g.FillEllipse(white, 12, 12, 8, 8);
                    g.DrawArc(pen, 8, 9, 16, 13, 0, 180);
                    g.DrawLine(pen, 16, 22, 16, 26);
                    g.DrawLine(pen, 12, 26, 20, 26);
                }
            }
            using (var ms = new MemoryStream()) { bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png); return ms.ToArray(); }
        }
    }

    // ICO container with PNG-compressed entries (supported since Windows Vista).
    public static void Write(string path, int[] sizes)
    {
        var images = new byte[sizes.Length][];
        for (int i = 0; i < sizes.Length; i++) images[i] = Render(sizes[i]);
        using (var w = new BinaryWriter(File.Create(path)))
        {
            w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                w.Write((byte)0); w.Write((byte)0);
                w.Write((short)1); w.Write((short)32);
                w.Write(images[i].Length); w.Write(offset);
                offset += images[i].Length;
            }
            foreach (var img in images) w.Write(img);
        }
    }
}
'@
$out = Join-Path $PSScriptRoot '..\src\VoicePrompt\app.ico'
[IconMaker]::Write([System.IO.Path]::GetFullPath($out), @(16, 32, 48, 256))
Write-Host "Wrote $out"
