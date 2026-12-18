using System.Globalization;
using System.Text;
using BGBoost.Core;

namespace BGBoost.Tweaks;

/// <summary>
/// 배그 인게임 그래픽 설정(GameUserSettings.ini)을 경쟁전 권장값으로. 게임 메뉴에서 바꾸는 것과 같은 값만 쓴다.
/// 게임이 실행 중이면 종료할 때 파일을 덮어쓰므로, 종료 후에 반영한다.
/// </summary>
public sealed class PubgSettingsTweak : Tweak
{
    public override string Id => "pubg-settings";
    public override string Name => "배그 그래픽 설정 권장값";
    public override string Category => "배그";
    public override string Description => "그림자·포스트 프로세싱·이펙트·나무 매우 낮음, 렌더링 스케일 100, 안티앨리어싱 중간 이상, 수직 동기화·모션 블러 끄기, 전체 화면. (NVIDIA Reflex·DX 모드는 게임이 PC에 저장하지 않아 게임 안에서 한 번만 설정: Reflex 켜짐+부스트 권장)";

    public static string? PathOverride { get; set; }
    static string FilePath => PathOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        @"TslGame\Saved\Config\WindowsNoEditor\GameUserSettings.ini");

    const string Scal = "ScalabilityGroups";
    const string Tsl = "/Script/TslGame.TslGameUserSettings";

    // (섹션, 키, 현재값 → 바꿀 값 또는 null(그대로))
    static readonly (string Section, string Key, string Label, Func<string?, string?> Want)[] Rules =
    {
        (Scal, "sg.ResolutionQuality", "렌더링 스케일 100", cur => Num(cur) == 100 ? null : "100.000000"),
        (Scal, "sg.ShadowQuality", "그림자 매우 낮음", cur => Num(cur) == 0 ? null : "0"),
        (Scal, "sg.PostProcessQuality", "포스트 프로세싱 매우 낮음", cur => Num(cur) == 0 ? null : "0"),
        (Scal, "sg.EffectsQuality", "이펙트 매우 낮음", cur => Num(cur) == 0 ? null : "0"),
        (Scal, "sg.FoliageQuality", "나무 매우 낮음", cur => Num(cur) == 0 ? null : "0"),
        (Scal, "sg.AntiAliasingQuality", "안티앨리어싱 중간", cur => Num(cur) is { } v && v >= 2 ? null : "2"),
        (Tsl, "bUseVSync", "수직 동기화 끄기", cur => IsFalse(cur) ? null : "False"),
        (Tsl, "bMotionBlur", "모션 블러 끄기", cur => IsFalse(cur) ? null : "False"),
        (Tsl, "FullscreenMode", "전체 화면", cur => Num(cur) == 0 ? null : "0"),
        (Tsl, "PreferredFullscreenMode", "", cur => Num(cur) == 0 ? null : "0"),
    };

    static double? Num(string? s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;
    static bool IsFalse(string? s) => string.Equals(s, "False", StringComparison.OrdinalIgnoreCase);

    public override string? BlockReason() => Pubg.IsRunning() ? "배그 종료 후 자동 반영 (게임이 종료하면서 설정을 덮어씀)" : null;

    // ── 간단한 INI 편집 (원래 줄 순서·줄바꿈 유지) ──
    sealed class Ini
    {
        public readonly List<string> Lines;
        public Ini(string text) { Lines = text.Split("\r\n").ToList(); }
        public override string ToString() => string.Join("\r\n", Lines);

        (int Start, int End) Section(string name)
        {
            int start = Lines.FindIndex(l => l.Trim() == "[" + name + "]");
            if (start < 0) return (-1, -1);
            int end = Lines.FindIndex(start + 1, l => l.TrimStart().StartsWith("["));
            return (start, end < 0 ? Lines.Count : end);
        }

        public string? Get(string section, string key)
        {
            var (s, e) = Section(section);
            for (int i = s + 1; s >= 0 && i < e; i++)
                if (Lines[i].StartsWith(key + "=")) return Lines[i][(key.Length + 1)..];
            return null;
        }

        public void Set(string section, string key, string? value)
        {
            var (s, e) = Section(section);
            if (s < 0) throw new InvalidDataException("설정 파일에 [" + section + "] 섹션이 없음");
            for (int i = s + 1; i < e; i++)
                if (Lines[i].StartsWith(key + "="))
                {
                    if (value == null) Lines.RemoveAt(i); else Lines[i] = key + "=" + value;
                    return;
                }
            if (value == null) return;
            int insert = e;
            while (insert > s + 1 && Lines[insert - 1].Trim().Length == 0) insert--; // 섹션 끝 빈 줄 앞에
            Lines.Insert(insert, key + "=" + value);
        }
    }

    static void WriteFile(string path, Ini ini)
    {
        string tmp = path + ".bgboost.tmp";
        File.WriteAllText(tmp, ini.ToString(), new UTF8Encoding(false));
        File.Move(tmp, path, true);
    }

    protected override TweakResult ApplyCore(TweakContext ctx)
    {
        string path = FilePath;
        if (!File.Exists(path)) return Result(TweakStatus.Skipped, "배그 설정 파일 없음 (배그를 한 번 실행하면 생성됨)");
        var ini = new Ini(File.ReadAllText(path, Encoding.UTF8));

        var b = ctx.GetOrCreateBackup(Id);
        var labels = new List<string>();
        int changes = 0;
        foreach (var r in Rules)
        {
            string? cur = ini.Get(r.Section, r.Key);
            string? want = r.Want(cur);
            if (want == null) continue;
            b.TryAdd(r.Key, cur ?? "\u0000"); // \0 = 원래 줄이 없었음
            b[r.Key + ".applied"] = want;
            ini.Set(r.Section, r.Key, want);
            changes++;
            if (r.Label.Length > 0) labels.Add(r.Label);
        }
        if (changes == 0)
        {
            if (b.Count == 0) ctx.RemoveBackup(Id);
            return Result(TweakStatus.AlreadyOk, "이미 권장 설정");
        }

        string bak = path + ".bgboost.bak";
        if (!File.Exists(bak)) File.Copy(path, bak);
        ctx.Save();
        WriteFile(path, ini);
        return Result(TweakStatus.Applied, labels.Count > 0 ? string.Join(", ", labels) : "전체 화면");
    }

    protected override TweakResult RestoreCore(TweakContext ctx)
    {
        var b = ctx.GetBackup(Id);
        if (b == null) return Result(TweakStatus.Skipped, "바꾼 값 없음");
        string path = FilePath;
        if (!File.Exists(path)) { ctx.RemoveBackup(Id); return Result(TweakStatus.Skipped, "배그 설정 파일 없음"); }
        var ini = new Ini(File.ReadAllText(path, Encoding.UTF8));
        int restored = 0, kept = 0;
        foreach (var r in Rules)
        {
            if (!b.TryGetValue(r.Key, out var orig) || !b.TryGetValue(r.Key + ".applied", out var applied)) continue;
            if (ini.Get(r.Section, r.Key) == applied) { ini.Set(r.Section, r.Key, orig == "\u0000" ? null : orig); restored++; }
            else kept++; // 게임 안에서 사용자가 다시 바꾼 값은 유지
        }
        if (restored > 0) WriteFile(path, ini);
        ctx.RemoveBackup(Id);
        return restored > 0 ? Result(TweakStatus.Restored, kept > 0 ? $"게임에서 직접 바꾼 {kept}개는 유지" : "") : Result(TweakStatus.Kept, "게임에서 직접 바꾼 값 유지");
    }
}
