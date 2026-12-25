using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Eva.UI
{
    /// <summary>
    /// Zweizeilige Anzeige direkt in der Taskleiste (wie NetSpeedMonitor), als Kindfenster der Taskleiste.
    /// Windows 10: in ReBarWindow32, die Taskliste (MSTaskSwWClass) wird um die eigene Breite verkleinert.
    /// Windows 11: in Shell_TrayWnd, links neben dem Infobereich (TrayNotifyWnd).
    /// Alle Aufrufe laufen auf dem UI-Thread und dürfen ihn nie blockieren (die Taskleiste hängt sonst mit).
    /// </summary>
    internal sealed class TaskbarDisplay : NativeWindow, IDisposable
    {
        public event Action<Point, MouseButtons> Clicked;

        readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer { Interval = 1000 };
        readonly SynchronizationContext _ui;
        IntPtr _taskbar, _host, _taskSw;
        bool _useRebar, _horizontal = true, _layered = true;
        bool _enabled, _transparent, _dirty = true, _treeLogged;
        int _offset, _errors;
        string _line1 = "EVA", _line2 = "…";
        Color _color1 = Branding.Green, _color2 = Branding.GreenDim;
        Rectangle _rect;
        float _fontPx = 12;
        int _lastTaskSwSize = -1, _reserved;
        readonly Queue<DateTime> _shrinks = new Queue<DateTime>();
        DateTime _shrinkBlockedUntil = DateTime.MinValue;
        Bitmap _paintBitmap;

        public TaskbarDisplay()
        {
            _ui = SynchronizationContext.Current;
            _timer.Tick += (s, e) => Tick();
        }

        public bool IsAttached => Handle != IntPtr.Zero;

        public void SetEnabled(bool enabled)
        {
            if (_enabled == enabled) return;
            _enabled = enabled;
            if (enabled) { _timer.Start(); Tick(); }
            else { _timer.Stop(); Detach(); }
        }

        public void SetStyle(bool transparent, int offset)
        {
            if (_transparent == transparent && _offset == offset) return;
            _transparent = transparent;
            _offset = Math.Max(0, offset);
            _dirty = true;
            Tick();
        }

        public void SetContent(string line1, string line2, Color color1, Color color2)
        {
            if (line1 == _line1 && line2 == _line2 && color1 == _color1 && color2 == _color2) return;
            _line1 = line1; _line2 = line2; _color1 = color1; _color2 = color2;
            _dirty = true;
            Tick();
        }

        /// <summary>Nach Explorer-Neustart (TaskbarCreated) neu einhängen.</summary>
        public void Reattach()
        {
            Detach();
            Tick();
        }

        void Tick()
        {
            if (!_enabled) return;
            try
            {
                if (Handle == IntPtr.Zero || !Native.IsWindow(_host) || !Native.IsWindow(_taskbar))
                {
                    Detach();
                    if (!Attach()) return;
                }
                Layout();
            }
            catch (Exception ex)
            {
                if (_errors++ < 5) Log.Error("Taskleisten-Anzeige", ex);
            }
        }

        bool Attach()
        {
            _taskbar = Native.FindWindow("Shell_TrayWnd", null);
            if (_taskbar == IntPtr.Zero) return false;
            if (!_treeLogged) { LogTree(); _treeLogged = true; }

            IntPtr rebar = Native.FindWindowEx(_taskbar, IntPtr.Zero, "ReBarWindow32", null);
            _taskSw = rebar != IntPtr.Zero ? Native.FindWindowEx(rebar, IntPtr.Zero, "MSTaskSwWClass", null) : IntPtr.Zero;
            _useRebar = rebar != IntPtr.Zero && _taskSw != IntPtr.Zero &&
                        (!OsInfo.IsWindows11 || (Native.IsWindowVisible(rebar) && Native.IsWindowVisible(_taskSw)));
            _host = _useRebar ? rebar : _taskbar;
            if (!_useRebar) _taskSw = IntPtr.Zero;

            var cp = new CreateParams
            {
                Caption = "EVA",
                Parent = _host,
                Style = Native.WS_CHILD | Native.WS_CLIPSIBLINGS,
                ExStyle = _layered ? Native.WS_EX_LAYERED : 0,
                X = 0, Y = 0, Width = 1, Height = 1
            };
            try
            {
                CreateHandle(cp);
            }
            catch (Exception ex) when (_layered)
            {
                Log.Warn("Transparentes Kindfenster nicht möglich, nutze einfaches Fenster: " + ex.Message);
                _layered = false;
                cp.ExStyle = 0;
                CreateHandle(cp);
            }
            _lastTaskSwSize = -1;
            _rect = Rectangle.Empty;
            _dirty = true;
            Log.Info($"Taskleisten-Anzeige eingehängt: Windows 11={OsInfo.IsWindows11}, ReBar={_useRebar}, layered={_layered}");
            return Handle != IntPtr.Zero;
        }

        void Detach()
        {
            RestoreTaskList();
            if (Handle != IntPtr.Zero)
            {
                try { DestroyHandle(); } catch { }
            }
            _host = IntPtr.Zero;
            _taskSw = IntPtr.Zero;
            _lastTaskSwSize = -1;
            _rect = Rectangle.Empty;
        }

        void Layout()
        {
            Native.GetWindowRect(_taskbar, out Native.RECT tb);
            _horizontal = tb.Width >= tb.Height;
            Native.GetClientRect(_host, out Native.RECT hc);
            float scale = Dpi() / 96f;
            int offset = (int)Math.Round(_offset * scale);

            int thickness = _horizontal ? hc.Height : hc.Width;
            _fontPx = _horizontal
                ? Math.Max(9f, Math.Min(thickness * 0.30f, 16f * scale))
                : (float)Math.Round(11f * scale);
            Size size = Measure(scale, thickness);
            int x, y;

            if (_useRebar && DateTime.UtcNow >= _shrinkBlockedUntil)
            {
                Native.RECT r = Native.RectIn(_taskSw, _host);
                int current = _horizontal ? r.Width : r.Height;
                int reserve = (_horizontal ? size.Width : size.Height) + offset;
                int full = (_lastTaskSwSize >= 0 && current == _lastTaskSwSize) ? current + _reserved : current;
                int wanted = Math.Max(0, full - reserve);
                if (current != wanted)
                {
                    if (TooManyShrinks())
                    {
                        Log.Warn("Taskliste setzt sich immer wieder zurück, Anzeige überlagert sie für 10 Minuten");
                        _shrinkBlockedUntil = DateTime.UtcNow.AddMinutes(10);
                        RestoreTaskList();
                        return;
                    }
                    if (_horizontal) Native.MoveWindow(_taskSw, r.Left, r.Top, wanted, r.Height, true);
                    else Native.MoveWindow(_taskSw, r.Left, r.Top, r.Width, wanted, true);
                }
                _lastTaskSwSize = wanted;
                _reserved = reserve;
                if (_horizontal) { x = r.Left + wanted; y = 0; }
                else { x = 0; y = r.Top + wanted; }
            }
            else if (_useRebar)
            {
                // Ausweichbetrieb: ans Ende der Taskliste legen, ohne sie zu verkleinern
                Native.RECT r = Native.RectIn(_taskSw, _host);
                if (_horizontal) { x = r.Right - size.Width - offset; y = 0; }
                else { x = 0; y = r.Bottom - size.Height - offset; }
            }
            else
            {
                IntPtr tray = Native.FindWindowEx(_taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
                bool ok = false;
                Native.RECT tr = default;
                if (tray != IntPtr.Zero)
                {
                    tr = Native.RectIn(tray, _host);
                    ok = tr.Width > 0 && tr.Height > 0 && tr.Left >= 0 && tr.Left <= hc.Right;
                }
                int gap = (int)Math.Round(4 * scale);
                if (_horizontal)
                {
                    int edge = ok ? tr.Left : (int)(hc.Width * 0.75);
                    x = edge - size.Width - offset - gap; y = 0;
                }
                else
                {
                    int edge = ok ? tr.Top : (int)(hc.Height * 0.75);
                    x = 0; y = edge - size.Height - offset - gap;
                }
            }

            x = Math.Max(0, x);
            y = Math.Max(0, y);
            var rect = new Rectangle(x, y, size.Width, size.Height);
            bool sizeChanged = rect.Size != _rect.Size;
            bool onTop = Native.GetWindow(_host, Native.GW_CHILD) == Handle;
            if (rect != _rect || !onTop || !Native.IsWindowVisible(Handle))
            {
                Native.SetWindowPos(Handle, Native.HWND_TOP, x, y, rect.Width, rect.Height, Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
                _rect = rect;
            }
            if (_dirty || sizeChanged) Render(scale);
        }

        bool TooManyShrinks()
        {
            DateTime now = DateTime.UtcNow;
            _shrinks.Enqueue(now);
            while (_shrinks.Count > 0 && (now - _shrinks.Peek()).TotalSeconds > 20) _shrinks.Dequeue();
            return _shrinks.Count > 8;
        }

        void RestoreTaskList()
        {
            try
            {
                if (_taskSw == IntPtr.Zero || _lastTaskSwSize < 0 || !Native.IsWindow(_taskSw)) return;
                IntPtr parent = Native.GetParent(_taskSw);
                Native.RECT r = Native.RectIn(_taskSw, parent);
                if (_horizontal && r.Width == _lastTaskSwSize)
                    Native.MoveWindow(_taskSw, r.Left, r.Top, r.Width + _reserved, r.Height, true);
                else if (!_horizontal && r.Height == _lastTaskSwSize)
                    Native.MoveWindow(_taskSw, r.Left, r.Top, r.Width, r.Height + _reserved, true);
            }
            catch { }
            finally
            {
                _lastTaskSwSize = -1;
            }
        }

        float Dpi()
        {
            try
            {
                uint d = Native.GetDpiForWindow(_taskbar);
                if (d > 0) return d;
            }
            catch (EntryPointNotFoundException) { }
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX;
        }

        Font Font1() => new Font(Branding.MonoFont, _fontPx, FontStyle.Bold, GraphicsUnit.Pixel);
        Font Font2() => new Font(Branding.MonoFont, _fontPx, FontStyle.Regular, GraphicsUnit.Pixel);

        Size Measure(float scale, int thickness)
        {
            int pad = (int)Math.Round(6 * scale);
            using (var f1 = Font1())
            using (var f2 = Font2())
            using (var bmp = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(bmp))
            {
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                SizeF s1 = g.MeasureString(_line1, f1, PointF.Empty, StringFormat.GenericTypographic);
                SizeF s2 = g.MeasureString(_line2, f2, PointF.Empty, StringFormat.GenericTypographic);
                if (_horizontal)
                {
                    int w = (int)Math.Ceiling(Math.Max(s1.Width, s2.Width)) + pad * 2 + 2;
                    w = Math.Max(w, (int)(64 * scale));
                    w = (w + 7) / 8 * 8;
                    return new Size(w, thickness);
                }
                int h = (int)Math.Ceiling(s1.Height + s2.Height) + pad * 2;
                return new Size(thickness, h);
            }
        }

        void Render(float scale)
        {
            _dirty = false;
            int w = _rect.Width, h = _rect.Height;
            if (w <= 0 || h <= 0) return;
            var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                // Fast unsichtbarer Grund, damit auch transparente Stellen Klicks annehmen
                g.Clear(_layered ? Color.FromArgb(1, 0, 0, 0) : Branding.Bg);

                float m = Math.Max(1f, 3 * scale);
                if (!_transparent || !_layered)
                {
                    var box = new RectangleF(m * 0.5f, m, w - m, h - 2 * m);
                    using (var path = Branding.RoundRect(box, 4 * scale))
                    using (var fill = new SolidBrush(Color.FromArgb(235, Branding.Bg)))
                    using (var edge = new Pen(Color.FromArgb(200, Branding.GreenDark), Math.Max(1f, scale)))
                    {
                        g.FillPath(fill, path);
                        g.DrawPath(edge, path);
                    }
                }

                int pad = (int)Math.Round(6 * scale);
                using (var f1 = Font1())
                using (var f2 = Font2())
                {
                    float lineH = f1.GetHeight(g);
                    float total = lineH * 2;
                    float top = (h - total) / 2f;
                    float maxW = w - 2 * pad;
                    string l2 = Fit(g, _line2, f2, maxW);
                    DrawLine(g, _line1, f1, _color1, pad, top);
                    DrawLine(g, l2, f2, _color2, pad, top + lineH);
                }
            }

            if (_layered) UpdateLayered(bmp);
            else
            {
                _paintBitmap?.Dispose();
                _paintBitmap = bmp;
                Native.InvalidateRect(Handle, IntPtr.Zero, false);
                return;
            }
            bmp.Dispose();
        }

        void DrawLine(Graphics g, string text, Font f, Color c, float x, float y)
        {
            if (_transparent && _layered)
            {
                // Schatten, damit die Schrift auch auf hellen Taskleisten lesbar bleibt
                using (var shadow = new SolidBrush(Color.FromArgb(170, 0, 0, 0)))
                    g.DrawString(text, f, shadow, x + 1, y + 1, StringFormat.GenericTypographic);
            }
            using (var b = new SolidBrush(c)) g.DrawString(text, f, b, x, y, StringFormat.GenericTypographic);
        }

        static string Fit(Graphics g, string text, Font f, float maxW)
        {
            if (string.IsNullOrEmpty(text) || g.MeasureString(text, f, PointF.Empty, StringFormat.GenericTypographic).Width <= maxW) return text;
            for (int n = text.Length - 1; n > 1; n--)
            {
                string t = text.Substring(0, n) + "…";
                if (g.MeasureString(t, f, PointF.Empty, StringFormat.GenericTypographic).Width <= maxW) return t;
            }
            return text.Substring(0, 1);
        }

        void UpdateLayered(Bitmap bmp)
        {
            IntPtr screen = Native.GetDC(IntPtr.Zero);
            IntPtr mem = Native.CreateCompatibleDC(screen);
            IntPtr hBmp = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                hBmp = bmp.GetHbitmap(Color.FromArgb(0));
                old = Native.SelectObject(mem, hBmp);
                var size = new Native.SIZE { cx = bmp.Width, cy = bmp.Height };
                var src = new Native.POINT();
                var blend = new Native.BLENDFUNCTION
                {
                    BlendOp = Native.AC_SRC_OVER,
                    SourceConstantAlpha = 255,
                    AlphaFormat = Native.AC_SRC_ALPHA
                };
                if (!Native.UpdateLayeredWindow(Handle, screen, IntPtr.Zero, ref size, mem, ref src, 0, ref blend, Native.ULW_ALPHA))
                {
                    int err = Marshal.GetLastWin32Error();
                    Log.Warn("UpdateLayeredWindow fehlgeschlagen (" + err + "), wechsle auf einfaches Fenster");
                    _layered = false;
                    _ui?.Post(_ => Reattach(), null);
                }
            }
            finally
            {
                if (old != IntPtr.Zero) Native.SelectObject(mem, old);
                if (hBmp != IntPtr.Zero) Native.DeleteObject(hBmp);
                Native.DeleteDC(mem);
                Native.ReleaseDC(IntPtr.Zero, screen);
            }
        }

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case Native.WM_MOUSEACTIVATE:
                    m.Result = (IntPtr)Native.MA_NOACTIVATE;
                    return;
                case Native.WM_LBUTTONUP:
                case Native.WM_RBUTTONUP:
                    var button = m.Msg == Native.WM_LBUTTONUP ? MouseButtons.Left : MouseButtons.Right;
                    var pos = Cursor.Position;
                    if (_ui != null) _ui.Post(_ => Clicked?.Invoke(pos, button), null);
                    else Clicked?.Invoke(pos, button);
                    return;
                case Native.WM_PAINT when !_layered:
                    base.WndProc(ref m);
                    if (_paintBitmap != null)
                        using (var g = Graphics.FromHwnd(Handle)) g.DrawImageUnscaled(_paintBitmap, 0, 0);
                    return;
            }
            base.WndProc(ref m);
        }

        /// <summary>Fensterstruktur der Taskleiste ins Protokoll (hilft bei Windows-11-Tests).</summary>
        void LogTree()
        {
            try
            {
                var sb = new StringBuilder();
                Native.GetWindowRect(_taskbar, out Native.RECT tb);
                sb.Append($"Taskleiste Shell_TrayWnd {tb}, dpi={Dpi()}");
                Native.EnumChildWindows(_taskbar, (h, l) =>
                {
                    Native.GetWindowRect(h, out Native.RECT r);
                    sb.Append($"\n    {Native.ClassName(h)} in {Native.ClassName(Native.GetParent(h))} sichtbar={Native.IsWindowVisible(h)} {r}");
                    return true;
                }, IntPtr.Zero);
                Log.Info(sb.ToString());
            }
            catch (Exception ex)
            {
                Log.Warn("Taskleisten-Struktur nicht lesbar: " + ex.Message);
            }
        }

        public void Dispose()
        {
            _timer.Stop();
            _timer.Dispose();
            Detach();
            _paintBitmap?.Dispose();
        }
    }
}
