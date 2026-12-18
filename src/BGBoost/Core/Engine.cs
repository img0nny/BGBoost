using BGBoost.Tweaks;
using Microsoft.Win32;
using static BGBoost.Tweaks.RegTarget;

namespace BGBoost.Core;

/// <summary>원클릭 적용/복원. 재부팅이 필요한 항목은 넣지 않는다.</summary>
public static class Engine
{
    const RegistryHive HKCU = RegistryHive.CurrentUser;
    const RegistryHive HKLM = RegistryHive.LocalMachine;

    /// <summary>화면에 보이는 분류 순서와 아이콘 (Segoe Fluent Icons).</summary>
    public static readonly (string Name, string Icon)[] Categories =
    {
        ("배그", ""),
        ("그래픽 & 게임", ""),
        ("전원 & CPU", ""),
        ("네트워크", ""),
        ("입력", ""),
        ("시스템", ""),
        ("개인정보", ""),
        ("서비스", ""),
    };

    static RegTarget Str(RegistryHive h, string path, string name, string value) =>
        new(h, path, name, RegistryValueKind.String, value);

    public static IReadOnlyList<Tweak> All { get; } = new Tweak[]
    {
        // 배그
        new PubgSettingsTweak { Icon = "" },
        new SteamOverlayTweak { Icon = "" },

        // 그래픽 & 게임
        new NvidiaProfileTweak { Icon = "" },
        new GpuPreferenceTweak { Icon = "" },
        new WindowedOptimizationTweak { Icon = "" },
        new RegistryTweak("game-mode", "게임 모드 켜기", "그래픽 & 게임",
            "게임 중 Windows 업데이트 설치·알림 같은 백그라운드 작업을 줄입니다.",
            Dword(HKCU, @"Software\Microsoft\GameBar", "AllowAutoGameMode", 1),
            Dword(HKCU, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1)) { Icon = "" },
        new RegistryTweak("game-dvr", "Game DVR·백그라운드 녹화 끄기", "그래픽 & 게임",
            "Xbox 게임 바가 게임 화면을 몰래 녹화하며 쓰는 GPU·디스크 부담을 없앱니다.",
            Dword(HKCU, @"System\GameConfigStore", "GameDVR_Enabled", 0),
            Dword(HKCU, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0),
            Dword(HKLM, @"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR", 0)) { Icon = "" },
        new RegistryTweak("game-bar-button", "게임 바 단축 버튼 끄기", "그래픽 & 게임",
            "컨트롤러 버튼 등으로 게임 중 게임 바가 튀어나오는 것을 막습니다.",
            Dword(HKCU, @"Software\Microsoft\GameBar", "UseNexusForGameBarEnabled", 0)) { Icon = "" },
        new DiscordHwAccelTweak { Icon = "" },
        new RegistryTweak("hags", "하드웨어 가속 GPU 스케줄링 켜기", "그래픽 & 게임",
            "그래픽카드가 작업 순서를 직접 관리해 CPU 부담과 지연을 줄입니다. DLSS 프레임 생성에 필요합니다. 일부 PC에서 끊김이 생기면 끄세요. 재부팅 후 반영됩니다.",
            Dword(HKLM, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 2)) { Icon = "", Risk = Risk.Caution, Recommended = false, NeedsReboot = true },

        // 전원 & CPU
        new PowerPlanTweak { Icon = "" },
        new PowerCpuTweak { Icon = "", Risk = Risk.Caution },
        new RegistryTweak("power-throttling", "전원 제한(파워 스로틀링) 끄기", "전원 & CPU",
            "Windows가 백그라운드로 판단한 프로그램의 CPU 클럭을 낮추는 기능(EcoQoS)을 끕니다. 재부팅 후 반영됩니다.",
            Dword(HKLM, @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff", 1)) { Icon = "", NeedsReboot = true },
        new MemoryCompressionTweak { Icon = "", Risk = Risk.Caution, Recommended = false, NeedsReboot = true },

        // 네트워크
        new NicTweak { Icon = "", Risk = Risk.Caution },
        new RegistryTweak("delivery-optimization", "업데이트 P2P 공유 끄기", "네트워크",
            "Windows 업데이트 파일을 다른 PC로 업로드하느라 핑이 튀는 것을 막습니다.",
            Dword(HKLM, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", 0)) { Icon = "" },
        new DnsFlushTweak { Icon = "" },

        // 입력
        new MouseAccelerationTweak { Icon = "" },
        new KeyboardRepeatTweak { Icon = "" },
        new AccessibilityHotkeysTweak { Icon = "" },

        // 시스템
        new RegistryTweak("notifications", "알림 배너 끄기", "시스템",
            "게임 중 알림 팝업으로 화면이 가려지거나 포커스를 뺏기는 것을 막습니다.",
            Dword(HKCU, @"Software\Microsoft\Windows\CurrentVersion\PushNotifications", "ToastEnabled", 0)) { Icon = "" },
        new RegistryTweak("background-apps", "백그라운드 앱 끄기", "시스템",
            "스토어 앱이 뒤에서 몰래 실행되며 메모리·CPU를 쓰는 것을 막습니다.",
            Dword(HKCU, @"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", 1)) { Icon = "", Risk = Risk.Caution },
        new RegistryTweak("startup-delay", "시작 프로그램 지연 없애기", "시스템",
            "부팅 후 시작 프로그램이 일부러 늦게 뜨는 대기 시간을 없앱니다.",
            Dword(HKCU, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize", "StartupDelayInMSec", 0),
            Dword(HKCU, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize", "WaitForIdleState", 0)) { Icon = "" },
        new RegistryTweak("oem-apps", "광고 앱 자동 설치 막기", "시스템",
            "Windows가 홍보용 앱을 몰래 설치·재설치하지 못하게 합니다.",
            Dword(HKCU, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SilentInstalledAppsEnabled", 0),
            Dword(HKCU, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "PreInstalledAppsEnabled", 0),
            Dword(HKCU, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "OemPreInstalledAppsEnabled", 0)) { Icon = "" },
        new SteamAutostartTweak { Icon = "", Recommended = false },
        new HibernateTweak { Icon = "", Risk = Risk.Caution, Recommended = false },
        new RegistryTweak("maintenance", "자동 유지 관리 끄기", "시스템",
            "게임 중 갑자기 시작되는 디스크 정리·검사 작업을 막습니다. 끄면 SSD 최적화(TRIM)도 수동이 됩니다.",
            Dword(HKLM, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Schedule\Maintenance", "MaintenanceDisabled", 1)) { Icon = "", Risk = Risk.Caution, Recommended = false },

        // 개인정보
        new RegistryTweak("telemetry", "원격 분석 최소화", "개인정보",
            "사용 기록을 Microsoft로 보내는 양을 Windows가 허용하는 최소로 줄입니다.",
            Dword(HKLM, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", 0)) { Icon = "" },
        new RegistryTweak("error-reporting", "오류 보고 끄기", "개인정보",
            "프로그램이 튕길 때마다 덤프를 만들고 전송하는 작업을 끕니다.",
            Dword(HKLM, @"SOFTWARE\Microsoft\Windows\Windows Error Reporting", "Disabled", 1)) { Icon = "" },
        new RegistryTweak("activity-history", "활동 기록 끄기", "개인정보",
            "Windows가 실행한 앱·문서 기록을 모아 동기화하지 않게 합니다.",
            Dword(HKLM, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableActivityFeed", 0),
            Dword(HKLM, @"SOFTWARE\Policies\Microsoft\Windows\System", "PublishUserActivities", 0),
            Dword(HKLM, @"SOFTWARE\Policies\Microsoft\Windows\System", "UploadUserActivities", 0)) { Icon = "" },
        new RegistryTweak("location", "위치 추적 끄기", "개인정보",
            "앱이 위치를 가져가지 못하게 합니다. 날씨·지도 앱은 위치를 직접 입력해야 합니다.",
            Str(HKLM, @"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location", "Value", "Deny")) { Icon = "", Risk = Risk.Caution, Recommended = false },

        // 서비스
        new ServiceTweak("svc-diagtrack", "원격 분석 서비스 끄기", "서비스",
            "DiagTrack(연결된 사용자 환경 및 원격 분석)이 백그라운드에서 데이터를 모으고 보내지 않게 합니다.",
            "DiagTrack") { Icon = "" },
        new ServiceTweak("svc-sysmain", "SysMain(Superfetch) 끄기", "서비스",
            "SSD에서는 효과가 거의 없고, 게임 로딩 중 디스크를 같이 쓰는 미리 읽기 서비스를 끕니다. HDD라면 켜 두세요.",
            "SysMain") { Icon = "", Risk = Risk.Caution, Recommended = false },
        new ServiceTweak("svc-search", "Windows 검색 색인 끄기", "서비스",
            "파일 색인 작업으로 인한 디스크·CPU 사용을 없앱니다. 시작 메뉴 파일 검색이 느려집니다.",
            "WSearch") { Icon = "", Risk = Risk.Caution, Recommended = false },
        new ServiceTweak("svc-unused", "거의 안 쓰는 서비스 끄기", "서비스",
            "팩스·지도 다운로드·매장 데모·미디어 공유 서비스를 끕니다.",
            "Fax", "MapsBroker", "RetailDemo", "WMPNetworkSvc") { Icon = "", Risk = Risk.Caution, Recommended = false },
    }.Concat(GpuMsi.Targets() is { Length: > 0 } msi
        ? new Tweak[] { new RegistryTweak("gpu-msi", "그래픽카드 MSI 모드 켜기", "그래픽 & 게임",
            "그래픽카드 인터럽트를 메시지 방식(MSI)으로 바꿔 DPC 지연을 줄입니다. 드라이버를 다시 설치하면 원래대로 돌아갈 수 있습니다. 재부팅 후 반영됩니다.", msi)
            { Icon = "\uE950", Risk = Risk.Caution, Recommended = false, NeedsReboot = true } }
        : Array.Empty<Tweak>()).ToArray();

    /// <summary>기록한 뒤에 PC를 다시 켰으면 재부팅 대기 목록을 비운다.</summary>
    public static void ClearRebootIfBooted(AppState s)
    {
        if (s.RebootPendingSince is not { } since) return;
        var boot = DateTime.Now - TimeSpan.FromMilliseconds(Environment.TickCount64);
        if (boot > since) { s.RebootItems.Clear(); s.RebootPendingSince = null; Store.Save(s); }
    }

    /// <summary>이 항목을 적용할지) (사용자가 고른 값, 없으면 권장 여부).</summary>
    public static bool IsSelected(AppState s, Tweak t) =>
        s.Choices.TryGetValue(t.Id, out var on) ? on : t.Recommended;

    public static IEnumerable<Tweak> Selected(AppState s) => All.Where(t => IsSelected(s, t));

    /// <summary>항목 하나를 켜거나 끈다. 전체가 ON이면 바로 적용·복원한다.</summary>
    public static TweakResult? SetChoice(AppState state, string id, bool on)
    {
        var t = All.First(x => x.Id == id);
        state.Choices[id] = on;
        TweakResult? r = null;
        var ctx = new TweakContext(state) { PubgRunning = Pubg.IsRunning() };
        bool act = on ? state.Enabled : ctx.GetBackup(id) != null || state.PendingTweaks.ContainsKey(id);
        if (act)
        {
            r = on ? t.Apply(ctx) : t.Restore(ctx);
            Store.Log($"[{(on ? "개별 적용" : "개별 해제")}] {r.Name}: {r.Status} {r.Detail}");
            int i = state.LastResults.FindIndex(x => x.Id == id);
            if (i >= 0) state.LastResults[i] = r; else state.LastResults.Add(r);
        }
        if (!on) state.LastResults.RemoveAll(x => x.Id == id);
        Store.Save(state);
        return r;
    }

    /// <summary>ON 상태에서 새 버전에 추가된 (선택된) 항목이 있으면 그것만 적용. 적용했으면 true.</summary>
    public static bool ApplyNewTweaks(AppState state)
    {
        if (!state.Enabled) return false;
        var missing = Selected(state).Where(t => state.LastResults.All(r => r.Id != t.Id)).ToList();
        if (missing.Count == 0) return false;
        var ctx = new TweakContext(state) { PubgRunning = Pubg.IsRunning() };
        foreach (var t in missing)
        {
            var r = t.Apply(ctx);
            Store.Log($"[새 항목 적용] {r.Name}: {r.Status} {r.Detail}");
            state.LastResults.Add(r);
        }
        Store.Save(state);
        return true;
    }

    public static bool HasPending(AppState s) => s.NicRestartPending || s.PendingTweaks.Count > 0;

    /// <summary>게임·Steam 종료 등으로 이제 반영할 수 있게 된 항목을 처리. 바뀐 게 있으면 true.</summary>
    public static bool CompletePending(AppState state)
    {
        bool any = false;
        if (state.NicRestartPending && !string.IsNullOrEmpty(state.NicPendingAdapter) && !Pubg.IsRunning()
            && NicTweak.RestartAdapter(state, state.NicPendingAdapter))
        {
            MarkDone(state, "nic", state.Enabled ? TweakStatus.Applied : TweakStatus.Restored, "게임 종료 후 반영 완료");
            any = true;
        }

        var ctx = new TweakContext(state);
        foreach (var (id, action) in state.PendingTweaks.ToList())
        {
            var t = All.FirstOrDefault(x => x.Id == id);
            if (t == null) { state.PendingTweaks.Remove(id); continue; }
            if (t.BlockReason() != null) continue;
            var r = action == "apply" ? t.Apply(ctx) : t.Restore(ctx);
            Store.Log($"[대기 후 {(action == "apply" ? "적용" : "복원")}] {r.Name}: {r.Status} {r.Detail}");
            int i = state.LastResults.FindIndex(x => x.Id == id);
            if (i >= 0) state.LastResults[i] = r; else state.LastResults.Add(r);
            any = true;
        }
        if (any) Store.Save(state);
        return any;
    }

    static void MarkDone(AppState state, string id, TweakStatus status, string detail)
    {
        int i = state.LastResults.FindIndex(x => x.Id == id);
        if (i >= 0 && state.LastResults[i].Status == TweakStatus.Pending) state.LastResults[i] = state.LastResults[i] with { Status = status, Detail = detail };
    }

    /// <param name="verify">시작할 때 확인만: 이미 맞춰진 항목은 그대로 두고, 풀린 항목만 다시 적용한다.</param>
    public static List<TweakResult> ApplyAll(AppState state, IProgress<(int Done, int Total, string Name)>? progress = null, bool verify = false)
    {
        var ctx = new TweakContext(state) { PubgRunning = Pubg.IsRunning(), Verify = verify };
        var results = new List<TweakResult>();
        for (int i = 0; i < All.Count; i++)
        {
            var t = All[i];
            progress?.Report((i, All.Count, t.Name));
            bool on = IsSelected(state, t);
            // 고르지 않은 항목은 예전에 바꿔 둔 값이 있으면 되돌린다
            if (!on && ctx.GetBackup(t.Id) == null) continue;
            var r = on ? t.Apply(ctx) : t.Restore(ctx);
            if (on) results.Add(r);
            Store.Log($"[{(on ? "적용" : "선택 해제")}] {r.Name}: {r.Status} {r.Detail}");
        }
        state.Enabled = true;
        // 확인만 했고 다시 맞춘 항목이 없으면 '마지막 최적화' 시각은 그대로 둔다
        if (!verify || state.LastChanged == null || results.Any(r => r.Status == TweakStatus.Applied)) state.LastChanged = DateTime.Now;
        state.LastResults = results;
        Store.Save(state);
        progress?.Report((All.Count, All.Count, ""));
        return results;
    }

    public static List<TweakResult> RestoreAll(AppState state, IProgress<(int Done, int Total, string Name)>? progress = null)
    {
        var ctx = new TweakContext(state) { PubgRunning = Pubg.IsRunning() };
        var results = new List<TweakResult>();
        var list = All.Reverse().ToList();
        for (int i = 0; i < list.Count; i++)
        {
            progress?.Report((i, list.Count, list[i].Name));
            var r = list[i].Restore(ctx);
            results.Add(r);
            Store.Log($"[복원] {r.Name}: {r.Status} {r.Detail}");
        }
        results.Reverse();
        // 복원에 실패한 항목이 있으면 백업이 남아 있으므로 다음 OFF 때 다시 시도된다
        state.Enabled = false;
        state.LastChanged = DateTime.Now;
        state.LastResults = results;
        Store.Save(state);
        progress?.Report((list.Count, list.Count, ""));
        return results;
    }
}
