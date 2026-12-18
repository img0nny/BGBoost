using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text.Json;
using BGBoost.Core;

namespace BGBoost.Checks;

public enum CheckLevel { Ok, Warn, Info, Bad }

public sealed record CheckResult(string Name, CheckLevel Level, string Detail, string Advice = "", string Guide = "");

/// <summary>읽기 전용 점검. 아무것도 바꾸지 않는다.</summary>
public static class SystemChecker
{
    sealed class HwInfo
    {
        public List<Mem> Mem { get; set; } = new();
        public List<Gpu> Gpu { get; set; } = new();
        public string DiskMedia { get; set; } = "";
        public string DiskBus { get; set; } = "";
        public string BoardMaker { get; set; } = "";
        public string BoardModel { get; set; } = "";
        public string Cpu { get; set; } = "";
    }
    sealed class Mem { public ulong Cap { get; set; } public int Speed { get; set; } public int Conf { get; set; } public int Type { get; set; } public string Part { get; set; } = ""; }
    sealed class Gpu { public string Name { get; set; } = ""; public string Date { get; set; } = ""; }

    static HwInfo ReadHardware(char? gameDrive)
    {
        string dl = gameDrive?.ToString() ?? "";
        string script = $$"""
            $mem = @(Get-CimInstance Win32_PhysicalMemory | ForEach-Object {
              [pscustomobject]@{ Cap = [uint64]$_.Capacity; Speed = [int]$_.Speed; Conf = [int]$_.ConfiguredClockSpeed; Type = [int]$_.SMBIOSMemoryType; Part = [string]$_.PartNumber } })
            $gpu = @(Get-CimInstance Win32_VideoController | ForEach-Object {
              [pscustomobject]@{ Name = [string]$_.Name; Date = $(if ($_.DriverDate) { $_.DriverDate.ToString('yyyy-MM-dd') } else { '' }) } })
            $media = ''; $bus = ''
            $dl = '{{dl}}'
            if ($dl) { try {
              $part = Get-Partition -DriveLetter $dl -ErrorAction Stop
              $pd = Get-PhysicalDisk -ErrorAction Stop | Where-Object { [string]$_.DeviceId -eq [string]$part.DiskNumber } | Select-Object -First 1
              $media = [string]$pd.MediaType; $bus = [string]$pd.BusType } catch { } }
            $bb = Get-CimInstance Win32_BaseBoard | Select-Object -First 1
            $cpu = [string](Get-CimInstance Win32_Processor | Select-Object -First 1).Name
            [pscustomobject]@{ Mem = $mem; Gpu = $gpu; DiskMedia = $media; DiskBus = $bus; BoardMaker = [string]$bb.Manufacturer; BoardModel = [string]$bb.Product; Cpu = $cpu.Trim() } | ConvertTo-Json -Depth 4 -Compress
            """;
        var r = Ps.Run(script);
        try { return JsonSerializer.Deserialize<HwInfo>(r.Output.Split('\n').Last(l => l.TrimStart().StartsWith("{"))) ?? new HwInfo(); }
        catch { return new HwInfo(); }
    }

