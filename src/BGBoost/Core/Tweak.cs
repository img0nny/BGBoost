namespace BGBoost.Core;

public enum TweakStatus
{
    Applied,     // 이번에 적용함
    AlreadyOk,   // 이미 권장 상태라 바꾸지 않음
    Restored,    // 원래 값으로 되돌림
    Kept,        // 사용자가 나중에 바꾼 값이라 되돌리지 않음
    Skipped,     // 이 PC에는 해당 없음
    Pending,     // 게임 종료 후 반영
    Failed,      // 실패 (다른 항목은 계속 진행)
}

public sealed record TweakResult(string Id, string Name, TweakStatus Status, string Detail);

/// <summary>항목 위험도. Safe=부작용 거의 없음, Caution=사용 방식에 따라 불편할 수 있음.</summary>
public enum Risk { Safe, Caution }

/// <summary>최적화 항목 하나. 실패해도 예외를 밖으로 던지지 않고 결과로 돌려준다.</summary>
public abstract class Tweak
{
    public abstract string Id { get; }
    public abstract string Name { get; }
    public abstract string Category { get; }
    public abstract string Description { get; }

    /// <summary>위험도 (화면에 '안전'/'주의'로 표시).</summary>
    public Risk Risk { get; init; } = Risk.Safe;
    /// <summary>처음 실행할 때 켜 둘지 (권장 항목).</summary>
    public bool Recommended { get; init; } = true;
    /// <summary>재부팅해야 반영되는 항목.</summary>
    public bool NeedsReboot { get; init; }
    /// <summary>목록 아이콘 (Segoe Fluent Icons 글리프).</summary>
    public string Icon { get; init; } = "\uE945";

    protected abstract TweakResult ApplyCore(TweakContext ctx);
    protected abstract TweakResult RestoreCore(TweakContext ctx);

    /// <summary>지금 바꾸면 안 되는 이유(예: 게임 실행 중). null이면 바로 진행.</summary>
    public virtual string? BlockReason() => null;

    /// <summary>셀프 테스트용: 게임·Steam 실행 여부와 관계없이 진행.</summary>
    public static bool IgnoreBlocks { get; set; }

    public TweakResult Apply(TweakContext ctx)
    {
        try
        {
            if (!IgnoreBlocks && BlockReason() is { } why)
            {
                ctx.State.PendingTweaks[Id] = "apply";
                return Result(TweakStatus.Pending, why);
            }
            ctx.State.PendingTweaks.Remove(Id);
            return NoteReboot(ctx, ApplyCore(ctx));
        }
        catch (Exception ex)
        {
            Store.Log($"[적용 실패] {Id}: {ex.GetType().Name}: {ex.Message}");
            return Result(TweakStatus.Failed, ex.Message);
        }
    }

    public TweakResult Restore(TweakContext ctx)
    {
        try
        {
            if (ctx.State.PendingTweaks.TryGetValue(Id, out var p) && p == "apply")
            {
                // 아직 적용 전이었으면 되돌릴 것도 없다
                ctx.State.PendingTweaks.Remove(Id);
                if (ctx.GetBackup(Id) == null) return Result(TweakStatus.Skipped, "적용 전이라 되돌릴 것 없음");
            }
            if (ctx.GetBackup(Id) != null && !IgnoreBlocks && BlockReason() is { } why)
            {
                ctx.State.PendingTweaks[Id] = "restore";
                return Result(TweakStatus.Pending, why);
            }
            ctx.State.PendingTweaks.Remove(Id);
            return NoteReboot(ctx, RestoreCore(ctx));
        }
        catch (Exception ex)
        {
            Store.Log($"[복원 실패] {Id}: {ex.GetType().Name}: {ex.Message}");
            return Result(TweakStatus.Failed, ex.Message);
        }
    }

    TweakResult NoteReboot(TweakContext ctx, TweakResult r)
    {
        if (NeedsReboot && r.Status is TweakStatus.Applied or TweakStatus.Restored)
        {
            if (!ctx.State.RebootItems.Contains(Id)) ctx.State.RebootItems.Add(Id);
            ctx.State.RebootPendingSince = DateTime.Now;
        }
        return r;
    }

    protected TweakResult Result(TweakStatus status, string detail = "") => new(Id, Name, status, detail);
}

public sealed class TweakContext
{
    public TweakContext(AppState state) { State = state; }
    public AppState State { get; }
    public bool PubgRunning { get; init; }
    /// <summary>시작할 때 상태만 확인하는 중 (이미 맞춰진 항목은 건드리지 않는다).</summary>
    public bool Verify { get; init; }

    public Dictionary<string, string>? GetBackup(string id) =>
        State.Backups.TryGetValue(id, out var b) ? b : null;

    public Dictionary<string, string> GetOrCreateBackup(string id)
    {
        if (!State.Backups.TryGetValue(id, out var b))
        {
            b = new Dictionary<string, string>();
            State.Backups[id] = b;
        }
        return b;
    }

    public void RemoveBackup(string id) => State.Backups.Remove(id);

    /// <summary>값을 바꾼 직후 바로 저장해서, 도중에 꺼져도 복원 정보가 남게 한다.</summary>
    public void Save() => Store.Save(State);
}
