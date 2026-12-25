using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;

namespace Eva.UI
{
    /// <summary>Farben und Logo im EVA-Stil (GDI-Grün auf Dunkel).</summary>
    internal static class Branding
    {
        public static readonly Color Green = Color.FromArgb(0x39, 0xFF, 0x5A);
        public static readonly Color GreenDim = Color.FromArgb(0x2E, 0xA0, 0x4A);
        public static readonly Color GreenDark = Color.FromArgb(0x14, 0x4A, 0x22);
        public static readonly Color Bg = Color.FromArgb(0x06, 0x14, 0x0A);
        public static readonly Color Amber = Color.FromArgb(0xFF, 0xB0, 0x30);
        public static readonly Color LiveRed = Color.FromArgb(0xE8, 0x2E, 0x2E);
        public const string MonoFont = "Consolas";

        static Icon _appIcon;
        public static Icon AppIcon => _appIcon ?? (_appIcon = CreateIcon(DrawLogo(32), true));

        public static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            float d = Math.Max(1f, radius * 2);
            p.AddArc(r.Left, r.Top, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        /// <summary>Logo: dunkles Feld, grüner Rahmen, "EVA" (groß) bzw. "E" (klein).</summary>
        public static Bitmap DrawLogo(int size)
        {
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);
                float border = Math.Max(1f, size / 16f);
                var rect = new RectangleF(border / 2, border / 2, size - border, size - border);
                using (var path = RoundRect(rect, size * 0.18f))
                {
                    using (var bg = new SolidBrush(Bg)) g.FillPath(bg, path);
                    if (size >= 32)
                    {
                        g.SetClip(path);
                        using (var line = new Pen(Color.FromArgb(28, Green), 1))
                            for (int y = 2; y < size; y += Math.Max(2, size / 24)) g.DrawLine(line, 0, y, size, y);
                        g.ResetClip();
                    }
                    using (var pen = new Pen(Green, border)) g.DrawPath(pen, path);
                }
                string text = size >= 48 ? "EVA" : "E";
                float px = size >= 48 ? size * 0.34f : size * 0.74f;
                using (var font = new Font(MonoFont, px, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var brush = new SolidBrush(Green))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString(text, font, brush, new RectangleF(0, size * 0.02f, size, size), sf);
                }
            }
            return bmp;
        }

        /// <summary>
        /// Roter Totenkopf (☠, U+2620) für "EVA entfernen". Windows Forms kann keine bunten Emojis,
        /// darum als einfarbiges Bild aus "Segoe UI Emoji" (Rückfall: Segoe UI Symbol).
        /// </summary>
        public static Bitmap SkullImage(int dpi)
        {
            int size = (int)Math.Round(20 * Math.Max(96, dpi) / 96f);
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                string family = FontAvailable("Segoe UI Emoji") ? "Segoe UI Emoji" : "Segoe UI Symbol";
                using (var font = new Font(family, size * 0.78f, FontStyle.Regular, GraphicsUnit.Pixel))
                using (var brush = new SolidBrush(Color.FromArgb(0xC0, 0x1E, 0x1E)))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString("\u2620", font, brush, new RectangleF(0, 0, size, size), sf);
            }
            return bmp;
        }

        static bool FontAvailable(string family)
        {
            using (var f = new Font(family, 10f)) return string.Equals(f.Name, family, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Symbol im Infobereich: Zahl der Live-Kanäle, sonst "E". Bernstein bei Problemen.</summary>
        public static Icon TrayIcon(int size, int liveCount, bool problem)
        {
            using (var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.Clear(Color.Transparent);
                    float border = Math.Max(1f, size / 16f);
                    var rect = new RectangleF(border / 2, border / 2, size - border, size - border);
                    bool live = liveCount > 0;
                    Color fill = live ? Green : Bg;
                    Color edge = problem ? Amber : Green;
                    Color textColor = live ? Color.Black : (problem ? Amber : Green);
                    string text = live ? (liveCount > 9 ? "9+" : liveCount.ToString()) : (problem ? "!" : "E");
                    using (var path = RoundRect(rect, size * 0.2f))
                    {
                        using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                        using (var p = new Pen(edge, border)) g.DrawPath(p, path);
                    }
                    float px = size * (text.Length > 1 ? 0.62f : 0.78f);
                    using (var font = new Font(MonoFont, px, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (var brush = new SolidBrush(textColor))
                    using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    {
                        g.DrawString(text, font, brush, new RectangleF(0, size * 0.03f, size, size), sf);
                    }
                }
                return CreateIcon(bmp, false);
            }
        }

        /// <summary>Icon aus Bitmap, ohne Handle-Leck.</summary>
        public static Icon CreateIcon(Bitmap bmp, bool disposeBitmap)
        {
            IntPtr h = bmp.GetHicon();
            try
            {
                using (var tmp = Icon.FromHandle(h)) return (Icon)tmp.Clone();
            }
            finally
            {
                Native.DestroyIcon(h);
                if (disposeBitmap) bmp.Dispose();
            }
        }

        /// <summary>PNG für den Kopf der Windows-Meldung (IconUri der App-Registrierung).</summary>
        public static void EnsureLogoFile()
        {
            try
            {
                using (var bmp = DrawLogo(256)) bmp.Save(Paths.LogoFile, ImageFormat.Png);
            }
            catch (Exception ex)
            {
                Log.Warn("Logo nicht gespeichert: " + ex.Message);
            }
        }
    }
}
