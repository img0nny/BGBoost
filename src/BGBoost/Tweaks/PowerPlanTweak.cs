using System.Diagnostics;
using System.Text.RegularExpressions;
using BGBoost.Core;

namespace BGBoost.Tweaks;

/// <summary>전원 관리 옵션을 '고성능'으로. 즉시 반영, OFF 시 이전 옵션으로 복원.</summary>
public sealed class PowerPlanTweak : Tweak
{
    public override string Id => "power-plan";
    public override string Name => "전원 옵션 고성능";
    public override string Category => "전원 & CPU";
    public override string Description => "CPU가 절전 상태로 내려가 순간 프레임이 떨어지는 것을 줄입니다.";

    const string HighPerformance = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
    static readonly Regex GuidRx = new(@"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");

    static string PowerCfg(string args)
    {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "powercfg.exe"), args)
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        using var p = Process.Start(psi)!;
        string o = p.StandardOutput.ReadToEnd();
        p.WaitForExit(15000);
        if (p.ExitCode != 0) throw new InvalidOperationException("powercfg " + args + " 실패");
        return o;
    }

    static string Active() => GuidRx.Match(PowerCfg("/getactivescheme")).Value.ToLowerInvariant();
    static bool Exists(string guid) => PowerCfg("/list").Contains(guid, StringComparison.OrdinalIgnoreCase);

    protected override TweakResult ApplyCore(TweakContext ctx)
    {
        string active = Active();
        var b = ctx.GetBackup(Id);
        string? ours = b?.GetValueOrDefault("applied");
        if (active == HighPerformance || (ours != null && active == ours)) return Result(TweakStatus.AlreadyOk, "이미 고성능");

        string target = HighPerformance;
        bool created = false;
        if (!Exists(HighPerformance))
        {
            // 최신 PC는 고성능 옵션이 숨겨져 있어 복제해서 만든다
            target = GuidRx.Match(PowerCfg("/duplicatescheme " + HighPerformance)).Value.ToLowerInvariant();
            if (string.IsNullOrEmpty(target)) throw new InvalidOperationException("고성능 전원 옵션을 만들지 못함");
            created = true;
        }

        b = ctx.GetOrCreateBackup(Id);
        b["previous"] = active;
        b["applied"] = target;
        if (created) b["created"] = target;
        ctx.Save();
        PowerCfg("/setactive " + target);
        return Result(TweakStatus.Applied);
    }

    protected override TweakResult RestoreCore(TweakContext ctx)
    {
        var b = ctx.GetBackup(Id);
        if (b == null) return Result(TweakStatus.Skipped, "바꾼 값 없음");
        string active = Active();
        string applied = b.GetValueOrDefault("applied", "");
        string previous = b.GetValueOrDefault("previous", "");
        TweakResult r;
        if (active == applied && previous.Length > 0 && Exists(previous))
        {
            PowerCfg("/setactive " + previous);
            r = Result(TweakStatus.Restored);
        }
        else r = Result(TweakStatus.Kept, "사용자가 바꾼 전원 옵션 유지");

        if (b.TryGetValue("created", out var created) && Active() != created)
            try { PowerCfg("/delete " + created); } catch { }
        ctx.RemoveBackup(Id);
        return r;
    }
}
