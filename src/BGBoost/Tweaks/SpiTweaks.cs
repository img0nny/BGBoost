using System.ComponentModel;
using System.Runtime.InteropServices;
using BGBoost.Core;

namespace BGBoost.Tweaks;

/// <summary>고정 키·토글 키·필터 키의 단축키(Shift 5번, NumLock 5초, 오른쪽 Shift 8초) 팝업 끄기. 즉시 반영.</summary>
public sealed class AccessibilityHotkeysTweak : Tweak
{
    public override string Id => "accessibility-hotkeys";
    public override string Name => "고정·토글·필터 키 단축키 끄기";
    public override string Category => "입력";
    public override string Description => "게임 중 Shift 연타나 키 누름으로 뜨는 접근성 팝업을 막습니다.";

    const uint Persist = Native.SPIF_UPDATEINIFILE | Native.SPIF_SENDCHANGE;

    static uint GetSticky() { var s = new Native.FLAGSTRUCT { cbSize = 8 }; Check(Native.SystemParametersInfo(Native.SPI_GETSTICKYKEYS, 8, ref s, 0)); return s.dwFlags; }
    static void SetSticky(uint f) { var s = new Native.FLAGSTRUCT { cbSize = 8, dwFlags = f }; Check(Native.SystemParametersInfo(Native.SPI_SETSTICKYKEYS, 8, ref s, Persist)); }
    static uint GetToggle() { var s = new Native.FLAGSTRUCT { cbSize = 8 }; Check(Native.SystemParametersInfo(Native.SPI_GETTOGGLEKEYS, 8, ref s, 0)); return s.dwFlags; }
    static void SetToggle(uint f) { var s = new Native.FLAGSTRUCT { cbSize = 8, dwFlags = f }; Check(Native.SystemParametersInfo(Native.SPI_SETTOGGLEKEYS, 8, ref s, Persist)); }
    static Native.FILTERKEYS GetFilter()
    {
        var s = new Native.FILTERKEYS { cbSize = (uint)Marshal.SizeOf<Native.FILTERKEYS>() };
        Check(Native.SystemParametersInfo(Native.SPI_GETFILTERKEYS, s.cbSize, ref s, 0));
        return s;
    }
    static void SetFilterFlags(uint f)
    {
        var s = GetFilter(); s.dwFlags = f;
        Check(Native.SystemParametersInfo(Native.SPI_SETFILTERKEYS, s.cbSize, ref s, Persist));
    }
    static void Check(bool ok) { if (!ok) throw new Win32Exception(Marshal.GetLastWin32Error()); }

    record Item(string Key, Func<uint> Get, Action<uint> Set);
    static readonly Item[] Items =
    {
        new("sticky", GetSticky, SetSticky),
        new("toggle", GetToggle, SetToggle),
        new("filter", () => GetFilter().dwFlags, SetFilterFlags),
    };

    protected override TweakResult ApplyCore(TweakContext ctx)
    {
        int changed = 0;
        foreach (var it in Items)
        {
            uint cur = it.Get();
            if ((cur & Native.HOTKEYACTIVE) == 0) continue;
            var b = ctx.GetOrCreateBackup(Id);
            b.TryAdd(it.Key, cur.ToString());
            ctx.Save();
            it.Set(cur & ~Native.HOTKEYACTIVE);
            changed++;
        }
        return changed > 0 ? Result(TweakStatus.Applied) : Result(TweakStatus.AlreadyOk, "이미 꺼져 있음");
    }

    protected override TweakResult RestoreCore(TweakContext ctx)
    {
        var b = ctx.GetBackup(Id);
        if (b == null) return Result(TweakStatus.Skipped, "바꾼 값 없음");
        int restored = 0;
        foreach (var it in Items)
        {
            if (!b.TryGetValue(it.Key, out var s) || !uint.TryParse(s, out var orig)) continue;
            uint cur = it.Get();
            if ((cur & Native.HOTKEYACTIVE) == 0) { it.Set(cur | (orig & Native.HOTKEYACTIVE)); restored++; }
        }
        ctx.RemoveBackup(Id);
        return restored > 0 ? Result(TweakStatus.Restored) : Result(TweakStatus.Kept);
    }
}

/// <summary>마우스 "포인터 정확도 향상"(가속) 끄기. 즉시 반영.</summary>
public sealed class MouseAccelerationTweak : Tweak
{
    public override string Id => "mouse-acceleration";
    public override string Name => "마우스 가속 끄기";
    public override string Category => "입력";
    public override string Description => "'포인터 정확도 향상'을 꺼서 같은 거리만큼 움직이면 항상 같은 만큼 돌아가게 합니다.";

    static int[] Get()
    {
        var v = new int[3];
        if (!Native.SystemParametersInfo(Native.SPI_GETMOUSE, 0, v, 0)) throw new Win32Exception(Marshal.GetLastWin32Error());
        return v;
    }
    static void Set(int[] v)
    {
        if (!Native.SystemParametersInfo(Native.SPI_SETMOUSE, 0, v, Native.SPIF_UPDATEINIFILE | Native.SPIF_SENDCHANGE))
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    protected override TweakResult ApplyCore(TweakContext ctx)
    {
        var cur = Get();
        if (cur[2] == 0) return Result(TweakStatus.AlreadyOk, "이미 꺼져 있음");
        var b = ctx.GetOrCreateBackup(Id);
        b.TryAdd("mouse", string.Join(",", cur));
        ctx.Save();
        Set(new[] { 0, 0, 0 });
        return Result(TweakStatus.Applied);
    }

    protected override TweakResult RestoreCore(TweakContext ctx)
    {
        var b = ctx.GetBackup(Id);
        if (b == null || !b.TryGetValue("mouse", out var s)) { ctx.RemoveBackup(Id); return Result(TweakStatus.Skipped, "바꾼 값 없음"); }
        var cur = Get();
        ctx.RemoveBackup(Id);
        if (cur[2] != 0) return Result(TweakStatus.Kept, "사용자가 바꾼 값 유지");
        Set(s.Split(',').Select(int.Parse).ToArray());
        return Result(TweakStatus.Restored);
    }
}
