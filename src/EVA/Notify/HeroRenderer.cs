using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using Eva.Twitch;
using Eva.UI;

namespace Eva.Notify
{
    /// <summary>
    /// Banner oben in der Windows-Meldung (364x180 bei 100 %, hier doppelt für scharfe Darstellung):
    /// Kommandozentrale mit Raster, Zeichenregen und Scanlines.
    /// </summary>
    internal static class HeroRenderer
    {
        const int W = 728, H = 360;
        const string Glyphs = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ<>=+*#%&$@";

        public static string Render(ChannelInfo ch, string avatarFile, bool isTest)
        {
            Cleanup();
            string file = Path.Combine(Paths.HeroDir, $"hero_{ch.Login}_{DateTime.UtcNow.Ticks}.png");
            using (var bmp = new Bitmap(W, H, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                    DrawBackground(g, ch.Login);
                    var avatarRect = new Rectangle(44, 74, 206, 206);
                    DrawAvatar(g, avatarRect, avatarFile, ch);
                    DrawTexts(g, ch, isTest, 286);
                    DrawScanlines(g);
                    using (var border = new Pen(Color.FromArgb(130, Branding.Green), 2))
                        g.DrawRectangle(border, 1, 1, W - 3, H - 3);
                }
                bmp.Save(file, ImageFormat.Png);
            }
            return file;
        }

