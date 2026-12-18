using BGBoost.Core;
using Microsoft.Win32;

namespace BGBoost.Tweaks;

public sealed record RegTarget(RegistryHive Hive, string Path, string Name, RegistryValueKind Kind, string Value)
{
    public static RegTarget Dword(RegistryHive hive, string path, string name, uint value) =>
        new(hive, path, name, RegistryValueKind.DWord, value.ToString());

    public bool Matches(RegSnapshot s) =>
        s.Exists && s.Data == Value && (s.Kind == Kind || (Kind == RegistryValueKind.DWord && s.Kind == RegistryValueKind.DWord));
}

/// <summary>레지스트리 값 여러 개를 바꾸는 항목. 값마다 원래 상태를 백업하고, 하나가 실패해도 나머지는 계속한다.</summary>
public sealed class RegistryTweak : Tweak
{
    readonly RegTarget[] _targets;

    public RegistryTweak(string id, string name, string category, string description, params RegTarget[] targets)
    {
        Id = id; Name = name; Category = category; Description = description; _targets = targets;
    }

    public override string Id { get; }
    public override string Name { get; }
    public override string Category { get; }
    public override string Description { get; }

    protected override TweakResult ApplyCore(TweakContext ctx)
    {
        int changed = 0, ok = 0;
        var fails = new List<string>();
        for (int i = 0; i < _targets.Length; i++)
        {
            var t = _targets[i];
            try
            {
                var cur = Reg.Read(t.Hive, t.Path, t.Name);
                if (t.Matches(cur)) { ok++; continue; }
                var b = ctx.GetOrCreateBackup(Id);
                if (Reg.Get(b, $"v{i}") == null) { Reg.Put(b, $"v{i}", cur); ctx.Save(); }
                Reg.Write(t.Hive, t.Path, t.Name, t.Kind, t.Value);
                changed++;
            }
            catch (Exception ex)
            {
                fails.Add(t.Name);
                Store.Log($"[적용 실패] {Id} {t.Hive}\\{t.Path}\\{t.Name}: {ex.GetType().Name}: {ex.Message}");
            }
        }
        if (ctx.GetBackup(Id) is { Count: 0 }) ctx.RemoveBackup(Id);

        if (fails.Count == _targets.Length) return Result(TweakStatus.Failed, "Windows가 변경을 허용하지 않음");
        string partial = fails.Count > 0 ? $" (일부 건너뜀: {string.Join(", ", fails)})" : "";
        return changed > 0 ? Result(TweakStatus.Applied, partial.Trim()) : Result(TweakStatus.AlreadyOk, ("이미 권장 상태" + partial));
    }

    protected override TweakResult RestoreCore(TweakContext ctx)
    {
        var b = ctx.GetBackup(Id);
        if (b == null) return Result(TweakStatus.Skipped, "바꾼 값 없음");
        int restored = 0, kept = 0;
        for (int i = 0; i < _targets.Length; i++)
        {
            var orig = Reg.Get(b, $"v{i}");
            if (orig == null) continue;
            var t = _targets[i];
            try
            {
                var cur = Reg.Read(t.Hive, t.Path, t.Name);
                if (t.Matches(cur)) { Reg.Restore(t.Hive, t.Path, t.Name, orig); restored++; }
                else kept++;
            }
            catch (Exception ex)
            {
                Store.Log($"[복원 실패] {Id} {t.Name}: {ex.Message}");
                return Result(TweakStatus.Failed, ex.Message); // 백업은 남겨 두고 다음에 다시 시도
            }
        }
        ctx.RemoveBackup(Id);
        return restored > 0 ? Result(TweakStatus.Restored) : Result(TweakStatus.Kept, kept > 0 ? "사용자가 바꾼 값 유지" : "");
    }
}
