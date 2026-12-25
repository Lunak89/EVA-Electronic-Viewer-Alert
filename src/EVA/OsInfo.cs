using System;
using Microsoft.Win32;

namespace Eva
{
    internal static class OsInfo
    {
        public static int Build { get; } = ReadBuild();
        public static bool IsWindows11 => Build >= 22000;

        static int ReadBuild()
        {
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    if (k?.GetValue("CurrentBuildNumber") is string s && int.TryParse(s, out int b)) return b;
                }
            }
            catch { }
            return Environment.OSVersion.Version.Build;
        }

        static int FrameworkRelease()
        {
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full"))
                    return k?.GetValue("Release") is int r ? r : 0;
            }
            catch { return 0; }
        }

        public static string Describe() =>
            $"Windows build {Build} ({(IsWindows11 ? "Win11" : "Win10")}), 64-bit process={Environment.Is64BitProcess}, " +
            $"CLR {Environment.Version}, NDP release {FrameworkRelease()}";
    }
}
