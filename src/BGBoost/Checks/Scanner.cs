using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using BGBoost.Core;
using Microsoft.Win32;

namespace BGBoost.Checks;

/// <summary>시스템 검사: Windows 기본 도구(sfc · DISM · chkdsk)와 읽기 전용 점검을 차례로 실행한다.</summary>
public static class Scanner
{
    public sealed record Item(string Id, string Name, string Icon, string Description, int Weight, bool Slow = false);

    public static readonly Item[] Items =
    {
        new("sfc", "시스템 파일 무결성 검사", "", "sfc /scannow · 손상된 Windows 파일을 찾아 복구 (10~20분)", 45, Slow: true),
        new("dism", "Windows 이미지 상태 검사", "", "DISM · 시스템 파일 원본 저장소 확인", 8, Slow: true),
        new("chkdsk", "디스크 오류 검사", "", "chkdsk /scan · 재부팅 없이 C: 드라이브 오류 확인", 15, Slow: true),
        new("security", "보안 상태", "", "백신 실시간 보호 · 방화벽 · 사용자 계정 컨트롤", 4),
        new("privacy", "개인정보 설정", "", "원격 분석 · 광고 ID · 활동 기록", 2),
        new("drivers", "드라이버 상태", "", "오류가 난 장치 · 그래픽 드라이버 날짜", 4),
        new("startup", "시작 프로그램 검사", "", "부팅 때 같이 켜지는 프로그램 수", 2),
        new("junk", "불필요한 파일 검사", "", "임시 파일 · 업데이트 캐시 · 휴지통 용량", 6),
        new("space", "드라이브 여유 공간", "", "시스템 드라이브 남은 공간", 1),
        new("hardware", "하드웨어 · BIOS 점검", "", "주사율 · 메모리 속도/듀얼 채널 · 인터넷 · 설치 드라이브", 8),
    };

    public sealed record Progress(double Percent, string Step, string? Current = null);

    public static async Task<List<CheckResult>> RunAsync(IReadOnlyCollection<string> ids, bool autoFix, IProgress<Progress> progress, CancellationToken ct)
    {
        var list = new List<CheckResult>();
        var items = Items.Where(i => ids.Contains(i.Id)).ToList();
        double total = items.Sum(i => i.Weight), done = 0;
        foreach (var it in items)
        {
            ct.ThrowIfCancellationRequested();
            double start = done;
            void Report(double frac, string step) => progress.Report(new Progress((start + it.Weight * Math.Clamp(frac, 0, 1)) / total * 100, step, frac >= 1 ? "__done:" + it.Id : it.Id));
            Report(0, it.Name + "...");
            try
            {
                list.AddRange(it.Id switch
                {
                    "sfc" => await Sfc(f => Report(f, $"sfc /scannow 실행 중... {f * 100:0}%"), ct),
                    "dism" => await Dism(autoFix, (f, s) => Report(f, s), ct),
                    "chkdsk" => await Chkdsk(f => Report(f, $"chkdsk /scan 실행 중... {f * 100:0}%"), ct),
                    "security" => await Task.Run(Security, ct),
                    "privacy" => await Task.Run(Privacy, ct),
                    "drivers" => await Task.Run(Drivers, ct),
                    "startup" => await Task.Run(Startup, ct),
                    "junk" => await Task.Run(Junk, ct),
                    "space" => await Task.Run(Space, ct),
                    "hardware" => await Task.Run(() => SystemChecker.Run().Select(c => c with { Name = "하드웨어 · " + c.Name }), ct),
                    _ => Array.Empty<CheckResult>(),
                });
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { list.Add(new CheckResult(it.Name, CheckLevel.Warn, "검사하지 못함: " + ex.Message)); }
            done += it.Weight;
            Report(1, it.Name + " 완료");
        }
        Store.Log("[시스템 검사] " + string.Join(", ", list.Select(r => $"{r.Name}={r.Level}")));
        return list;
    }

    // ── 외부 도구 실행 (출력에서 % 읽기)

    [DllImport("kernel32.dll")] static extern uint GetOEMCP();

    static Encoding Oem()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        try { return Encoding.GetEncoding((int)GetOEMCP()); } catch { return Encoding.Default; }
    }

