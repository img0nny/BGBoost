using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using BGBoost.Core;
using Microsoft.Win32;

namespace BGBoost.Tweaks;

internal static class Exec
{
    /// <summary>창 없이 실행하고 (종료 코드, 출력)을 돌려준다.</summary>
    public static (int Code, string Output) Run(string file, params string[] args)
    {
        var psi = new ProcessStartInfo(file)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(30000)) { try { p.Kill(); } catch { } return (-1, "시간 초과"); }
        return (p.ExitCode, stdout.Result + stderr.Result);
    }
}

/// <summary>Windows 서비스를 '사용 안 함'으로 바꾸고 멈춘다. 복원 시 원래 시작 유형으로 되돌린다. 재부팅 불필요.</summary>
public sealed class ServiceTweak : Tweak
{
    readonly string[] _services;

    public ServiceTweak(string id, string name, string category, string description, params string[] services)
    {
        Id = id; Name = name; Category = category; Description = description; _services = services;
    }

    public override string Id { get; }
    public override string Name { get; }
    public override string Category { get; }
    public override string Description { get; }

    static string KeyPath(string svc) => @"SYSTEM\CurrentControlSet\Services\" + svc;

    protected override TweakResult ApplyCore(TweakContext ctx)
    {
        int changed = 0, found = 0;
        foreach (var svc in _services)
        {
            var cur = Reg.Read(RegistryHive.LocalMachine, KeyPath(svc), "Start");
            if (!cur.Exists) continue;
            found++;
            if (cur.Data == "4") continue;
            var b = ctx.GetOrCreateBackup(Id);
            b.TryAdd(svc, cur.Data);
            ctx.Save();
            Reg.Write(RegistryHive.LocalMachine, KeyPath(svc), "Start", RegistryValueKind.DWord, "4");
            Exec.Run("sc.exe", "stop", svc);
            changed++;
        }
        if (found == 0) return Result(TweakStatus.Skipped, "이 PC에 없는 서비스");
        return changed > 0 ? Result(TweakStatus.Applied, "서비스 중지 · 사용 안 함") : Result(TweakStatus.AlreadyOk, "이미 사용 안 함");
    }

    protected override TweakResult RestoreCore(TweakContext ctx)
    {
        var b = ctx.GetBackup(Id);
        if (b == null) return Result(TweakStatus.Skipped, "바꾼 값 없음");
        int restored = 0;
        foreach (var (svc, orig) in b)
        {
            var cur = Reg.Read(RegistryHive.LocalMachine, KeyPath(svc), "Start");
            if (!cur.Exists || cur.Data != "4") continue; // 사용자가 직접 바꿨으면 그대로
            Reg.Write(RegistryHive.LocalMachine, KeyPath(svc), "Start", RegistryValueKind.DWord, orig);
            if (orig == "2") Exec.Run("sc.exe", "start", svc);
            restored++;
        }
        ctx.RemoveBackup(Id);
        return restored > 0 ? Result(TweakStatus.Restored) : Result(TweakStatus.Kept, "사용자가 바꾼 값 유지");
    }
}

/// <summary>현재 전원 옵션에서 CPU 코어 파킹 해제, 최소 프로세서 상태 100%, USB 선택적 절전 해제. 즉시 반영.</summary>
public sealed class PowerCpuTweak : Tweak
{
    public override string Id => "power-cpu";
    public override string Name => "CPU 코어 파킹·최소 클럭·USB 절전 해제";
    public override string Category => "전원 & CPU";
    public override string Description => "CPU 코어가 잠들거나 클럭이 내려가 순간 프레임이 떨어지는 것과, 마우스·키보드 USB가 절전에 들어가는 것을 막습니다.";

