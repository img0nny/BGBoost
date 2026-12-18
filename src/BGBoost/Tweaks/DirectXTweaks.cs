using BGBoost.Core;
using Microsoft.Win32;

namespace BGBoost.Tweaks;

/// <summary>Windows 그래픽 설정에서 배그를 '고성능 GPU'로 지정. 다음 게임 실행부터 반영.</summary>
public sealed class GpuPreferenceTweak : Tweak
{
    public override string Id => "gpu-preference";
    public override string Name => "배그를 고성능 그래픽카드로 실행";
    public override string Category => "그래픽 & 게임";
    public override string Description => "내장 그래픽이 있는 PC나 노트북에서 배그가 느린 GPU로 실행되는 것을 막습니다.";

    const string KeyPath = @"Software\Microsoft\DirectX\UserGpuPreferences";
    const string Wanted = "GpuPreference=2;";

    protected override TweakResult ApplyCore(TweakContext ctx)
    {
        string? exe = Pubg.FindExe();
        if (exe == null) return Result(TweakStatus.Skipped, "배그 설치 위치를 찾지 못함 (Steam 버전만 자동 인식)");
        var cur = Reg.Read(RegistryHive.CurrentUser, KeyPath, exe);
        if (cur.Exists && cur.Data.Contains("GpuPreference=2;")) return Result(TweakStatus.AlreadyOk, "이미 고성능 GPU");
        var b = ctx.GetOrCreateBackup(Id);
        b["exe"] = exe;
        Reg.Put(b, "v", cur);
        ctx.Save();
        Reg.Write(RegistryHive.CurrentUser, KeyPath, exe, RegistryValueKind.String, Wanted);
        return Result(TweakStatus.Applied, "다음 게임 실행부터 반영");
    }

    protected override TweakResult RestoreCore(TweakContext ctx)
    {
        var b = ctx.GetBackup(Id);
        if (b == null || !b.TryGetValue("exe", out var exe) || Reg.Get(b, "v") is not { } orig)
        { ctx.RemoveBackup(Id); return Result(TweakStatus.Skipped, "바꾼 값 없음"); }
        var cur = Reg.Read(RegistryHive.CurrentUser, KeyPath, exe);
        ctx.RemoveBackup(Id);
        if (cur.Exists && cur.Data == Wanted) { Reg.Restore(RegistryHive.CurrentUser, KeyPath, exe, orig); return Result(TweakStatus.Restored); }
        return Result(TweakStatus.Kept, "사용자가 바꾼 값 유지");
    }
}

/// <summary>Windows 11 '창 모드 게임 최적화'(테두리 없는 창에서 지연 감소). 다음 게임 실행부터 반영.</summary>
public sealed class WindowedOptimizationTweak : Tweak
{
    public override string Id => "windowed-optimization";
    public override string Name => "창 모드 게임 최적화";
    public override string Category => "그래픽 & 게임";
    public override string Description => "테두리 없는 창 모드에서 전체 화면 수준으로 입력 지연을 줄입니다 (Windows 11).";

    const string KeyPath = @"Software\Microsoft\DirectX\UserGpuPreferences";
    const string ValueName = "DirectXUserGlobalSettings";
    const string Setting = "SwapEffectUpgradeEnable";

    static Dictionary<string, string> Parse(string s) =>
        s.Split(';', StringSplitOptions.RemoveEmptyEntries)
         .Select(p => p.Split('=', 2))
         .Where(p => p.Length == 2)
         .GroupBy(p => p[0].Trim()).ToDictionary(g => g.Key, g => g.Last()[1].Trim());

    static string Join(Dictionary<string, string> d) => string.Concat(d.Select(kv => $"{kv.Key}={kv.Value};"));

    protected override TweakResult ApplyCore(TweakContext ctx)
    {
        if (Environment.OSVersion.Version.Build < 22000) return Result(TweakStatus.Skipped, "Windows 11 전용");
        var cur = Reg.Read(RegistryHive.CurrentUser, KeyPath, ValueName);
        var d = Parse(cur.Exists ? cur.Data : "");
        if (d.TryGetValue(Setting, out var v) && v == "1") return Result(TweakStatus.AlreadyOk, "이미 켜져 있음");
        var b = ctx.GetOrCreateBackup(Id);
        b["had"] = d.ContainsKey(Setting) ? "1" : "0";
        b["old"] = d.GetValueOrDefault(Setting, "");
        ctx.Save();
        d[Setting] = "1";
        Reg.Write(RegistryHive.CurrentUser, KeyPath, ValueName, RegistryValueKind.String, Join(d));
        return Result(TweakStatus.Applied, "다음 게임 실행부터 반영");
    }

    protected override TweakResult RestoreCore(TweakContext ctx)
    {
        var b = ctx.GetBackup(Id);
        if (b == null) return Result(TweakStatus.Skipped, "바꾼 값 없음");
        var cur = Reg.Read(RegistryHive.CurrentUser, KeyPath, ValueName);
        var d = Parse(cur.Exists ? cur.Data : "");
        ctx.RemoveBackup(Id);
        if (!d.TryGetValue(Setting, out var v) || v != "1") return Result(TweakStatus.Kept, "사용자가 바꾼 값 유지");
        if (b.GetValueOrDefault("had") == "1") d[Setting] = b.GetValueOrDefault("old", "0"); else d.Remove(Setting);
        if (d.Count == 0) Reg.Delete(RegistryHive.CurrentUser, KeyPath, ValueName);
        else Reg.Write(RegistryHive.CurrentUser, KeyPath, ValueName, RegistryValueKind.String, Join(d));
        return Result(TweakStatus.Restored);
    }
}
