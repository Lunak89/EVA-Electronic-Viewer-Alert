using System;
using System.Collections;
using System.Reflection;
using Eva.UI;
using Microsoft.Win32;

namespace Eva.Notify
{
    /// <summary>
    /// Windows-Meldungen über die WinRT-API, per Reflection geladen (kein Zusatzpaket nötig).
    /// Die App-Kennung (AUMID) wird im Benutzerzweig der Registry angemeldet, ohne Adminrechte.
    /// </summary>
    internal static class Toasts
    {
        public const string Aumid = "Lunak89.EVA";
        const string Ns = "Windows.UI.Notifications";

        static Type _tManager, _tNotifier, _tToast, _tXml;
        static object _notifier;

        public static bool IsReady => _notifier != null;

        public static bool Init()
        {
            try
            {
                Branding.EnsureLogoFile();
                Register();
                Native.SetCurrentProcessExplicitAppUserModelID(Aumid);
                _tManager = WinRtType(Ns + ".ToastNotificationManager", Ns);
                _tNotifier = WinRtType(Ns + ".ToastNotifier", Ns);
                _tToast = WinRtType(Ns + ".ToastNotification", Ns);
                _tXml = WinRtType("Windows.Data.Xml.Dom.XmlDocument", "Windows.Data.Xml.Dom");
                _notifier = _tManager.GetMethod("CreateToastNotifier", new[] { typeof(string) })
                    .Invoke(null, new object[] { Aumid });
                Log.Info("Windows-Meldungen bereit, Einstellung: " + SettingState());
                return true;
            }
            catch (Exception ex)
            {
                Log.Error("Windows-Meldungen nicht verfügbar, nutze Sprechblase", Unwrap(ex));
                _notifier = null;
                return false;
            }
        }

        /// <summary>Name und Logo im Kopf der Meldung. Bei Sprachwechsel erneut aufrufen.</summary>
        public static void Register()
        {
            using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\AppUserModelId\" + Aumid))
            {
                k.SetValue("DisplayName", L.T("app.name"));
                k.SetValue("IconUri", Paths.LogoFile);
                k.SetValue("IconBackgroundColor", "FF06140A");
                k.SetValue("ShowInSettings", 1, RegistryValueKind.DWord);
            }
        }

        public static bool Show(string xml, string tag)
        {
            if (_notifier == null) return false;
            try
            {
                object doc = Activator.CreateInstance(_tXml);
                _tXml.GetMethod("LoadXml", new[] { typeof(string) }).Invoke(doc, new object[] { xml });
                object toast = Activator.CreateInstance(_tToast, doc);
                _tToast.GetProperty("Tag")?.SetValue(toast, tag);
                _tToast.GetProperty("Group")?.SetValue(toast, "eva");
                // WinRT-Objekte sind an ihren Thread gebunden: Notifier für den aufrufenden Thread neu holen.
                object notifier = _tManager.GetMethod("CreateToastNotifier", new[] { typeof(string) })
                    .Invoke(null, new object[] { Aumid });
                _tNotifier.GetMethod("Show").Invoke(notifier, new[] { toast });
                return true;
            }
            catch (Exception ex)
            {
                Log.Error("Windows-Meldung fehlgeschlagen", Unwrap(ex));
                return false;
            }
        }

        /// <summary>Alle EVA-Meldungen aus dem Info-Center entfernen (beim Entfernen von EVA).</summary>
        public static void ClearHistory()
        {
            try
            {
                if (_tManager == null) return;
                object history = _tManager.GetProperty("History").GetValue(null);
                Type tHistory = WinRtType(Ns + ".ToastNotificationHistory", Ns);
                tHistory.GetMethod("Clear", new[] { typeof(string) }).Invoke(history, new object[] { Aumid });
            }
            catch (Exception ex)
            {
                Log.Warn("Info-Center nicht geleert: " + Unwrap(ex).Message);
            }
        }

        /// <summary>Anzahl der EVA-Meldungen im Info-Center (zum Testen).</summary>
        public static int HistoryCount()
        {
            try
            {
                object history = _tManager.GetProperty("History").GetValue(null);
                Type tHistory = WinRtType(Ns + ".ToastNotificationHistory", Ns);
                object list = tHistory.GetMethod("GetHistory", new[] { typeof(string) }).Invoke(history, new object[] { Aumid });
                int n = 0;
                foreach (object _ in (IEnumerable)list) n++;
                return n;
            }
            catch (Exception ex)
            {
                Log.Warn("Verlauf nicht lesbar: " + Unwrap(ex).Message);
                return -1;
            }
        }

        /// <summary>Enabled, DisabledForApplication, DisabledForUser, ...</summary>
        public static string SettingState()
        {
            try { return Convert.ToString(_tNotifier.GetProperty("Setting").GetValue(_notifier)); }
            catch (Exception ex) { return "unbekannt (" + Unwrap(ex).Message + ")"; }
        }

        static Type WinRtType(string fullName, string winmd) =>
            Type.GetType(fullName + ", " + winmd + ", ContentType=WindowsRuntime", false)
            ?? Type.GetType(fullName + ", " + fullName + ", ContentType=WindowsRuntime", true);

        static Exception Unwrap(Exception ex) => ex is TargetInvocationException t && t.InnerException != null ? t.InnerException : ex;
    }
}
