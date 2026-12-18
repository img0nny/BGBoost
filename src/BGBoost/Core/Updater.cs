using System.Diagnostics;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace BGBoost.Core;

/// <summary>
/// 자동 업데이트. 배포 주소의 latest.json(version, url, sha256, notes)을 읽어 새 버전이면 내려받고,
/// SHA-256이 맞을 때만 실행 파일을 바꿔 끼운 뒤 다시 실행한다.
/// 실행 중인 exe는 지울 수 없지만 이름은 바꿀 수 있으므로 helper 없이 교체한다.
/// </summary>
public static class Updater
{
    public sealed record Manifest(string Version, string Url, string Sha256, string Notes);

    /// <summary>빌드할 때 넣은 업데이트 확인 주소 (csproj의 UpdateUrl). 비어 있으면 업데이트를 쓰지 않는다.</summary>
    public static string ManifestUrl { get; } =
        Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "UpdateUrl")?.Value ?? "";

    public static Version Current { get; } = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0);

    public static string CurrentText => $"{Current.Major}.{Current.Minor}.{Current.Build}";

    /// <summary>받을 수 있는 주소: HTTPS이면서 GitHub 배포 주소만.</summary>
    static bool Trusted(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps &&
        (u.Host == "github.com" || u.Host.EndsWith(".githubusercontent.com"));

    static HttpClient NewClient()
    {
        var h = new HttpClient(new HttpClientHandler { AllowAutoRedirect = true }) { Timeout = TimeSpan.FromMinutes(5) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("BGBoost-Updater/" + CurrentText);
        return h;
    }

    /// <summary>새 버전이 있으면 그 정보를, 없거나 확인할 수 없으면 null.</summary>
    public static async Task<Manifest?> CheckAsync(CancellationToken ct = default)
    {
        if (!Trusted(ManifestUrl)) return null;
        using var http = NewClient();
        string json = await http.GetStringAsync(ManifestUrl + "?t=" + DateTime.UtcNow.Ticks, ct);
        var m = JsonSerializer.Deserialize<Manifest>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        if (m == null || !Version.TryParse(m.Version, out var v) || !Trusted(m.Url) || m.Sha256.Length != 64) return null;
        return v > Current ? m : null;
    }

    /// <summary>내려받아 해시를 확인하고 exe를 바꿔 끼운다. 성공하면 새 exe 경로를 돌려준다.</summary>
    public static async Task<string> DownloadAndSwapAsync(Manifest m, CancellationToken ct = default)
    {
        string exe = Environment.ProcessPath ?? throw new InvalidOperationException("실행 파일 경로를 알 수 없음");
        string dir = Path.GetDirectoryName(exe)!;
        string tmp = Path.Combine(dir, "BGBoost.update.tmp");
        string old = exe + ".old";

        using (var http = NewClient())
        using (var res = await http.GetAsync(m.Url, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            res.EnsureSuccessStatusCode();
            await using var fs = File.Create(tmp);
            await res.Content.CopyToAsync(fs, ct);
        }

        string hash;
        await using (var fs = File.OpenRead(tmp)) hash = Convert.ToHexString(await SHA256.HashDataAsync(fs, ct));
        if (!hash.Equals(m.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(tmp);
            throw new InvalidDataException("내려받은 파일의 해시가 맞지 않아 업데이트를 취소했습니다");
        }

        if (File.Exists(old)) File.Delete(old);
        File.Move(exe, old);            // 실행 중인 파일도 이름은 바꿀 수 있다
        try { File.Move(tmp, exe); }
        catch { File.Move(old, exe); throw; }
        Store.Log($"[업데이트] {CurrentText} → {m.Version} 교체 완료");
        return exe;
    }

    /// <summary>새로 받은 exe를 실행한다 (기존 프로세스는 곧바로 종료해야 한다).</summary>
    public static void Relaunch(string exe, bool tray) =>
        Process.Start(new ProcessStartInfo(exe, tray ? "--updated --tray" : "--updated") { UseShellExecute = true });

    /// <summary>업데이트 후 첫 실행 때 이전 exe 정리.</summary>
    public static void CleanupOld()
    {
        try
        {
            string? exe = Environment.ProcessPath;
            if (exe != null && File.Exists(exe + ".old")) File.Delete(exe + ".old");
        }
        catch { /* 이전 프로세스가 아직 안 끝났으면 다음 실행 때 지운다 */ }
    }
}
