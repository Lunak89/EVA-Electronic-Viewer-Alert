using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace Eva
{
    /// <summary>
    /// Oberflächentexte aus Lang\&lt;code&gt;.json, in die EVA.exe eingebettet. Eine neue Sprache ist eine neue Datei
    /// mit denselben Schlüsseln wie en.json; sie erscheint ohne Codeänderung in der Sprachauswahl.
    /// tools\check_lang.ps1 prüft die Dateien bei jedem Bauen.
    /// </summary>
    internal static class L
    {
        const string Prefix = "Eva.Lang.";
        /// <summary>Gilt, wenn die Windows-Sprache fehlt, und für einzelne fehlende Texte.</summary>
        const string FallbackCode = "en";

        static readonly SortedDictionary<string, Dictionary<string, string>> All = Load();
        static Dictionary<string, string> _current = All[Resolve("auto")];

        /// <summary>Codes und Eigennamen aller eingebauten Sprachen, nach Code sortiert.</summary>
        public static IEnumerable<(string code, string name)> Languages =>
            All.Select(l => (l.Key, l.Value.TryGetValue("_language", out string n) ? n : l.Key));

        public static bool IsAvailable(string code) => code != null && All.ContainsKey(code);

        /// <param name="setting">Sprachcode oder "auto" (folgt der Windows-Sprache).</param>
        public static void Apply(string setting) => _current = All[Resolve(setting)];

        static string Resolve(string setting)
        {
            if (IsAvailable(setting)) return setting;
            var ui = CultureInfo.CurrentUICulture;
            // Erst die genaue Sprache (z. B. "pt-BR"), dann die allgemeine ("de")
            if (IsAvailable(ui.Name)) return ui.Name;
            if (IsAvailable(ui.TwoLetterISOLanguageName)) return ui.TwoLetterISOLanguageName;
            return FallbackCode;
        }

        public static string T(string key) =>
            _current.TryGetValue(key, out string text) || All[FallbackCode].TryGetValue(key, out text) ? text : key;

        public static string F(string key, params object[] args) => string.Format(T(key), args);

        static SortedDictionary<string, Dictionary<string, string>> Load()
        {
            var all = new SortedDictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            var assembly = Assembly.GetExecutingAssembly();
            foreach (string res in assembly.GetManifestResourceNames())
            {
                if (!res.StartsWith(Prefix, StringComparison.Ordinal) || !res.EndsWith(".json", StringComparison.Ordinal)) continue;
                using (var reader = new StreamReader(assembly.GetManifestResourceStream(res), Encoding.UTF8))
                    all[res.Substring(Prefix.Length, res.Length - Prefix.Length - ".json".Length)] =
                        J.Deserialize<Dictionary<string, string>>(reader.ReadToEnd());
            }
            return all;
        }
    }
}
