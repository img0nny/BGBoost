using System.Text;
using System.Text.RegularExpressions;

namespace BGBoost.Checks;

/// <summary>메인보드 제조사·메모리 모델명에 맞춘 XMP/EXPO 설정 안내.</summary>
public static class MemoryGuide
{
    /// <summary>메모리 모델명에서 정격 속도 추정 (못 찾으면 null).</summary>
    public static int? RatedSpeed(string part)
    {
        part = part.Trim().ToUpperInvariant();
        var patterns = new[]
        {
            @"^F[45]-(\d{4})",              // G.Skill  F4-3200C16-8GVKB
            @"^KD4\w+-(\d{2})A",            // KLEVV   KD48GU880-32A160X
            @"^KF[45](\d{2})C",             // Kingston FURY KF432C16BB/8
            @"^HX[45](\d{2})C",             // HyperX  HX432C16FB3/8
            @"^CM\w+?[A-Z](\d{4})C\d",      // Corsair CMK16GX4M2B3200C16
            @"^TL?[A-Z]*\w*?(\d{4})HC",     // TeamGroup TLZGD416G3200HC16F
            @"^BL\w*?(\d{4})C",             // Crucial Ballistix BL8G32C16U4B
            @"^CT\w*?(\d{4})",              // Crucial CT8G4DFRA32A → 아래 폴백
        };
        foreach (var p in patterns)
        {
            var m = Regex.Match(part, p);
            if (!m.Success) continue;
            int v = int.Parse(m.Groups[1].Value);
            if (v < 100) v *= 100;
            if (v is >= 2133 and <= 8000) return v;
        }
        // 폴백: 모델명 안의 2400~8000 사이 4자리 숫자
        foreach (Match m in Regex.Matches(part, @"(?<!\d)(\d{4})(?!\d)"))
        {
            int v = int.Parse(m.Value);
            if (v is >= 2400 and <= 8000 && v % 100 == 0) return v;
        }
        return null;
    }

    public static string Build(string boardMaker, string boardModel, string memType, int current, int? rated, int sticks, bool amdCpu)
    {
        string maker = boardMaker.ToUpperInvariant();
        string profile = memType == "DDR5" ? (amdCpu ? "EXPO" : "XMP") : (amdCpu ? "XMP(AMD 보드에서는 A-XMP·DOCP 등으로 표시)" : "XMP");
        var sb = new StringBuilder();

        sb.AppendLine($"■ 현재 상태");
        sb.AppendLine($"  메모리: {memType} × {sticks}개, {current}MT/s로 동작 중");
        sb.AppendLine(rated is { } r
            ? $"  모델명 기준 정격 속도: {r}MT/s → {r - current}MT/s 손해 보는 중"
            : "  정격 속도: 메모리 스티커나 구매 내역에서 확인 (예: 3200, 3600)");
        sb.AppendLine($"  메인보드: {boardMaker} {boardModel}");
        sb.AppendLine();
        sb.AppendLine("■ 설정 방법");
        sb.AppendLine("  1. PC를 재시작하고, 화면이 켜지자마자 BIOS 키를 여러 번 누릅니다.");

        if (maker.Contains("MICRO-STAR") || maker.Contains("MSI"))
        {
            sb.AppendLine("     → MSI: Delete 키");
            sb.AppendLine($"  2. EZ Mode 화면 왼쪽 위의 '{(amdCpu ? "A-XMP" : "XMP")}' 버튼을 눌러 'Profile 1'로 켭니다.");
            sb.AppendLine("     (Advanced 모드라면 F7 → OC 메뉴 → 'A-XMP' 또는 'Extreme Memory Profile(XMP)' → Profile 1)");
        }
        else if (maker.Contains("ASUS"))
        {
            sb.AppendLine("     → ASUS: Delete 또는 F2 키");
            sb.AppendLine($"  2. EZ Mode의 '{(amdCpu ? (memType == "DDR5" ? "EXPO" : "D.O.C.P") : "XMP")}'을 'Profile 1'(또는 Enabled)로 바꿉니다.");
            sb.AppendLine("     (Advanced 모드라면 F7 → Ai Tweaker → Ai Overclock Tuner → D.O.C.P / EXPO / XMP I)");
        }
        else if (maker.Contains("GIGABYTE"))
        {
            sb.AppendLine("     → GIGABYTE: Delete 키");
            sb.AppendLine($"  2. Tweaker 메뉴 → 'Extreme Memory Profile (X.M.P.)'{(memType == "DDR5" && amdCpu ? " 또는 'EXPO'" : "")}을 'Profile1'로 바꿉니다.");
        }
        else if (maker.Contains("ASROCK"))
        {
            sb.AppendLine("     → ASRock: F2 또는 Delete 키");
            sb.AppendLine("  2. OC Tweaker → DRAM Configuration → 'DRAM Profile Setting'(또는 Load XMP/EXPO Setting)을 정격 속도 프로필로 바꿉니다.");
        }
        else
        {
            sb.AppendLine("     → 대부분 Delete 또는 F2 키");
            sb.AppendLine($"  2. 메모리/오버클럭 메뉴에서 '{profile}' 항목을 찾아 Profile 1로 켭니다.");
        }

        sb.AppendLine("  3. F10 키 → 'Yes'로 저장하고 재시작합니다.");
        sb.AppendLine("  4. Windows로 돌아오면 BG Boost의 '시스템 점검'을 다시 눌러 속도가 올라갔는지 확인합니다.");
        sb.AppendLine();
        sb.AppendLine("■ 알아둘 점");
        sb.AppendLine("  · 메모리 제조사가 보증하는 공식 프로필이라 일반적인 오버클럭과 달리 안전한 편입니다.");
        if (sticks >= 4) sb.AppendLine("  · 메모리 4개를 꽂은 경우 드물게 부팅이 안 될 수 있습니다. 그러면 메인보드가 자동으로 원래 값으로 되돌리거나,");
        else sb.AppendLine("  · 드물게 부팅이 안 되면 메인보드가 자동으로 원래 값으로 되돌리거나,");
        sb.AppendLine("    PC 전원을 끄고 메인보드 CMOS 초기화(배터리 잠시 분리 또는 Clear CMOS 버튼) 후 한 단계 낮은 속도(예: 3000)로 설정하세요.");
        if (amdCpu && memType == "DDR4") sb.AppendLine("  · 라이젠 5000 시리즈는 DDR4 3200~3600에서 성능이 가장 좋습니다.");
        sb.AppendLine("  · BIOS가 아주 오래됐다면 메인보드 제조사 홈페이지에서 BIOS 업데이트를 먼저 하는 것이 좋습니다.");
        return sb.ToString();
    }
}