    const string SubProcessor = "54533251-82be-4824-96c1-47b60b740d00";
    const string SubUsb = "2a737441-1930-4402-8d77-b2bebba308a3";
    static readonly (string Sub, string Setting, uint Value, string Label)[] Settings =
    {
        (SubProcessor, "0cc5b647-c1df-4637-891a-dec35c318583", 100, "코어 파킹 해제"),   // CPMINCORES
        (SubProcessor, "893dee8e-2bef-41e0-89c6-b55d0929964c", 100, "최소 클럭 100%"),  // PROCTHROTTLEMIN
        (SubUsb,       "48e6b7a6-50f5-4782-a5d4-53bb8f07e226", 0,   "USB 절전 해제"),    // USB selective suspend
    };

    static string ActiveScheme()
    {
        var (_, o) = Exec.Run("powercfg.exe", "/getactivescheme");
        var m = Regex.Match(o, @"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
        if (!m.Success) throw new InvalidOperationException("현재 전원 옵션을 읽지 못함");
        return m.Value;
    }

    static uint? ReadAc(string scheme, string sub, string setting)
    {
        var (_, o) = Exec.Run("powercfg.exe", "/qh", scheme, sub, setting);
        // "현재 AC 전원 설정 인덱스: 0x00000064" / "Current AC Power Setting Index: 0x00000064"
        var m = Regex.Match(o, @"AC[^\r\n]*?0x([0-9a-fA-F]{8})");
        return m.Success ? Convert.ToUInt32(m.Groups[1].Value, 16) : null;
    }

    static void WriteAc(string scheme, string sub, string setting, uint value) =>
        Exec.Run("powercfg.exe", "/setacvalueindex", scheme, sub, setting, value.ToString());

    protected override TweakResult ApplyCore(TweakContext ctx)
    {
        string scheme = ActiveScheme();
        var changed = new List<string>();
        foreach (var s in Settings)
        {
            var cur = ReadAc(scheme, s.Sub, s.Setting);
            if (cur == null || cur == s.Value) continue;
            var b = ctx.GetOrCreateBackup(Id);
            b["scheme"] = scheme;
            b.TryAdd(s.Setting, cur.Value.ToString());
            ctx.Save();
            WriteAc(scheme, s.Sub, s.Setting, s.Value);
            changed.Add(s.Label);
        }
        if (changed.Count == 0) return Result(TweakStatus.AlreadyOk, "이미 권장 상태");
        Exec.Run("powercfg.exe", "/setactive", scheme);
        return Result(TweakStatus.Applied, string.Join(", ", changed));
    }

    protected override TweakResult RestoreCore(TweakContext ctx)
    {
        var b = ctx.GetBackup(Id);
        if (b == null || !b.TryGetValue("scheme", out var scheme)) { ctx.RemoveBackup(Id); return Result(TweakStatus.Skipped, "바꾼 값 없음"); }
        int restored = 0;
        foreach (var s in Settings)
        {
            if (!b.TryGetValue(s.Setting, out var orig)) continue;
            if (ReadAc(scheme, s.Sub, s.Setting) != s.Value) continue;
            WriteAc(scheme, s.Sub, s.Setting, uint.Parse(orig));
            restored++;
        }
        if (restored > 0 && ActiveScheme().Equals(scheme, StringComparison.OrdinalIgnoreCase)) Exec.Run("powercfg.exe", "/setactive", scheme);
        ctx.RemoveBackup(Id);
        return restored > 0 ? Result(TweakStatus.Restored) : Result(TweakStatus.Kept, "사용자가 바꾼 값 유지");
    }
}

/// <summary>최대 절전 모드(빠른 시작 포함) 끄기. hiberfil.sys(메모리 크기만큼) 삭제. 즉시 반영.</summary>
public sealed class HibernateTweak : Tweak
{
    public override string Id => "hibernate";
    public override string Name => "최대 절전·빠른 시작 끄기";
    public override string Category => "시스템";
    public override string Description => "메모리 크기만큼 차지하는 hiberfil.sys를 지우고, 빠른 시작 때문에 드라이버 상태가 꼬이는 것을 막습니다.";

