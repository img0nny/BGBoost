using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace BGBoost.Core;

/// <summary>배틀그라운드 설치 위치와 실행 여부.</summary>
public static class Pubg
{
    public static readonly string[] ProcessNames =
        { "TslGame", "TslGame_BE", "TslGame_UC", "TslGame_ZK", "TslGame_SE", "ExecPubg" };

    const string RelativeExe = @"steamapps\common\PUBG\TslGame\Binaries\Win64\TslGame.exe";

    public static bool IsRunning() =>
        ProcessNames.Any(n => { var ps = Process.GetProcessesByName(n); foreach (var p in ps) p.Dispose(); return ps.Length > 0; });

    public static string? FindExe()
    {
        // 1) 실행 중이면 그 경로
        foreach (var p in Process.GetProcessesByName("TslGame"))
        {
            using (p)
            {
                try { var path = p.MainModule?.FileName; if (!string.IsNullOrEmpty(path)) return path; } catch { }
            }
        }

        // 2) Steam 라이브러리
        foreach (var lib in SteamLibraries())
        {
            var exe = Path.Combine(lib, RelativeExe);
            if (File.Exists(exe)) return CanonicalPath(exe);
        }
        return null;
    }

    /// <summary>실제 디스크상의 대소문자 그대로의 경로 (Windows 그래픽 설정 등록용).</summary>
    static string CanonicalPath(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var sb = new System.Text.StringBuilder(1024);
            uint n = GetFinalPathNameByHandle(fs.SafeFileHandle, sb, (uint)sb.Capacity, 0);
            if (n > 0 && n < sb.Capacity)
            {
                string s = sb.ToString();
                return s.StartsWith(@"\\?\UNC\") ? @"\\" + s[8..] : s.StartsWith(@"\\?\") ? s[4..] : s;
            }
        }
        catch { }
        return Path.GetFullPath(path);
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    static extern uint GetFinalPathNameByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle h, System.Text.StringBuilder path, uint len, uint flags);

    static IEnumerable<string> SteamLibraries()
    {
        var roots = new List<string>();
        void Add(string? p) { if (!string.IsNullOrWhiteSpace(p)) roots.Add(p.Replace('/', '\\')); }

        try { using var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"); Add(k?.GetValue("SteamPath") as string); } catch { }
        try
        {
            using var k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32).OpenSubKey(@"SOFTWARE\Valve\Steam");
            Add(k?.GetValue("InstallPath") as string);
        }
        catch { }
        Add(@"C:\Program Files (x86)\Steam");

        var result = new List<string>();
        foreach (var root in roots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            result.Add(root);
            var vdf = Path.Combine(root, @"steamapps\libraryfolders.vdf");
            if (!File.Exists(vdf)) continue;
            try
            {
                foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                    result.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
            }
            catch { }
        }
        return result.Distinct(StringComparer.OrdinalIgnoreCase);
    }
}
