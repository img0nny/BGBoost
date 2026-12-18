using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using BGBoost.Core;
using Microsoft.Win32;

namespace BGBoost.Tweaks;

/// <summary>
/// 배그(앱 ID 578080)의 Steam 오버레이 끄기. Steam이 켜져 있으면 종료할 때 설정을 덮어쓰므로 Steam 종료 후에 반영한다.
/// </summary>
public sealed class SteamOverlayTweak : Tweak
{
    public override string Id => "steam-overlay";
    public override string Name => "배그 Steam 오버레이 끄기";
    public override string Category => "배그";
    public override string Description => "게임 위에 그려지는 Steam 오버레이를 배그에서만 꺼서 프레임·입력 지연 부담을 줄입니다.";

    const string AppId = "578080";
    const string Key = "OverlayAppEnable";

    static bool SteamRunning()
    {
        var ps = Process.GetProcessesByName("steam");
        foreach (var p in ps) p.Dispose();
        return ps.Length > 0;
    }

    // 게임 중에는 Steam을 끌 수 없으므로 배그 종료 후 반영. Steam만 켜져 있으면 잠깐 껐다가 다시 켠다.
    public override string? BlockReason() => Pubg.IsRunning() ? "배그 종료 후 자동 반영 (Steam을 잠깐 재시작)" : null;

    static bool NeedsApply() => ConfigFiles().Any(f => Read(File.ReadAllText(f, Encoding.UTF8)) is (true, var v) && v != "0");

    protected override TweakResult ApplyCore(TweakContext ctx) =>
        FilesOverride == null && NeedsApply() ? AppControl.WithSteamClosed(() => ApplyInner(ctx)) : ApplyInner(ctx);

    protected override TweakResult RestoreCore(TweakContext ctx) =>
        FilesOverride == null && ctx.GetBackup(Id) != null ? AppControl.WithSteamClosed(() => RestoreInner(ctx)) : RestoreInner(ctx);

    public static List<string>? FilesOverride { get; set; }

    static IEnumerable<string> ConfigFiles()
    {
        if (FilesOverride != null) { foreach (var x in FilesOverride) yield return x; yield break; }
        string? steam = null;
        try { using var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"); steam = (k?.GetValue("SteamPath") as string)?.Replace('/', '\\'); } catch { }
        if (steam == null || !Directory.Exists(Path.Combine(steam, "userdata"))) yield break;
        foreach (var dir in Directory.GetDirectories(Path.Combine(steam, "userdata")))
        {
            var f = Path.Combine(dir, @"config\localconfig.vdf");
            if (File.Exists(f)) yield return f;
        }
    }

    /// <summary>배그 앱 블록의 {…} 범위 (플레이 기록이 있는 블록).</summary>
    static (int Open, int Close)? FindAppBlock(string text)
    {
        foreach (Match m in Regex.Matches(text, "\"" + AppId + "\"\\s*\\{"))
        {
            int open = m.Index + m.Length - 1, depth = 0;
            for (int i = open; i < text.Length; i++)
            {
                if (text[i] == '{') depth++;
                else if (text[i] == '}' && --depth == 0)
                {
                    string block = text[open..i];
                    if (block.Contains("\"LastPlayed\"") || block.Contains("\"Playtime\"")) return (open, i);
                    break;
                }
            }
        }
        return null;
    }

    static readonly Regex ValueRx = new("\"" + Key + "\"\\s+\"([^\"]*)\"");

    /// <summary>배그 블록에서 값 읽기. 블록이 없으면 (false, null).</summary>
    static (bool HasBlock, string? Value) Read(string text)
    {
        if (FindAppBlock(text) is not { } b) return (false, null);
        var m = ValueRx.Match(text, b.Open, b.Close - b.Open);
        return (true, m.Success ? m.Groups[1].Value : null);
    }

    static string Write(string text, string? value)
    {
        var (open, close) = FindAppBlock(text)!.Value;
        var m = ValueRx.Match(text, open, close - open);
        if (m.Success)
        {
            if (value == null)
            {
                int lineStart = text.LastIndexOf('\n', m.Index) + 1;
                int lineEnd = text.IndexOf('\n', m.Index);
                return text.Remove(lineStart, (lineEnd < 0 ? text.Length : lineEnd + 1) - lineStart);
            }
            return text.Remove(m.Groups[1].Index, m.Groups[1].Length).Insert(m.Groups[1].Index, value);
        }
        if (value == null) return text;
        // 블록 첫 줄의 들여쓰기를 따라 새 줄 추가
        int firstLine = text.IndexOf('\n', open) + 1;
        string indent = new(text.Skip(firstLine).TakeWhile(c => c == '\t').ToArray());
        string nl = text.Contains("\r\n") ? "\r\n" : "\n";
        return text.Insert(firstLine, $"{indent}\"{Key}\"\t\t\"{value}\"{nl}");
    }

    TweakResult ApplyInner(TweakContext ctx)
    {
        var files = ConfigFiles().ToList();
        if (files.Count == 0) return Result(TweakStatus.Skipped, "Steam 설정을 찾지 못함");
        var b = ctx.GetOrCreateBackup(Id);
        int changed = 0, found = 0;
        foreach (var f in files)
        {
            string text = File.ReadAllText(f, Encoding.UTF8);
            var (has, val) = Read(text);
            if (!has) continue;
            found++;
            if (val == "0") continue;
            b.TryAdd(f, val ?? "\u0000");
            ctx.Save();
            if (!File.Exists(f + ".bgboost.bak")) File.Copy(f, f + ".bgboost.bak");
            File.WriteAllText(f, Write(text, "0"), new UTF8Encoding(false));
            changed++;
        }
        if (found == 0) { if (b.Count == 0) ctx.RemoveBackup(Id); return Result(TweakStatus.Skipped, "Steam 계정에 배그 기록 없음"); }
        if (changed == 0) { if (b.Count == 0) ctx.RemoveBackup(Id); return Result(TweakStatus.AlreadyOk, "이미 꺼져 있음"); }
        return Result(TweakStatus.Applied);
    }

    TweakResult RestoreInner(TweakContext ctx)
    {
        var b = ctx.GetBackup(Id);
        if (b == null) return Result(TweakStatus.Skipped, "바꾼 값 없음");
        int restored = 0;
        foreach (var (f, orig) in b)
        {
            if (!File.Exists(f)) continue;
            string text = File.ReadAllText(f, Encoding.UTF8);
            var (has, val) = Read(text);
            if (!has || val != "0") continue; // Steam에서 직접 다시 켠 경우 유지
            File.WriteAllText(f, Write(text, orig == "\u0000" ? null : orig), new UTF8Encoding(false));
            restored++;
        }
        ctx.RemoveBackup(Id);
        return restored > 0 ? Result(TweakStatus.Restored) : Result(TweakStatus.Kept, "Steam에서 직접 바꾼 값 유지");
    }
}
