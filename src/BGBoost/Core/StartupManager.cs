using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace BGBoost.Core;

/// <summary>
/// 시작 프로그램 목록과 사용/사용 안 함. 작업 관리자와 같은 방식(StartupApproved)이라 언제든 되돌릴 수 있다.
/// 삭제는 등록 정보를 ProgramData\BGBoost\startup-removed.json에 남긴 뒤 지운다.
/// </summary>
public static class StartupManager
{
    public enum Source { UserRun, MachineRun, MachineRun32, UserFolder, CommonFolder }

    public sealed record Entry(string Name, string Command, Source Source, bool Enabled, string ExePath, long ExeSize)
    {
        public string Where => Source switch
        {
            Source.UserRun => "사용자",
            Source.MachineRun or Source.MachineRun32 => "모든 사용자",
            _ => "시작 폴더",
        };

        /// <summary>실행 파일 크기로 어림한 부팅 영향 (작업 관리자의 실측값과는 다를 수 있음).</summary>
        public string Impact => ExeSize switch
        {
            0 => "알 수 없음",
            > 60L << 20 => "높음",
            > 8L << 20 => "중간",
            _ => "낮음",
        };
    }

    const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Run32Path = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
    const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

    static string UserFolder => Environment.GetFolderPath(Environment.SpecialFolder.Startup);
    static string CommonFolder => Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup);

    static (RegistryHive Hive, string Key) ApprovedKey(Source s) => s switch
    {
        Source.UserRun => (RegistryHive.CurrentUser, Approved + "Run"),
        Source.MachineRun => (RegistryHive.LocalMachine, Approved + "Run"),
        Source.MachineRun32 => (RegistryHive.LocalMachine, Approved + "Run32"),
        Source.UserFolder => (RegistryHive.CurrentUser, Approved + "StartupFolder"),
        _ => (RegistryHive.LocalMachine, Approved + "StartupFolder"),
    };

    static bool IsEnabled(Source s, string name)
    {
        var (hive, key) = ApprovedKey(s);
        using var root = Reg.Base(hive);
        using var k = root.OpenSubKey(key);
        return k?.GetValue(name) is not byte[] { Length: > 0 } b || (b[0] & 1) == 0; // 짝수(02,06)=사용, 홀수(03,07)=사용 안 함
    }

    public static List<Entry> List()
    {
        var list = new List<Entry>();
        void FromRun(RegistryHive hive, string path, Source src)
        {
            using var root = Reg.Base(hive);
            using var k = root.OpenSubKey(path);
            if (k == null) return;
            foreach (var n in k.GetValueNames())
            {
                if (n.Length == 0 || k.GetValue(n) is not string cmd) continue;
                string exe = ExeFromCommand(cmd);
                list.Add(new Entry(n, cmd, src, IsEnabled(src, n), exe, SizeOf(exe)));
            }
        }
        FromRun(RegistryHive.CurrentUser, RunPath, Source.UserRun);
        FromRun(RegistryHive.LocalMachine, RunPath, Source.MachineRun);
        FromRun(RegistryHive.LocalMachine, Run32Path, Source.MachineRun32);
        void FromFolder(string dir, Source src)
        {
            if (!Directory.Exists(dir)) return;
            foreach (var f in Directory.GetFiles(dir))
            {
                if (Path.GetFileName(f).Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                string target = f.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? ShortcutTarget(f) ?? f : f;
                list.Add(new Entry(Path.GetFileName(f), f, src, IsEnabled(src, Path.GetFileName(f)), target, SizeOf(target)));
            }
        }
        FromFolder(UserFolder, Source.UserFolder);
        FromFolder(CommonFolder, Source.CommonFolder);
        return list;
    }

    public static void SetEnabled(Entry e, bool on)
    {
        var (hive, key) = ApprovedKey(e.Source);
        var data = new byte[12];
        data[0] = (byte)(on ? 2 : 3);
        if (!on) BitConverter.GetBytes(DateTime.Now.ToFileTime()).CopyTo(data, 4);
        using var root = Reg.Base(hive);
        using var k = root.CreateSubKey(key, true);
        k.SetValue(e.Name, data, RegistryValueKind.Binary);
        Store.Log($"[시작 프로그램] {e.Name}: {(on ? "사용" : "사용 안 함")}");
    }

    public static void Remove(Entry e)
    {
        // 되살릴 수 있게 기록을 남긴다
        try
        {
            string log = Path.Combine(Store.Dir, "startup-removed.json");
            var all = File.Exists(log) ? JsonSerializer.Deserialize<List<Entry>>(File.ReadAllText(log)) ?? new() : new List<Entry>();
            all.Add(e);
            Directory.CreateDirectory(Store.Dir);
            File.WriteAllText(log, JsonSerializer.Serialize(all, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }

        switch (e.Source)
        {
            case Source.UserRun or Source.MachineRun or Source.MachineRun32:
                var hive = e.Source == Source.UserRun ? RegistryHive.CurrentUser : RegistryHive.LocalMachine;
                Reg.Delete(hive, e.Source == Source.MachineRun32 ? Run32Path : RunPath, e.Name);
                break;
            default:
                // 시작 폴더 바로가기는 휴지통으로
                Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(e.Command, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                    Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                break;
        }
        var (h, key) = ApprovedKey(e.Source);
        using (var root = Reg.Base(h)) using (var k = root.OpenSubKey(key, true)) k?.DeleteValue(e.Name, false);
        Store.Log($"[시작 프로그램 삭제] {e.Name}: {e.Command}");
    }

    public static string ExeFromCommand(string cmd)
    {
        cmd = Environment.ExpandEnvironmentVariables(cmd.Trim());
        if (cmd.StartsWith('"'))
        {
            int end = cmd.IndexOf('"', 1);
            return end > 1 ? cmd[1..end] : cmd.Trim('"');
        }
        var m = Regex.Match(cmd, @"^(.+?\.exe)\b", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : cmd.Split(' ')[0];
    }

    static long SizeOf(string path)
    {
        try { return File.Exists(path) ? new FileInfo(path).Length : 0; } catch { return 0; }
    }

    static string? ShortcutTarget(string lnk)
    {
        try
        {
            var t = Type.GetTypeFromProgID("WScript.Shell");
            if (t == null) return null;
            dynamic sh = Activator.CreateInstance(t)!;
            dynamic sc = sh.CreateShortcut(lnk);
            string target = sc.TargetPath;
            return string.IsNullOrEmpty(target) ? null : target;
        }
        catch { return null; }
    }

    public static Icon? IconFor(Entry e)
    {
        try { return File.Exists(e.ExePath) ? Icon.ExtractAssociatedIcon(e.ExePath) : null; } catch { return null; }
    }
}