    static bool Enabled() =>
        Reg.Read(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled").Data == "1";

    protected override TweakResult ApplyCore(TweakContext ctx)
    {
        if (!Enabled()) return Result(TweakStatus.AlreadyOk, "이미 꺼져 있음");
        ctx.GetOrCreateBackup(Id)["on"] = "1";
        ctx.Save();
        var (code, o) = Exec.Run("powercfg.exe", "/hibernate", "off");
        if (code != 0) { ctx.RemoveBackup(Id); return Result(TweakStatus.Failed, o.Trim()); }
        return Result(TweakStatus.Applied, "디스크 공간 확보");
    }

    protected override TweakResult RestoreCore(TweakContext ctx)
    {
        if (ctx.GetBackup(Id) == null) return Result(TweakStatus.Skipped, "바꾼 값 없음");
        ctx.RemoveBackup(Id);
        if (Enabled()) return Result(TweakStatus.Kept);
        Exec.Run("powercfg.exe", "/hibernate", "on");
        return Result(TweakStatus.Restored);
    }
}

/// <summary>Discord 하드웨어 가속 끄기 (settings.json). Discord가 켜져 있으면 종료 후 반영.</summary>
public sealed class DiscordHwAccelTweak : Tweak
{
    public override string Id => "discord-hwaccel";
    public override string Name => "Discord 하드웨어 가속 끄기";
    public override string Category => "그래픽 & 게임";
    public override string Description => "게임과 함께 켜 둔 Discord가 그래픽카드를 나눠 쓰지 않게 합니다. 켜져 있으면 잠깐 껐다가 다시 켭니다.";

    static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "discord", "settings.json");
    const string Key = "enableHardwareAcceleration";

    static bool IsOff()
    {
        try { return File.Exists(FilePath) && JsonNode.Parse(File.ReadAllText(FilePath))?[Key]?.GetValueKind() == System.Text.Json.JsonValueKind.False; }
        catch { return false; }
    }

    protected override TweakResult ApplyCore(TweakContext ctx) =>
        File.Exists(FilePath) && !IsOff() ? AppControl.WithDiscordClosed(() => ApplyInner(ctx)) : ApplyInner(ctx);
    protected override TweakResult RestoreCore(TweakContext ctx) =>
        ctx.GetBackup(Id) != null && IsOff() ? AppControl.WithDiscordClosed(() => RestoreInner(ctx)) : RestoreInner(ctx);

