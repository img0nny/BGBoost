using System.Text.Json;
using BGBoost.Core;

namespace BGBoost.Tweaks;

/// <summary>
/// 유선 랜카드 절전·지연 기능 끄기. 랜카드만 몇 초 재시작해서 반영하며 재부팅은 필요 없다.
/// 배그 실행 중이면 재시작을 미루고, 게임이 끝난 뒤 반영한다.
/// </summary>
public sealed class NicTweak : Tweak
{
    public override string Id => "nic";
    public override string Name => "랜카드 절전·지연 기능 끄기";
    public override string Category => "네트워크";
    public override string Description => "EEE·그린 이더넷·흐름 제어·인터럽트 완화 등 핑을 흔드는 절전 기능을 끕니다. 적용 시 인터넷이 2~5초 끊깁니다.";

    // 레지스트리 키워드 → 끔 값. 드라이버가 지원하는 항목만 바꾼다.
    static readonly (string Keyword, string Off, string Label)[] Targets =
    {
        ("*EEE", "0", "에너지 효율 이더넷"),
        ("AdvancedEEE", "0", "고급 EEE"),
        ("EEELinkAdvertisement", "0", "EEE 링크 알림"),
        ("EnableGreenEthernet", "0", "그린 이더넷"),
        ("GigaLite", "0", "기가 라이트"),
        ("PowerSavingMode", "0", "절전 모드"),
        ("ReduceSpeedOnPowerDown", "0", "절전 시 속도 낮춤"),
        ("*FlowControl", "0", "흐름 제어"),
        ("*InterruptModeration", "0", "인터럽트 완화"),
    };

    const string FindAdapterPs = """
        $routes = @(Get-NetRoute -AddressFamily IPv4 -DestinationPrefix '0.0.0.0/0' -ErrorAction SilentlyContinue |
          Where-Object { $_.NextHop -ne '0.0.0.0' } | Sort-Object RouteMetric)
        $order = @($routes | ForEach-Object { [int]$_.InterfaceIndex })
        $ads = @(Get-NetAdapter -Physical -ErrorAction SilentlyContinue | Where-Object {
          $_.Status -eq 'Up' -and $_.MediaType -eq '802.3' -and ([string]$_.PnPDeviceID) -match '^(?i)PCI\\' -and
          ([string]$_.InterfaceDescription) -notmatch '(?i)(virtual|hyper-v|vpn|tap|bridge)' -and $order -contains [int]$_.ifIndex })
        $a = $ads | Sort-Object { [array]::IndexOf($order, [int]$_.ifIndex) } | Select-Object -First 1
        """;

    const string ReadPs = FindAdapterPs + """

        if ($null -eq $a) { '{"Name":""}'; return }
        $props = @(Get-NetAdapterAdvancedProperty -Name $a.Name -AllProperties -ErrorAction SilentlyContinue | ForEach-Object {
          [pscustomobject]@{ K = [string]$_.RegistryKeyword; V = [string]@($_.RegistryValue)[0]; Valid = @($_.ValidRegistryValues | ForEach-Object { [string]$_ }) } })
        $pm = ''
        try { $pm = [string](Get-NetAdapterPowerManagement -Name $a.Name -ErrorAction Stop).AllowComputerToTurnOffDevice } catch { }
        # 장치 관리자 '전원 관리' 체크를 레지스트리로 끈 경우 (PnPCapabilities 0x10)
        try {
          $drv = (Get-PnpDeviceProperty -InstanceId $a.PnPDeviceID -KeyName 'DEVPKEY_Device_Driver' -ErrorAction Stop).Data
          $cap = (Get-ItemProperty "HKLM:\SYSTEM\CurrentControlSet\Control\Class\$drv" -Name PnPCapabilities -ErrorAction Stop).PnPCapabilities
          if ($cap -band 0x10) { $pm = 'Disabled' }
        } catch { }
        [pscustomobject]@{ Name = [string]$a.Name; Desc = [string]$a.InterfaceDescription; Props = $props; Pm = $pm } | ConvertTo-Json -Depth 4 -Compress
        """;

