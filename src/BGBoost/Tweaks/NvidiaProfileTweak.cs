using BGBoost.Core;

namespace BGBoost.Tweaks;

/// <summary>
/// NVIDIA 제어판 → 3D 설정 관리 → 프로그램 설정(배그)에 사용자가 직접 정해 둔 값.
/// 드라이버 업데이트·재설치로 초기화돼도 BOOST ON 때 이 값으로 다시 맞춘다. 다음 게임 실행부터 반영.
/// </summary>
public sealed class NvidiaProfileTweak : Tweak
{
    public override string Id => "nvidia-profile";
    public override string Name => "NVIDIA 배그 프로그램 설정";
    public override string Category => "그래픽 & 게임";
    public override string Description => "NVIDIA 제어판의 배그 프로그램 설정을 사용자가 직접 정한 값으로 맞춥니다 (드라이버 업데이트로 초기화돼도 복구).";

    // 2026-12-13 이 PC의 TslGame.exe 프로필에서 읽은 사용자 지정값 (설정 ID → 값)
    static readonly (uint Id, uint Value, string Label)[] Settings =
    {
        (0x1057EB71, 0x1,        "전원 관리 모드"),
        (0x00CE2691, 0x14,       "텍스처 필터링 - 품질"),
        (0x007BA09E, 0x0,        "최대 사전 렌더링 프레임"),
        (0x00A879CF, 0x08416747, "수직 동기화"),
        (0x005A375C, 0x96861077, "수직 동기화 테어 컨트롤"),
        (0x0064B541, 0x1,        "선호 주사율"),
        (0x20C1221E, 0x2,        "스레드 최적화"),
        (0x20FDD1F9, 0x0,        "트리플 버퍼링"),
        (0x10835002, 0x0,        "최대 프레임 속도"),
        (0x1094F1F7, 0x1,        "VRR 요청 상태"),
        (0x10A879CF, 0x0,        "G-SYNC"),
        (0x1194F158, 0x1,        "G-SYNC 전역 사용"),
        (0x0019BB68, 0x0,        "텍스처 필터링 - 음수 LOD 바이어스"),
        (0x002ECAF2, 0x0,        "텍스처 필터링 - 삼선형 최적화"),
        (0x0084CD70, 0x0,        "텍스처 필터링 - 이방성 필터 최적화"),
        (0x00E73211, 0x1,        "텍스처 필터링 - 이방성 샘플 최적화"),
        (0x101E61A9, 0x1,        "이방성 필터링 값"),
        (0x10D2BB16, 0x1,        "이방성 필터링 모드"),
        (0x0098C1AC, 0x0,        "MFAA"),
        (0x1074C972, 0x0,        "FXAA"),
        (0x107D639D, 0x0,        "안티앨리어싱 - 감마 보정"),
        (0x107EFC5B, 0x1,        "안티앨리어싱 - 모드"),
        (0x10D773D2, 0x0,        "안티앨리어싱 - 설정"),
        (0x10D48A85, 0x0,        "안티앨리어싱 - 투명도"),
        (0x10111133, 0x1,        "VR 사전 렌더링 프레임"),
        (0x101AE763, 0x0,        "부드러운 AFR"),
        (0x2072C5A3, 0x2,        "OpenGL GDI 호환성"),
        (0x20D690F8, 0x2,        "Vulkan/OpenGL 표시 방법"),
    };
    protected override TweakResult ApplyCore(TweakContext ctx)
    {
        if (!NvApi.Available) return Result(TweakStatus.Skipped, "NVIDIA 그래픽카드 아님");
        using var nv = new NvApi();
        var prof = nv.FindProfileForExe("TslGame.exe");
        if (prof == IntPtr.Zero) return Result(TweakStatus.Skipped, "드라이버에 배그 프로필 없음 (드라이버 업데이트 필요)");

        var b = ctx.GetOrCreateBackup(Id);
        var changed = new List<string>();
        foreach (var s in Settings)
        {
            var (user, eff) = nv.GetDword(prof, s.Id);
            if (eff == s.Value) continue;
            b.TryAdd($"0x{s.Id:X8}", user?.ToString() ?? "none");
            nv.SetDword(prof, s.Id, s.Value);
            changed.Add(s.Label);
        }
        if (changed.Count == 0)
        {
            if (b.Count == 0) ctx.RemoveBackup(Id);
            return Result(TweakStatus.AlreadyOk, $"사용자 설정 {Settings.Length}개 모두 유지 중");
        }
        ctx.Save();
        nv.Save();
        return Result(TweakStatus.Applied, (changed.Count <= 3 ? string.Join(", ", changed) : $"{changed.Count}개 항목") + " 사용자 값으로 복구 · 다음 게임 실행부터");
    }

    protected override TweakResult RestoreCore(TweakContext ctx)
    {
        var b = ctx.GetBackup(Id);
        if (b == null) return Result(TweakStatus.Skipped, "바꾼 값 없음");
        if (!NvApi.Available) return Result(TweakStatus.Failed, "NVIDIA 드라이버를 찾지 못함");
        using var nv = new NvApi();
        var prof = nv.FindProfileForExe("TslGame.exe");
        if (prof == IntPtr.Zero) { ctx.RemoveBackup(Id); return Result(TweakStatus.Skipped, "배그 프로필 없음"); }

        int restored = 0;
        foreach (var s in Settings)
        {
            if (!b.TryGetValue($"0x{s.Id:X8}", out var orig)) continue;
            var (_, eff) = nv.GetDword(prof, s.Id);
            if (eff != s.Value) continue; // 사용자가 바꾼 값 유지
            if (orig == "none") nv.DeleteSetting(prof, s.Id); else nv.SetDword(prof, s.Id, uint.Parse(orig));
            restored++;
        }
        if (restored > 0) nv.Save();
        ctx.RemoveBackup(Id);
        return restored > 0 ? Result(TweakStatus.Restored) : Result(TweakStatus.Kept, "사용자가 바꾼 값 유지");
    }
}
