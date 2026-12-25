using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Web.Script.Serialization;

namespace Eva
{
    /// <summary>JSON-Helfer auf Basis von JavaScriptSerializer (in .NET Framework enthalten).</summary>
    internal static class J
    {
        static JavaScriptSerializer Create() => new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };

        public static object Parse(string json) => Create().DeserializeObject(json);
        public static string Serialize(object value) => Create().Serialize(value);
        public static T Deserialize<T>(string json) => Create().Deserialize<T>(json);

        public static object Get(object obj, string key) =>
            obj is IDictionary<string, object> d && d.TryGetValue(key, out object v) ? v : null;

        public static string Str(object obj, string key)
        {
            object v = Get(obj, key);
            if (v == null) return null;
            return v as string ?? Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        public static int Int(object obj, string key, int fallback = 0)
        {
            object v = Get(obj, key);
            if (v == null) return fallback;
            try { return Convert.ToInt32(v, CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        public static IList Arr(object obj, string key) => Get(obj, key) as IList;

        public static DateTime? Date(object obj, string key)
        {
            string s = Str(obj, key);
            if (string.IsNullOrEmpty(s)) return null;
            if (DateTime.TryParse(s, CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime d))
                return d;
            return null;
        }
    }
}