    sealed class AdapterInfo
    {
        public string Name { get; set; } = "";
        public string Desc { get; set; } = "";
        public List<Prop> Props { get; set; } = new();
        public string Pm { get; set; } = "";
    }
    sealed class Prop
    {
        public string K { get; set; } = "";
        public string V { get; set; } = "";
        public List<string>? Valid { get; set; }
    }

    static AdapterInfo? ReadAdapter()
    {
        var r = Ps.Run(ReadPs);
        if (!r.Ok || string.IsNullOrWhiteSpace(r.Output)) throw new InvalidOperationException("랜카드 정보를 읽지 못함: " + r.Error);
        var info = JsonSerializer.Deserialize<AdapterInfo>(r.Output.Split('\n').Last(l => l.TrimStart().StartsWith("{")));
        return info == null || info.Name.Length == 0 ? null : info;
    }

    static List<string> SetValues(string adapter, IEnumerable<(string K, string V)> values, string? pm)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("$fails = @()");
        foreach (var (k, v) in values)
            sb.AppendLine($"try {{ Set-NetAdapterAdvancedProperty -Name {Ps.Q(adapter)} -RegistryKeyword {Ps.Q(k)} -RegistryValue {Ps.Q(v)} -NoRestart -ErrorAction Stop }} catch {{ $fails += {Ps.Q(k)} }}");
        if (pm != null)
        {
            // 일부 드라이버(Realtek 등)는 Set-NetAdapterPowerManagement를 거부한다 → 장치 관리자와 같은 레지스트리 값으로 대신 설정
            string reg = pm == "Disabled"
                ? "Set-ItemProperty -Path $k -Name PnPCapabilities -Value 24 -Type DWord -ErrorAction Stop"
                : "if ((Get-ItemProperty $k -Name PnPCapabilities -ErrorAction SilentlyContinue).PnPCapabilities -eq 24) { Remove-ItemProperty -Path $k -Name PnPCapabilities -ErrorAction Stop }";
            sb.AppendLine($"try {{ Set-NetAdapterPowerManagement -Name {Ps.Q(adapter)} -AllowComputerToTurnOffDevice {pm} -NoRestart -ErrorAction Stop }} catch {{ try {{");
            sb.AppendLine($"  $pnp = (Get-NetAdapter -Name {Ps.Q(adapter)} -ErrorAction Stop).PnPDeviceID");
            sb.AppendLine("  $drv = (Get-PnpDeviceProperty -InstanceId $pnp -KeyName 'DEVPKEY_Device_Driver' -ErrorAction Stop).Data");
            sb.AppendLine("  $k = \"HKLM:\\SYSTEM\\CurrentControlSet\\Control\\Class\\$drv\"");
            sb.AppendLine("  " + reg);
            sb.AppendLine("} catch { $fails += 'PM' } }");
        }
        sb.AppendLine("$fails -join ','");
        var r = Ps.Run(sb.ToString(), 120000);
        return r.Output.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
    }

    /// <summary>랜카드 재시작. 배그 실행 중이면 미루고 false.</summary>
    public static bool RestartAdapter(AppState state, string adapter)
    {
        if (Pubg.IsRunning())
        {
            state.NicRestartPending = true;
            state.NicPendingAdapter = adapter;
            Store.Save(state);
            return false;
        }
        var r = Ps.Run($"Restart-NetAdapter -Name {Ps.Q(adapter)} -Confirm:$false -ErrorAction Stop; 'OK'", 90000);
        bool ok = r.Ok && r.Output.Contains("OK");
        state.NicRestartPending = !ok;
        state.NicPendingAdapter = ok ? "" : adapter;
        Store.Save(state);
        if (!ok) Store.Log("랜카드 재시작 실패: " + r.Error);
        return ok;
    }

    protected override TweakResult ApplyCore(TweakContext ctx)
    {
        var a = ReadAdapter();
        if (a == null) return Result(TweakStatus.Skipped, "유선(랜선) 연결을 찾지 못함");

        var changes = new List<(string K, string V)>();
        var b = ctx.GetOrCreateBackup(Id);
        b["adapter"] = a.Name;
        b["desc"] = a.Desc;
        foreach (var t in Targets)
        {
            var p = a.Props.FirstOrDefault(x => string.Equals(x.K, t.Keyword, StringComparison.OrdinalIgnoreCase));
            if (p == null || p.V == t.Off) continue;
            if (p.Valid is { Count: > 0 } && !p.Valid.Contains(t.Off)) continue; // 드라이버가 '끔' 값을 지원하지 않음
            b.TryAdd("k:" + p.K, p.V);
            changes.Add((p.K, t.Off));
        }
        bool pmChange = a.Pm.Equals("Enabled", StringComparison.OrdinalIgnoreCase);
        if (pmChange) b.TryAdd("pm", a.Pm);

        if (changes.Count == 0 && !pmChange)
        {
            if (b.Keys.All(k => k is "adapter" or "desc")) ctx.RemoveBackup(Id);
            return Result(TweakStatus.AlreadyOk, $"{a.Name}: 이미 권장 상태");
        }
        ctx.Save();

        var fails = SetValues(a.Name, changes, pmChange ? "Disabled" : null);
        foreach (var f in fails) { if (f == "PM") b.Remove("pm"); else b.Remove("k:" + f); }
        ctx.Save();

        int done = changes.Count + (pmChange ? 1 : 0) - fails.Count;
        if (done <= 0 && changes.Count == 0)
        {
            // 절전 기능은 이미 꺼져 있고, 드라이버가 '전원 차단' 설정만 지원하지 않는 경우는 실패가 아니다
            if (b.Keys.All(k => k is "adapter" or "desc")) ctx.RemoveBackup(Id);
            return Result(TweakStatus.AlreadyOk, $"{a.Name}: 절전 기능 꺼짐 (전원 차단 설정은 드라이버 미지원)");
        }
        if (done <= 0) return Result(TweakStatus.Failed, "드라이버가 변경을 거부함");

        string labels = string.Join(", ", Targets.Where(t => changes.Any(c => c.K.Equals(t.Keyword, StringComparison.OrdinalIgnoreCase)) && !fails.Contains(t.Keyword)).Select(t => t.Label));
        if (pmChange && !fails.Contains("PM")) labels += (labels.Length > 0 ? ", " : "") + "장치 전원 차단";

        return RestartAdapter(ctx.State, a.Name)
            ? Result(TweakStatus.Applied, labels)
            : Result(TweakStatus.Pending, "게임 종료 후 랜카드 재시작으로 반영");
    }

    protected override TweakResult RestoreCore(TweakContext ctx)
    {
        var b = ctx.GetBackup(Id);
        if (b == null) return Result(TweakStatus.Skipped, "바꾼 값 없음");
        var a = ReadAdapter();
        string name = b.GetValueOrDefault("adapter", "");
        if (a == null || a.Name != name)
        {
            // 랜카드가 바뀌었거나 연결이 없으면 다른 장치에 값을 쓰지 않는다
            return Result(TweakStatus.Failed, "원래 랜카드를 찾지 못해 다음에 다시 시도");
        }

        var changes = new List<(string K, string V)>();
        foreach (var (key, orig) in b.Where(kv => kv.Key.StartsWith("k:")))
        {
            string k = key[2..];
            var t = Targets.FirstOrDefault(x => x.Keyword.Equals(k, StringComparison.OrdinalIgnoreCase));
            var p = a.Props.FirstOrDefault(x => x.K.Equals(k, StringComparison.OrdinalIgnoreCase));
            if (p != null && t.Off != null && p.V == t.Off) changes.Add((p.K, orig)); // 우리가 넣은 값일 때만 복원
        }
        string? pm = b.ContainsKey("pm") && a.Pm.Equals("Disabled", StringComparison.OrdinalIgnoreCase) ? "Enabled" : null;

        if (changes.Count == 0 && pm == null) { ctx.RemoveBackup(Id); return Result(TweakStatus.Kept, "사용자가 바꾼 값 유지"); }

        var fails = SetValues(name, changes, pm);
        if (fails.Count == changes.Count + (pm != null ? 1 : 0)) return Result(TweakStatus.Failed, "드라이버가 변경을 거부함");
        ctx.RemoveBackup(Id);
        ctx.Save();
        return RestartAdapter(ctx.State, name)
            ? Result(TweakStatus.Restored)
            : Result(TweakStatus.Pending, "게임 종료 후 랜카드 재시작으로 반영");
    }
}