    TweakResult ApplyInner(TweakContext ctx)
    {
        if (!File.Exists(FilePath)) return Result(TweakStatus.Skipped, "Discord 설치 안 됨");
        var root = JsonNode.Parse(File.ReadAllText(FilePath))?.AsObject() ?? new JsonObject();
        var cur = root[Key];
        if (cur != null && cur.GetValueKind() == System.Text.Json.JsonValueKind.False) return Result(TweakStatus.AlreadyOk, "이미 꺼져 있음");
        var b = ctx.GetOrCreateBackup(Id);
        b.TryAdd("value", cur?.ToJsonString() ?? "absent");
        ctx.Save();
        root[Key] = false;
        File.WriteAllText(FilePath, root.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        return Result(TweakStatus.Applied);
    }

    TweakResult RestoreInner(TweakContext ctx)
    {
        var b = ctx.GetBackup(Id);
        if (b == null || !File.Exists(FilePath)) { ctx.RemoveBackup(Id); return Result(TweakStatus.Skipped, "바꾼 값 없음"); }
        var root = JsonNode.Parse(File.ReadAllText(FilePath))?.AsObject() ?? new JsonObject();
        ctx.RemoveBackup(Id);
        if (root[Key] is not { } cur || cur.GetValueKind() != System.Text.Json.JsonValueKind.False) return Result(TweakStatus.Kept, "사용자가 바꾼 값 유지");
        if (b.GetValueOrDefault("value") is "absent" or null) root.Remove(Key); else root[Key] = JsonNode.Parse(b["value"]);
        File.WriteAllText(FilePath, root.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        return Result(TweakStatus.Restored);
    }
}

/// <summary>DNS 캐시 비우기 (일회성). 되돌릴 것 없음.</summary>
public sealed class DnsFlushTweak : Tweak
{
    public override string Id => "dns-flush";
    public override string Name => "DNS 캐시 비우기";
    public override string Category => "네트워크";
    public override string Description => "오래된 서버 주소가 남아 접속이 늦어지는 것을 막습니다. 켤 때마다 한 번 실행합니다.";

    protected override TweakResult ApplyCore(TweakContext ctx)
    {
        // 부팅하면 DNS 캐시는 비어 있으므로 시작 시 확인 때는 다시 실행하지 않는다
        if (ctx.Verify) return Result(TweakStatus.AlreadyOk, "부팅 시 비워짐");
        var (code, o) = Exec.Run("ipconfig.exe", "/flushdns");
        return code == 0 ? Result(TweakStatus.Applied, "캐시 비움") : Result(TweakStatus.Failed, o.Trim());
    }

    protected override TweakResult RestoreCore(TweakContext ctx) => Result(TweakStatus.Skipped, "되돌릴 것 없음");
}

/// <summary>키보드 반복 지연 최소·반복 속도 최대. 즉시 반영.</summary>
public sealed class KeyboardRepeatTweak : Tweak
{
    public override string Id => "keyboard-repeat";
    public override string Name => "키보드 반복 지연 최소화";
    public override string Category => "입력";
    public override string Description => "키를 누르고 있을 때 반복 입력이 바로, 가장 빠르게 들어가게 합니다.";

    const uint GetDelay = 0x0016, SetDelay = 0x0017, GetSpeed = 0x000A, SetSpeed = 0x000B;

    [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint a, uint p, ref uint v, uint f);
    [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint a, uint p, IntPtr v, uint f);

    static uint Get(uint action) { uint v = 0; if (!SystemParametersInfo(action, 0, ref v, 0)) throw new Win32Exception(Marshal.GetLastWin32Error()); return v; }
    static void Set(uint action, uint value)
    {
        if (!SystemParametersInfo(action, value, IntPtr.Zero, Native.SPIF_UPDATEINIFILE | Native.SPIF_SENDCHANGE))
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    protected override TweakResult ApplyCore(TweakContext ctx)
    {
        uint d = Get(GetDelay), s = Get(GetSpeed);
        if (d == 0 && s == 31) return Result(TweakStatus.AlreadyOk, "이미 최소 지연");
        var b = ctx.GetOrCreateBackup(Id);
        b.TryAdd("delay", d.ToString()); b.TryAdd("speed", s.ToString());
        ctx.Save();
        Set(SetDelay, 0); Set(SetSpeed, 31);
        return Result(TweakStatus.Applied);
    }

    protected override TweakResult RestoreCore(TweakContext ctx)
    {
        var b = ctx.GetBackup(Id);
        if (b == null) return Result(TweakStatus.Skipped, "바꾼 값 없음");
        ctx.RemoveBackup(Id);
        if (Get(GetDelay) != 0 || Get(GetSpeed) != 31) return Result(TweakStatus.Kept, "사용자가 바꾼 값 유지");
        Set(SetDelay, uint.Parse(b["delay"])); Set(SetSpeed, uint.Parse(b["speed"]));
        return Result(TweakStatus.Restored);
    }
}

/// <summary>Windows 시작 프로그램에서 Steam 빼기 (HKCU Run). 즉시 반영.</summary>
public sealed class SteamAutostartTweak : Tweak
{
    public override string Id => "steam-autostart";
    public override string Name => "Steam 자동 시작 끄기";
    public override string Category => "시스템";
    public override string Description => "부팅할 때 Steam이 같이 켜지며 업데이트·다운로드를 시작하지 않게 합니다. 게임할 때 직접 켜면 됩니다.";

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    protected override TweakResult ApplyCore(TweakContext ctx)
    {
        var cur = Reg.Read(RegistryHive.CurrentUser, RunKey, "Steam");
        if (!cur.Exists) return Result(TweakStatus.AlreadyOk, "자동 시작 안 함");
        var b = ctx.GetOrCreateBackup(Id);
        Reg.Put(b, "run", cur);
        ctx.Save();
        Reg.Delete(RegistryHive.CurrentUser, RunKey, "Steam");
        return Result(TweakStatus.Applied);
    }

    protected override TweakResult RestoreCore(TweakContext ctx)
    {
        var b = ctx.GetBackup(Id);
        if (b == null || Reg.Get(b, "run") is not { } orig) { ctx.RemoveBackup(Id); return Result(TweakStatus.Skipped, "바꾼 값 없음"); }
        ctx.RemoveBackup(Id);
        if (Reg.Read(RegistryHive.CurrentUser, RunKey, "Steam").Exists) return Result(TweakStatus.Kept);
        Reg.Restore(RegistryHive.CurrentUser, RunKey, "Steam", orig);
        return Result(TweakStatus.Restored);
    }
}

/// <summary>설정 파일을 바꾸려고 프로그램을 잠깐 끄고, 끝나면 일반 권한으로 다시 켠다.</summary>
internal static class AppControl
{
    static Process[] Procs(string name) => Process.GetProcessesByName(name);

    public static bool IsRunning(string name) { var p = Procs(name); foreach (var x in p) x.Dispose(); return p.Length > 0; }

    static bool WaitExit(string name, int ms)
    {
        var until = DateTime.Now.AddMilliseconds(ms);
        while (DateTime.Now < until) { if (!IsRunning(name)) return true; Thread.Sleep(300); }
        return !IsRunning(name);
    }

    static void KillAll(string name)
    {
        foreach (var p in Procs(name)) { try { p.Kill(true); p.WaitForExit(5000); } catch { } finally { p.Dispose(); } }
    }

    /// <summary>관리자 권한을 물려주지 않도록 탐색기를 통해 실행한다.</summary>
    public static void LaunchAsUser(string? exe)
    {
        if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) return;
        try { Process.Start(new ProcessStartInfo("explorer.exe", "\"" + exe + "\"") { UseShellExecute = false })?.Dispose(); } catch { }
    }

    public static string? SteamExe()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            var exe = (k?.GetValue("SteamExe") as string)?.Replace('/', '\\');
            if (exe != null && File.Exists(exe)) return exe;
            var dir = (k?.GetValue("SteamPath") as string)?.Replace('/', '\\');
            return dir != null ? Path.Combine(dir, "steam.exe") : null;
        }
        catch { return null; }
    }