    static bool IsDiscrete(string name) =>
        name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ||
        System.Text.RegularExpressions.Regex.IsMatch(name, @"Radeon\s*(RX|Pro|VII)", System.Text.RegularExpressions.RegexOptions.IgnoreCase) ||
        System.Text.RegularExpressions.Regex.IsMatch(name, @"Intel.*Arc\s*A|Intel.*Arc\s*B", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    public static List<CheckResult> Run()
    {
        var list = new List<CheckResult>();
        string? exe = Pubg.FindExe();
        char? drive = exe != null ? char.ToUpperInvariant(exe[0]) : null;
        var hw = ReadHardware(drive);

        // 1. 주사율
        try
        {
            var cur = new Native.DEVMODE { dmSize = (short)Marshal.SizeOf<Native.DEVMODE>() };
            if (Native.EnumDisplaySettings(null, Native.ENUM_CURRENT_SETTINGS, ref cur))
            {
                int max = cur.dmDisplayFrequency;
                var m = new Native.DEVMODE { dmSize = (short)Marshal.SizeOf<Native.DEVMODE>() };
                for (int i = 0; Native.EnumDisplaySettings(null, i, ref m); i++)
                    if (m.dmPelsWidth == cur.dmPelsWidth && m.dmPelsHeight == cur.dmPelsHeight) max = Math.Max(max, m.dmDisplayFrequency);
                list.Add(cur.dmDisplayFrequency >= max
                    ? new CheckResult("모니터 주사율", CheckLevel.Ok, $"{cur.dmDisplayFrequency}Hz (최대)")
                    : new CheckResult("모니터 주사율", CheckLevel.Warn, $"{cur.dmDisplayFrequency}Hz로 사용 중 · 최대 {max}Hz 가능",
                        "설정 → 디스플레이 → 고급 디스플레이에서 새로 고침 빈도를 최대로 바꾸세요."));
            }
        }
        catch { }

        // 2. 모니터가 그래픽카드에 연결됐는지
        try
        {
            var discrete = hw.Gpu.Where(g => IsDiscrete(g.Name)).ToList();
            var dd = new Native.DISPLAY_DEVICE { cb = Marshal.SizeOf<Native.DISPLAY_DEVICE>() };
            string primary = "";
            for (uint i = 0; Native.EnumDisplayDevices(null, i, ref dd, 0); i++)
            {
                if ((dd.StateFlags & Native.DISPLAY_DEVICE_PRIMARY_DEVICE) != 0) { primary = dd.DeviceString; break; }
                dd.cb = Marshal.SizeOf<Native.DISPLAY_DEVICE>();
            }
            if (discrete.Count > 0 && primary.Length > 0)
                list.Add(IsDiscrete(primary)
                    ? new CheckResult("모니터 연결 위치", CheckLevel.Ok, $"그래픽카드({primary})에 연결됨")
                    : new CheckResult("모니터 연결 위치", CheckLevel.Warn, $"메인보드 내장 그래픽({primary})에 연결됨",
                        $"모니터 케이블을 메인보드가 아니라 그래픽카드({discrete[0].Name}) 단자에 꽂으세요. 프레임 차이가 매우 큽니다."));
        }
        catch { }

        // 3~5. 메모리
        if (hw.Mem.Count > 0)
        {
            double gb = hw.Mem.Sum(m => (double)m.Cap) / (1024d * 1024 * 1024);
            list.Add(gb >= 15.5
                ? new CheckResult("메모리 용량", CheckLevel.Ok, $"{gb:0}GB")
                : new CheckResult("메모리 용량", CheckLevel.Warn, $"{gb:0}GB", "배그 권장은 16GB 이상입니다."));

            list.Add(hw.Mem.Count >= 2
                ? new CheckResult("메모리 듀얼 채널", CheckLevel.Ok, $"{hw.Mem.Count}개 장착")
                : new CheckResult("메모리 듀얼 채널", CheckLevel.Warn, "1개만 장착 (싱글 채널)",
                    "같은 메모리를 하나 더 장착해 듀얼 채널로 쓰면 배그 프레임이 크게 오릅니다."));

            var first = hw.Mem[0];
            int conf = hw.Mem.Min(m => m.Conf);
            string type = first.Type switch { 26 => "DDR4", 34 => "DDR5", _ => "" };
            int? rated = hw.Mem.Select(m => MemoryGuide.RatedSpeed(m.Part)).Where(v => v != null).Min();
            // 모델명으로 정격 속도를 알면 그걸로, 모르면 DDR4 2667·DDR5 4800 이하(JEDEC 기본 속도)로 판단
            bool slow = conf > 0 && (rated is { } rs
                ? conf < rs - 100
                : (first.Type == 26 && conf <= 2667) || (first.Type == 34 && conf <= 4800));
            bool amd = hw.Cpu.Contains("AMD", StringComparison.OrdinalIgnoreCase);
            if (type.Length > 0)
                list.Add(slow
                    ? new CheckResult("메모리 속도 (XMP/EXPO)", CheckLevel.Warn,
                        rated is { } r2 ? $"{type} {conf}MT/s로 동작 중 · 정격 {r2}MT/s (XMP 꺼짐)" : $"{type} {conf}MT/s · 기본 속도로 동작 중 (XMP 꺼짐 가능성)",
                        "BIOS에서 메모리 프로필을 켜면 배그 프레임과 1% 저점이 오릅니다. 눌러서 이 PC에 맞는 설정 방법 보기",
                        MemoryGuide.Build(hw.BoardMaker, hw.BoardModel, type, conf, rated, hw.Mem.Count, amd))
                    : new CheckResult("메모리 속도 (XMP/EXPO)", CheckLevel.Ok, rated is { } r3 ? $"{type} {conf}MT/s (정격 {r3})" : $"{type} {conf}MT/s"));
        }

        // 6. 유선 연결
        try
        {
            var nic = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.GetIPProperties().GatewayAddresses.Any(g => !g.Address.Equals(System.Net.IPAddress.Any) && g.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork))
                .FirstOrDefault();
            if (nic != null)
                list.Add(nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211
                    ? new CheckResult("인터넷 연결", CheckLevel.Warn, "무선(Wi-Fi) 연결", "랜선(유선)으로 연결하면 핑이 훨씬 안정됩니다.")
                    : new CheckResult("인터넷 연결", CheckLevel.Ok, $"유선 연결 ({nic.Name})"));
        }
        catch { }

        // 7. 배그 설치 드라이브
        if (exe == null)
            list.Add(new CheckResult("배그 설치 위치", CheckLevel.Info, "찾지 못함", "Steam 버전만 자동 인식합니다. 배그를 한 번 실행한 상태에서 점검하면 찾을 수 있습니다."));
        else
        {
            var di = new DriveInfo(drive + ":\\");
            double freeGb = di.AvailableFreeSpace / (1024d * 1024 * 1024);
            bool ssd = hw.DiskMedia.Equals("SSD", StringComparison.OrdinalIgnoreCase) || hw.DiskBus.Equals("NVMe", StringComparison.OrdinalIgnoreCase);
            bool hdd = hw.DiskMedia.Equals("HDD", StringComparison.OrdinalIgnoreCase);
            list.Add(hdd
                ? new CheckResult("배그 설치 드라이브", CheckLevel.Warn, $"{drive}: HDD", "SSD로 옮기면 로딩과 맵 텍스처 끊김이 크게 줄어듭니다.")
                : new CheckResult("배그 설치 드라이브", CheckLevel.Ok, $"{drive}: {(ssd ? (hw.DiskBus == "NVMe" ? "NVMe SSD" : "SSD") : "확인됨")}"));
            if (freeGb < 20)
                list.Add(new CheckResult("드라이브 남은 공간", CheckLevel.Warn, $"{drive}: {freeGb:0}GB 남음", "20GB 이상 비워 두세요. 업데이트·셰이더 캐시에 공간이 필요합니다."));
        }

        // 8. 그래픽 드라이버
        foreach (var g in hw.Gpu.Where(g => IsDiscrete(g.Name)))
        {
            if (!DateTime.TryParse(g.Date, out var d)) continue;
            int days = (int)(DateTime.Now - d).TotalDays;
            list.Add(days > 180
                ? new CheckResult("그래픽 드라이버", CheckLevel.Warn, $"{g.Name} · {d:yyyy-MM-dd} ({days / 30}개월 전)", "최신 드라이버로 업데이트하세요 (NVIDIA App 또는 AMD Software).")
                : new CheckResult("그래픽 드라이버", CheckLevel.Ok, $"{g.Name} · {d:yyyy-MM-dd}"));
        }

        // 9. 노트북 전원
        var ps = SystemInformation.PowerStatus;
        if (ps.BatteryChargeStatus != BatteryChargeStatus.NoSystemBattery && ps.BatteryChargeStatus != BatteryChargeStatus.Unknown)
            list.Add(ps.PowerLineStatus == PowerLineStatus.Online
                ? new CheckResult("전원 어댑터", CheckLevel.Ok, "연결됨")
                : new CheckResult("전원 어댑터", CheckLevel.Warn, "배터리로 동작 중", "노트북은 어댑터를 꽂아야 성능이 제대로 나옵니다."));

        return list;
    }
}
