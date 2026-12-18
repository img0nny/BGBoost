using System.Text;
using System.Text.Json;

namespace BGBoost.Core;

/// <summary>프로그램 상태: ON 여부와 항목별 원래 값 백업.</summary>
public sealed class AppState
{
    public bool Enabled { get; set; }
    public DateTime? LastChanged { get; set; }
    public bool NicRestartPending { get; set; }
    public string NicPendingAdapter { get; set; } = "";
    /// <summary>게임·Steam 실행 중이라 미뤄 둔 항목: ID → "apply" 또는 "restore".</summary>
    public Dictionary<string, string> PendingTweaks { get; set; } = new();
    /// <summary>항목 ID → (키 → 원래 값). 이 프로그램이 바꾼 값만 기록한다.</summary>
    public Dictionary<string, Dictionary<string, string>> Backups { get; set; } = new();
    public List<TweakResult> LastResults { get; set; } = new();
    /// <summary>첫 실행 때 자동 실행을 한 번 등록했는지 (사용자가 끄면 다시 켜지 않음).</summary>
    public bool AutoStartConfigured { get; set; }
    /// <summary>항목별 사용자 선택 (ID → 켬/끔). 없으면 권장 여부를 따른다.</summary>
    public Dictionary<string, bool> Choices { get; set; } = new();
    /// <summary>마지막으로 업데이트를 확인한 시각.</summary>
    public DateTime? LastUpdateCheck { get; set; }
    /// <summary>새 버전이 나오면 알아서 받아 바꿀지.</summary>
    public bool AutoUpdate { get; set; } = true;
    /// <summary>최적화를 적용한 횟수 (대시보드).</summary>
    public int OptimizeCount { get; set; }
    /// <summary>파일 정리로 지금까지 확보한 용량.</summary>
    public long CleanedBytes { get; set; }
    public DateTime? LastCleanScan { get; set; }
    public DateTime? LastSystemScan { get; set; }
    /// <summary>재부팅해야 반영되는 항목 (재부팅하면 비운다).</summary>
    public List<string> RebootItems { get; set; } = new();
    public DateTime? RebootPendingSince { get; set; }
}

public static class Store
{
    public static string Dir { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "BGBoost");

    static string StatePath => Path.Combine(Dir, "state.json");
    static string LogPath => Path.Combine(Dir, "log.txt");
    static readonly object Sync = new();

    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static AppState Load()
    {
        try
        {
            if (File.Exists(StatePath))
                return JsonSerializer.Deserialize<AppState>(File.ReadAllText(StatePath, Encoding.UTF8), Json) ?? new AppState();
        }
        catch (Exception ex)
        {
            Log("상태 파일을 읽지 못함: " + ex.Message);
            try { File.Copy(StatePath, StatePath + ".broken", true); } catch { }
        }
        return new AppState();
    }

    public static void Save(AppState state)
    {
        lock (Sync)
        {
            Directory.CreateDirectory(Dir);
            string tmp = StatePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(state, Json), Encoding.UTF8);
            File.Move(tmp, StatePath, true);
        }
    }

    public static void Log(string message)
    {
        try
        {
            lock (Sync)
            {
                Directory.CreateDirectory(Dir);
                File.AppendAllText(LogPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} | {message}{Environment.NewLine}", Encoding.UTF8);
            }
        }
        catch { /* 로그 실패는 무시 */ }
    }

    public static string LogFile => LogPath;
}