    public static string? DiscordExe()
    {
        string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Discord");
        if (!Directory.Exists(root)) return null;
        return Directory.GetDirectories(root, "app-*").OrderByDescending(d => Version.TryParse(Path.GetFileName(d)[4..], out var v) ? v : new Version())
            .Select(d => Path.Combine(d, "Discord.exe")).FirstOrDefault(File.Exists);
    }

    public static T WithSteamClosed<T>(Func<T> work)
    {
        if (!IsRunning("steam")) return work();
        var exe = SteamExe();
        Store.Log("[Steam] 설정 반영을 위해 종료 후 다시 실행");
        if (exe != null) { try { Process.Start(new ProcessStartInfo(exe, "-shutdown") { UseShellExecute = false, CreateNoWindow = true })?.Dispose(); } catch { } }
        if (!WaitExit("steam", 25000)) KillAll("steam");
        Thread.Sleep(1000);
        try { return work(); }
        finally { LaunchAsUser(exe); }
    }

    public static T WithDiscordClosed<T>(Func<T> work)
    {
        if (!IsRunning("Discord")) return work();
        var exe = DiscordExe();
        Store.Log("[Discord] 설정 반영을 위해 종료 후 다시 실행");
        KillAll("Discord");
        WaitExit("Discord", 8000);
        Thread.Sleep(500);
        try { return work(); }
        finally { LaunchAsUser(exe); }
    }
}

/// <summary>메모리 압축 끄기 (재부팅 후 반영). SysMain 서비스가 꺼져 있으면 Windows가 바꾸게 두지 않는다.</summary>
public sealed class MemoryCompressionTweak : Tweak
{
    public override string Id => "memory-compression";
    public override string Name => "메모리 압축 끄기";
    public override string Category => "전원 & CPU";
    public override string Description => "메모리를 압축·해제하는 CPU 작업을 없앱니다. 메모리 16GB 이상에서만 권장합니다.";