        static void DrawBackground(Graphics g, string seed)
        {
            using (var bg = new LinearGradientBrush(new Rectangle(0, 0, W, H), Color.FromArgb(2, 9, 4), Color.FromArgb(5, 30, 13), 30f))
                g.FillRectangle(bg, 0, 0, W, H);

            using (var grid = new Pen(Color.FromArgb(20, Branding.Green), 1))
            {
                for (int x = 0; x < W; x += 26) g.DrawLine(grid, x, 0, x, H);
                for (int y = 0; y < H; y += 26) g.DrawLine(grid, 0, y, W, y);
            }

            var rnd = new Random(seed.GetHashCode() ^ (int)(DateTime.UtcNow.Ticks >> 24));
            const int cell = 18;
            using (var font = new Font(Branding.MonoFont, 15, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                for (int c = 0; c < W / cell + 1; c++)
                {
                    if (rnd.NextDouble() < 0.3) continue;
                    int len = rnd.Next(5, 17);
                    int head = rnd.Next(-2, H / cell + 6);
                    for (int k = 0; k < len; k++)
                    {
                        int row = head - k;
                        if (row < 0) break;
                        if (row * cell > H) continue;
                        int alpha = k == 0 ? 210 : Math.Max(14, 150 - k * 10);
                        Color col = k == 0 ? Color.FromArgb(alpha, 200, 255, 210) : Color.FromArgb(alpha, Branding.Green);
                        using (var b = new SolidBrush(col))
                            g.DrawString(Glyphs[rnd.Next(Glyphs.Length)].ToString(), font, b, c * cell + 1, row * cell - 2);
                    }
                }
            }

            // Abdunkeln, damit Text und Bild gut lesbar sind
            using (var shade = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.FillRectangle(shade, 0, 0, W, H);
            using (var panel = new SolidBrush(Color.FromArgb(190, 2, 10, 5)))
            using (var path = Branding.RoundRect(new RectangleF(272, 52, W - 296, H - 104), 10))
                g.FillPath(panel, path);
        }

        static void DrawAvatar(Graphics g, Rectangle r, string avatarFile, ChannelInfo ch)
        {
            using (var back = new SolidBrush(Branding.Bg)) g.FillRectangle(back, r);
            using (var img = AvatarCache.Load(avatarFile))
            {
                if (img != null)
                {
                    g.DrawImage(img, r);
                }
                else
                {
                    using (var f = new Font(Branding.MonoFont, 110, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (var b = new SolidBrush(Branding.Green))
                    using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        g.DrawString(ch.Login.Substring(0, 1).ToUpperInvariant(), f, b, r, sf);
                }
            }
            using (var tint = new SolidBrush(Color.FromArgb(28, Branding.Green))) g.FillRectangle(tint, r);
            using (var frame = new Pen(Color.FromArgb(170, Branding.Green), 2)) g.DrawRectangle(frame, r);

            // Eckklammern wie in einer Zielerfassung
            var o = Rectangle.Inflate(r, 9, 9);
            int len = 28;
            using (var p = new Pen(Branding.Green, 4) { StartCap = LineCap.Square, EndCap = LineCap.Square })
            {
                g.DrawLines(p, new[] { new Point(o.Left, o.Top + len), new Point(o.Left, o.Top), new Point(o.Left + len, o.Top) });
                g.DrawLines(p, new[] { new Point(o.Right - len, o.Top), new Point(o.Right, o.Top), new Point(o.Right, o.Top + len) });
                g.DrawLines(p, new[] { new Point(o.Left, o.Bottom - len), new Point(o.Left, o.Bottom), new Point(o.Left + len, o.Bottom) });
                g.DrawLines(p, new[] { new Point(o.Right - len, o.Bottom), new Point(o.Right, o.Bottom), new Point(o.Right, o.Bottom - len) });
            }
        }

        static void DrawTexts(Graphics g, ChannelInfo ch, bool isTest, float x)
        {
            float maxW = W - x - 40;
            using (var head = new Font(Branding.MonoFont, 22, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var green = new SolidBrush(Branding.Green))
                g.DrawString(L.T(isTest ? "hero.test" : "hero.incoming"), head, green, x, 72);

            string name = HeroName(ch);
            using (var nameFont = FitFont(g, name, 52, 26, maxW))
            using (var light = new SolidBrush(Color.FromArgb(236, 255, 240)))
                g.DrawString(Truncate(g, name, nameFont, maxW), nameFont, light, x - 4, 108);

            float by = 196;
            var badge = new RectangleF(x, by, 78, 32);
            using (var red = new SolidBrush(Branding.LiveRed))
            using (var path = Branding.RoundRect(badge, 6))
                g.FillPath(red, path);
            using (var bf = new Font(Branding.MonoFont, 19, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString("LIVE", bf, Brushes.White, badge, sf);

            string game = !string.IsNullOrEmpty(ch.Game) ? ch.Game : "twitch.tv/" + ch.Login;
            using (var gf = new Font(Branding.MonoFont, 21, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var green = new SolidBrush(Branding.Green))
                g.DrawString(Truncate(g, Latin(game, "twitch.tv/" + ch.Login), gf, maxW - 92), gf, green, x + 92, by + 4);

            string info = ch.IsLive && ch.Viewers > 0 ? L.F("hero.viewers", ch.Viewers.ToString("N0")) : "twitch.tv/" + ch.Login;
            using (var inf = new Font(Branding.MonoFont, 17, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var dim = new SolidBrush(Color.FromArgb(190, Branding.Green)))
                g.DrawString(info, inf, dim, x, by + 46);

            using (var ff = new Font(Branding.MonoFont, 15, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var dim = new SolidBrush(Color.FromArgb(150, Branding.Green)))
                g.DrawString(L.T("hero.footer") + "  " + DateTime.Now.ToString("HH:mm"), ff, dim, x, H - 82);
        }

        static void DrawScanlines(Graphics g)
        {
            using (var line = new Pen(Color.FromArgb(36, 0, 0, 0), 1))
                for (int y = 0; y < H; y += 3) g.DrawLine(line, 0, y, W, y);
        }

        /// <summary>Consolas kann keine asiatischen Schriften. Dann den Login-Namen zeigen.</summary>
        static string HeroName(ChannelInfo ch) => Latin(ch.Name, ch.Login);

        static string Latin(string text, string fallback) =>
            string.IsNullOrEmpty(text) || text.Any(c => c > 0x24F && !char.IsPunctuation(c) && !char.IsWhiteSpace(c)) ? fallback : text;

        static Font FitFont(Graphics g, string text, float maxPx, float minPx, float maxWidth)
        {
            for (float px = maxPx; px > minPx; px -= 2)
            {
                var f = new Font(Branding.MonoFont, px, FontStyle.Bold, GraphicsUnit.Pixel);
                if (g.MeasureString(text, f).Width <= maxWidth) return f;
                f.Dispose();
            }
            return new Font(Branding.MonoFont, minPx, FontStyle.Bold, GraphicsUnit.Pixel);
        }

        static string Truncate(Graphics g, string text, Font f, float maxWidth)
        {
            if (g.MeasureString(text, f).Width <= maxWidth) return text;
            for (int n = text.Length - 1; n > 1; n--)
            {
                string t = text.Substring(0, n).TrimEnd() + "…";
                if (g.MeasureString(t, f).Width <= maxWidth) return t;
            }
            return text.Substring(0, 1) + "…";
        }

        static void Cleanup()
        {
            try
            {
                foreach (var f in Directory.GetFiles(Paths.HeroDir, "hero_*.png"))
                    if ((DateTime.UtcNow - File.GetCreationTimeUtc(f)).TotalHours > 24) File.Delete(f);
            }
            catch { }
        }
    }
}
