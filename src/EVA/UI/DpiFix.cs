using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Eva.UI
{
    /// <summary>
    /// Skalierung für Bildschirme mit unterschiedlicher Vergrößerung (z. B. Full HD mit 100 % und 4K mit 150 %).
    ///
    /// .NET Framework 4.8 legt jedes Fenster für die Systemskalierung an (Hauptbildschirm bei der Windows-Anmeldung)
    /// und zeichnet Punktschriften immer in dieser Skalierung. Erscheint ein Fenster auf einem Bildschirm mit
    /// anderer Skalierung, stimmen Größe und Schrift nicht, und den ersten Wechsel zurück auf die Systemskalierung
    /// überspringt WinForms. Abhilfe: In OnLoad, vor dem Anzeigen, WM_DPICHANGED mit der Skalierung des
    /// Zielbildschirms schicken. WinForms rechnet dann Maße und Schriften selbst um, auch bei späteren Wechseln.
    ///
    /// Alle Formulare setzen dafür AutoScaleMode.Dpi und AutoScaleDimensions 96: Maße im Code gelten für 100 %.
    /// </summary>
    internal static class DpiFix
    {
        const int WM_DPICHANGED = 0x02E0;
        const uint MONITOR_DEFAULTTONEAREST = 2;

        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        static extern IntPtr MonitorFromPoint(Native.POINT pt, uint flags);

        [DllImport("shcore.dll")]
        static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);

        [DllImport("user32.dll")]
        static extern uint GetDpiForSystem();

        static int _systemDpi;

        /// <summary>Skalierung, in der .NET neue Fenster anlegt und Punktschriften zeichnet.</summary>
        public static int SystemDpi
        {
            get
            {
                if (_systemDpi > 0) return _systemDpi;
                try { _systemDpi = (int)GetDpiForSystem(); }
                catch (EntryPointNotFoundException)
                {
                    using (var g = Graphics.FromHwnd(IntPtr.Zero)) _systemDpi = (int)Math.Round(g.DpiX);
                }
                if (_systemDpi <= 0) _systemDpi = 96;
                return _systemDpi;
            }
        }

        /// <summary>
        /// Schrift für Steuerelemente, die nach einem Skalierungswechsel neu entstehen (Neuaufbau nach Sprachwechsel).
        /// Vor dem ersten Anzeigen ist der Faktor 1.
        /// </summary>
        public static Font Font(Control c, string family, float points, FontStyle style = FontStyle.Regular) =>
            new Font(family, points * c.DeviceDpi / SystemDpi, style);

        /// <summary>Windows-Dialogschrift, passend zur aktuellen Skalierung des Fensters.</summary>
        public static Font UiFont(Control c)
        {
            Font f = SystemFonts.MessageBoxFont;
            return c.DeviceDpi == SystemDpi ? f : new Font(f.FontFamily, f.SizeInPoints * c.DeviceDpi / SystemDpi, f.Style);
        }

        /// <summary>
        /// Aus OnLoad aufrufen. Passt die Skalierung an den Zielbildschirm an und setzt das Fenster mittig darauf,
        /// höchstens so groß wie der Arbeitsbereich. Ziel ist das sichtbare Besitzerfenster, sonst der Bildschirm
        /// mit dem Mauszeiger.
        /// </summary>
        /// <returns>
        /// True, wenn die Skalierung geändert wurde. Eigene Schriften der Steuerelemente rechnet WinForms dabei nicht
        /// um: danach neu setzen (mit <see cref="Font"/>) oder das Fenster neu aufbauen.
        /// </returns>
        public static bool Apply(Form form)
        {
            if (form == null || !form.IsHandleCreated) return false;
            bool changed = false;
            Form owner = form.Owner != null && form.Owner.Visible && form.Owner.WindowState != FormWindowState.Minimized ? form.Owner : null;
            Rectangle area = owner != null ? owner.Bounds : Screen.FromPoint(Cursor.Position).WorkingArea;
            var center = new Point(area.Left + area.Width / 2, area.Top + area.Height / 2);
            Rectangle wa = Screen.FromPoint(center).WorkingArea;

            try
            {
                int actual = MonitorDpi(center), assumed = form.DeviceDpi;
                if (actual > 0 && assumed > 0 && actual != assumed)
                {
                    var target = new Native.RECT
                    {
                        Left = form.Left,
                        Top = form.Top,
                        Right = form.Left + form.Width * actual / assumed,
                        Bottom = form.Top + form.Height * actual / assumed
                    };
                    IntPtr p = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(Native.RECT)));
                    try
                    {
                        Marshal.StructureToPtr(target, p, false);
                        SendMessage(form.Handle, WM_DPICHANGED, (IntPtr)((actual << 16) | actual), p);
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(p);
                    }
                    changed = form.DeviceDpi != assumed;
                    Log.Info($"Skalierung {form.GetType().Name}: {assumed} -> {actual} dpi, jetzt {form.DeviceDpi} dpi, {form.Width}x{form.Height}");
                }
            }
            catch (Exception ex) when (ex is EntryPointNotFoundException || ex is DllNotFoundException)
            {
                // Vor Windows 8.1 fehlen die Aufrufe; dann bleibt es bei der Systemskalierung
            }

            if (form.Height > wa.Height) form.Height = wa.Height;
            if (form.Width > wa.Width) form.Width = wa.Width;
            int x = Math.Max(wa.Left, Math.Min(center.X - form.Width / 2, wa.Right - form.Width));
            int y = Math.Max(wa.Top, Math.Min(center.Y - form.Height / 2, wa.Bottom - form.Height));
            form.Location = new Point(x, y);
            return changed;
        }

        static int MonitorDpi(Point p)
        {
            IntPtr monitor = MonitorFromPoint(new Native.POINT { X = p.X, Y = p.Y }, MONITOR_DEFAULTTONEAREST);
            return GetDpiForMonitor(monitor, 0, out uint dpi, out _) == 0 ? (int)dpi : 0;
        }
    }
}