    static bool? IsOn()
    {
        var r = Ps.Run("(Get-MMAgent).MemoryCompression", 30000);
        return r.Output.Contains("True") ? true : r.Output.Contains("False") ? false : null;
    }

    protected override TweakResult ApplyCore(TweakContext ctx)
    {
        var on = IsOn();
        if (on == null) return Result(TweakStatus.Failed, "메모리 설정을 읽지 못함 (SysMain 서비스가 꺼져 있으면 바꿀 수 없음)");
        if (on == false) return Result(TweakStatus.AlreadyOk, "이미 꺼져 있음");
        ctx.GetOrCreateBackup(Id)["on"] = "1";
        ctx.Save();
        var r = Ps.Run("Disable-MMAgent -MemoryCompression -ErrorAction Stop", 30000);
        if (!r.Ok) { ctx.RemoveBackup(Id); return Result(TweakStatus.Failed, r.Error.Split('\n')[0]); }
        return Result(TweakStatus.Applied, "재부팅 후 반영");
    }

    protected override TweakResult RestoreCore(TweakContext ctx)
    {
        if (ctx.GetBackup(Id) == null) return Result(TweakStatus.Skipped, "바꾼 값 없음");
        var r = Ps.Run("Enable-MMAgent -MemoryCompression -ErrorAction Stop", 30000);
        if (!r.Ok) return Result(TweakStatus.Failed, r.Error.Split('\n')[0]);
        ctx.RemoveBackup(Id);
        return Result(TweakStatus.Restored, "재부팅 후 반영");
    }
}

internal static class GpuMsi
{
    /// <summary>NVIDIA·AMD 그래픽카드의 MSI(메시지 신호 인터럽트) 설정 위치.</summary>
    public static RegTarget[] Targets()
    {
        var list = new List<RegTarget>();
        try
        {
            using var pci = Reg.Base(RegistryHive.LocalMachine).OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\PCI");
            if (pci == null) return Array.Empty<RegTarget>();
            foreach (var dev in pci.GetSubKeyNames().Where(n => n.StartsWith("VEN_10DE") || n.StartsWith("VEN_1002")))
            {
                using var dk = pci.OpenSubKey(dev);
                if (dk == null) continue;
                foreach (var inst in dk.GetSubKeyNames())
                {
                    using var ik = dk.OpenSubKey(inst);
                    if (!string.Equals(ik?.GetValue("ClassGUID") as string, "{4d36e968-e325-11ce-bfc1-08002be10318}", StringComparison.OrdinalIgnoreCase)) continue;
                    list.Add(RegTarget.Dword(RegistryHive.LocalMachine,
                        $@"SYSTEM\CurrentControlSet\Enum\PCI\{dev}\{inst}\Device Parameters\Interrupt Management\MessageSignaledInterruptProperties", "MSISupported", 1));
                }
            }
        }
        catch { }
        return list.ToArray();
    }
}