    static async Task<(int Code, string Output)> Tool(string file, string args, Encoding enc, Action<double>? onPercent, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, file), args)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = enc, StandardErrorEncoding = enc,
        };
        using var p = Process.Start(psi)!;
        using var reg = ct.Register(() => { try { p.Kill(true); } catch { } });
        var errTask = p.StandardError.ReadToEndAsync();
        var sb = new StringBuilder();
        var buf = new char[512];
        int n;
        var pct = new Regex(@"(\d{1,3}(?:[.,]\d)?)\s*%");
        while ((n = await p.StandardOutput.ReadAsync(buf, 0, buf.Length)) > 0)
        {
            sb.Append(buf, 0, n);
            if (onPercent != null)
            {
                var tail = sb.Length > 200 ? sb.ToString(sb.Length - 200, 200) : sb.ToString();
                var ms = pct.Matches(tail);
                if (ms.Count > 0 && double.TryParse(ms[^1].Groups[1].Value.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v))
                    onPercent(Math.Min(100, v) / 100);
            }
        }
        await p.WaitForExitAsync(ct);
        return (p.ExitCode, (sb + "\n" + await errTask).Replace("\0", ""));
    }

    static bool Has(string text, params string[] keys) => keys.Any(k => text.Contains(k, StringComparison.OrdinalIgnoreCase));

    static async Task<IEnumerable<CheckResult>> Sfc(Action<double> onPct, CancellationToken ct)
    {
        const string name = "시스템 파일 무결성";
        var (_, o) = await Tool("sfc.exe", "/scannow", Encoding.Unicode, onPct, ct);
        if (Has(o, "찾지 못했습니다", "did not find any integrity violations"))
            return new[] { new CheckResult(name, CheckLevel.Ok, "손상된 시스템 파일 없음") };
        if (Has(o, "복구할 수 없", "unable to fix"))
            return new[] { new CheckResult(name, CheckLevel.Bad, "손상된 파일 중 일부를 복구하지 못했습니다",
                "검사 항목에서 'Windows 이미지 상태 검사'와 '알려진 문제 자동 수정'을 켜고 다시 검사하세요. DISM 복구 후 sfc를 한 번 더 돌리면 대부분 해결됩니다.") };
        if (Has(o, "복구했습니다", "successfully repaired"))
            return new[] { new CheckResult(name, CheckLevel.Warn, "손상된 시스템 파일을 찾아 복구했습니다", "PC를 한 번 다시 시작하면 복구가 마무리됩니다.") };
        if (Has(o, "보류 중", "pending"))
            return new[] { new CheckResult(name, CheckLevel.Warn, "대기 중인 시스템 복구가 있어 검사하지 못했습니다", "PC를 다시 시작한 뒤 다시 검사하세요.") };
        return new[] { new CheckResult(name, CheckLevel.Warn, "검사를 끝까지 하지 못했습니다", "다른 업데이트·설치가 진행 중일 수 있습니다. 잠시 후 다시 검사하세요.") };
    }

    static async Task<IEnumerable<CheckResult>> Dism(bool autoFix, Action<double, string> report, CancellationToken ct)
    {
        const string name = "Windows 이미지 상태";
        var enc = Oem();
        var (_, o) = await Tool("dism.exe", "/Online /Cleanup-Image /ScanHealth", enc, f => report(f * (autoFix ? 0.4 : 1), $"DISM 이미지 검사 중... {f * 100:0}%"), ct);
        bool notRepairable = Has(o, "복구할 수 없", "not repairable");
        bool repairable = !notRepairable && Has(o, "복구할 수 있", "is repairable");
        if (!repairable && !notRepairable)
            return new[] { new CheckResult(name, CheckLevel.Ok, "구성 요소 저장소 손상 없음") };
        if (repairable && autoFix)
        {
            var (code, _) = await Tool("dism.exe", "/Online /Cleanup-Image /RestoreHealth", enc, f => report(0.4 + f * 0.6, $"DISM 이미지 복구 중... {f * 100:0}%"), ct);
            return new[] { code == 0
                ? new CheckResult(name, CheckLevel.Warn, "손상을 찾아 복구했습니다", "sfc 검사를 한 번 더 실행하면 시스템 파일까지 마무리됩니다.")
                : new CheckResult(name, CheckLevel.Bad, $"복구하지 못했습니다 (코드 {code})", "인터넷 연결을 확인하고 다시 시도하세요. 계속 실패하면 Windows 업데이트를 먼저 끝내 주세요.") };
        }
        return new[] { notRepairable
            ? new CheckResult(name, CheckLevel.Bad, "구성 요소 저장소를 복구할 수 없습니다", "Windows 설정 → 시스템 → 복구 → 'Windows 업데이트로 문제 해결'(현재 버전 재설치)을 권장합니다. 개인 파일과 앱은 유지됩니다.")
            : new CheckResult(name, CheckLevel.Warn, "복구할 수 있는 손상이 있습니다", "'알려진 문제 자동 수정'을 켜고 다시 검사하면 자동으로 복구합니다.") };
    }

    static async Task<IEnumerable<CheckResult>> Chkdsk(Action<double> onPct, CancellationToken ct)
    {
        const string name = "디스크 오류";
        string drive = Path.GetPathRoot(Environment.SystemDirectory)!.TrimEnd('\\');
        var (code, _) = await Tool("chkdsk.exe", drive + " /scan", Oem(), onPct, ct);
        return new[] { code switch
        {
            0 or 2 => new CheckResult(name, CheckLevel.Ok, $"{drive} 드라이브 오류 없음"),
            1 => new CheckResult(name, CheckLevel.Warn, $"{drive} 드라이브 오류를 찾아 바로 고쳤습니다"),
            _ => new CheckResult(name, CheckLevel.Bad, $"{drive} 드라이브에 재부팅이 필요한 오류가 있습니다",
                $"관리자 명령 프롬프트에서 chkdsk {drive} /f 를 실행하고 '다음 부팅 때 검사'에 Y를 누른 뒤 재부팅하세요."),
        } };
    }

    // ── 읽기 전용 점검

    static IEnumerable<CheckResult> Security()
    {
        var r = Ps.Run("""
            $fw = @(Get-NetFirewallProfile -ErrorAction SilentlyContinue | Where-Object { -not $_.Enabled } | ForEach-Object { $_.Name }) -join ','
            "FW=$fw"
            """, 30000);
        string off = Regex.Match(r.Output, @"FW=(.*)").Groups[1].Value.Trim();
        var info = SysInfo.Read();
        var list = new List<CheckResult>
        {
            info.AvOn ? new CheckResult("실시간 보호", CheckLevel.Ok, $"{info.AvName} 켜짐")
                      : new CheckResult("실시간 보호", CheckLevel.Bad, info.AvKnown ? $"{info.AvName} 실시간 보호 꺼짐" : "실시간 보호 백신을 찾지 못함",
                          "Windows 보안 → 바이러스 및 위협 방지 → 실시간 보호를 켜세요."),
            off.Length == 0 ? new CheckResult("방화벽", CheckLevel.Ok, "모든 네트워크에서 켜짐")
                            : new CheckResult("방화벽", CheckLevel.Bad, $"꺼진 네트워크: {off}", "Windows 보안 → 방화벽 및 네트워크 보호에서 켜세요."),
        };
        bool uac = Reg.Read(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "EnableLUA").Data != "0";
        list.Add(uac ? new CheckResult("사용자 계정 컨트롤", CheckLevel.Ok, "켜짐")
                     : new CheckResult("사용자 계정 컨트롤", CheckLevel.Warn, "꺼짐 (프로그램이 묻지 않고 관리자 권한을 얻을 수 있음)", "제어판 → 사용자 계정 → 사용자 계정 컨트롤 설정 변경에서 기본값으로 올리세요."));
        return list;
    }

    static IEnumerable<CheckResult> Privacy()
    {
        var off = new List<string>(); var on = new List<string>();
        void Check(string label, bool good) => (good ? off : on).Add(label);
        Check("원격 분석", Reg.Read(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry").Data is "0" or "1");
        Check("광고 ID", Reg.Read(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled").Data == "0");
        Check("활동 기록", Reg.Read(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "PublishUserActivities").Data == "0");
        return new[] { on.Count == 0
            ? new CheckResult("개인정보 설정", CheckLevel.Ok, "원격 분석 · 광고 ID · 활동 기록 최소화됨")
            : new CheckResult("개인정보 설정", CheckLevel.Info, "켜져 있음: " + string.Join(", ", on),
                on.Contains("광고 ID") ? "광고 ID는 설정 → 개인 정보 및 보안 → 일반에서 끌 수 있습니다. 나머지는 '최적화 → 개인정보'에서 끌 수 있습니다." : "'최적화 → 개인정보' 항목을 켜면 줄일 수 있습니다.") };
    }

    static IEnumerable<CheckResult> Drivers()
    {
        var r = Ps.Run("""
            Get-CimInstance Win32_PnPEntity | Where-Object { $_.ConfigManagerErrorCode -ne 0 -and $_.ConfigManagerErrorCode -ne 22 -and $_.Present } |
              ForEach-Object { '{0} (코드 {1})' -f $_.Name, $_.ConfigManagerErrorCode }
            """, 60000);
        var bad = r.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(l => l.Length > 0).ToList();
        return new[] { bad.Count == 0
            ? new CheckResult("드라이버 상태", CheckLevel.Ok, "오류가 난 장치 없음")
            : new CheckResult("드라이버 상태", CheckLevel.Warn, $"오류 장치 {bad.Count}개: " + string.Join(", ", bad.Take(4)) + (bad.Count > 4 ? " 외" : ""),
                "장치 관리자에서 노란 느낌표가 있는 장치의 드라이버를 제조사 홈페이지에서 받아 다시 설치하세요.") };
    }

    static IEnumerable<CheckResult> Startup()
    {
        int n = StartupManager.List().Count(e => e.Enabled);
        return new[] { n <= 10
            ? new CheckResult("시작 프로그램", CheckLevel.Ok, $"{n}개 사용 중")
            : new CheckResult("시작 프로그램", CheckLevel.Warn, $"{n}개 사용 중 (부팅이 느려질 수 있음)", "'시작 프로그램' 메뉴에서 필요 없는 항목을 끄세요.") };
    }

    static IEnumerable<CheckResult> Junk()
    {
        long sum = Cleaner.All.Where(c => c.Default).Sum(Cleaner.Measure);
        return new[] { sum < 2L << 30
            ? new CheckResult("불필요한 파일", CheckLevel.Ok, SysInfo.Size(sum) + " (정리할 만큼 많지 않음)")
            : new CheckResult("불필요한 파일", CheckLevel.Warn, SysInfo.Size(sum) + " 정리 가능", "'파일 정리' 메뉴에서 정리하세요.") };
    }

    static IEnumerable<CheckResult> Space()
    {
        var (total, free) = SysInfo.SystemDrive();
        if (total == 0) return Array.Empty<CheckResult>();
        double pct = free * 100.0 / total;
        string d = $"{SysInfo.Size(free)} 남음 ({pct:0}%)";
        return new[] { pct >= 15 ? new CheckResult("드라이브 여유 공간", CheckLevel.Ok, d)
            : new CheckResult("드라이브 여유 공간", pct < 8 ? CheckLevel.Bad : CheckLevel.Warn, d, "여유 공간이 적으면 업데이트·게임 패치가 실패할 수 있습니다. '파일 정리'나 '중복 파일 검사'로 공간을 확보하세요.") };
    }
}
