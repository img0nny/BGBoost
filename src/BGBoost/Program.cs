using System.Text;
using BGBoost.Checks;
using BGBoost.Core;
using BGBoost.UI;

namespace BGBoost;

internal static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        // 개발 확인용 (읽기 전용): --report <파일>, --snapshot <png> [tab]
        if (args.Length >= 2 && args[0] == "--report") return Report(args[1]);
        if (args.Length >= 2 && args[0] == "--nvread") return NvRead(args[1]);
        if (args.Length >= 2 && args[0] == "--selftest") return SelfTest(args[1]);

        bool snapshot = args.Length >= 2 && args[0] == "--snapshot";
        using var showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\BGBoost.Show");
        using var mutex = new Mutex(false, @"Local\BGBoost.SingleInstance");
        bool first;
        // 업데이트 직후에는 이전 프로세스가 끝날 때까지 잠깐 기다린다
        try { first = mutex.WaitOne(args.Contains("--updated") ? 20000 : 0); }
        catch (AbandonedMutexException) { first = true; }
        if (!first && !snapshot)
        {
            showSignal.Set(); // 이미 실행 중이면 그 창을 띄운다
            return 0;
        }

        ApplicationConfiguration.Initialize();
        if (snapshot) return Snapshot(Store.Load(), args[1], args.Length > 2 ? int.Parse(args[2]) : 0);

        if (args.Contains("--updated")) Updater.CleanupOld();
        bool tray = args.Contains("--tray");
        var form = new MainForm(Store.Load(), startHidden: tray);
        ThreadPool.RegisterWaitForSingleObject(showSignal, (_, _) => { try { form.BeginInvoke(form.ShowFromTray); } catch { } }, null, -1, false);
        Application.Run(form);
        return 0;
    }

    static int Report(string path)
    {
        var sb = new StringBuilder();
        sb.AppendLine("== 최적화 항목 (" + Engine.All.Count + ")");
        foreach (var t in Engine.All) sb.AppendLine($"- [{t.Category}] {t.Name}");
        sb.AppendLine("== 배그 경로: " + (Pubg.FindExe() ?? "(없음)") + " / 실행 중: " + Pubg.IsRunning());
        sb.AppendLine("== 시스템 점검");
        foreach (var c in SystemChecker.Run()) sb.AppendLine($"[{c.Level}] {c.Name}: {c.Detail}" + (c.Advice.Length > 0 ? " → " + c.Advice : ""));
        File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
        return 0;
    }

    /// <summary>실제 파일은 건드리지 않고 복사본으로 배그·Steam 설정 적용 → 복원 왕복 검증.</summary>
    static int SelfTest(string dir)
    {
        var sb = new StringBuilder();
        Directory.CreateDirectory(dir);
        Store.Dir = Path.Combine(dir, "store");
        Tweak.IgnoreBlocks = true;
        string gus = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"TslGame\Saved\Config\WindowsNoEditor\GameUserSettings.ini");
        string gusCopy = Path.Combine(dir, "GameUserSettings.ini");
        File.Copy(gus, gusCopy, true);
        // 테스트용으로 일부 값을 권장값이 아니게 바꿔 둔다
        string modified = File.ReadAllText(gusCopy).Replace("sg.ShadowQuality=0", "sg.ShadowQuality=3").Replace("bUseVSync=False", "bUseVSync=True").Replace("sg.AntiAliasingQuality=2", "sg.AntiAliasingQuality=0");
        File.WriteAllText(gusCopy, modified, new UTF8Encoding(false));
        byte[] gusBefore = File.ReadAllBytes(gusCopy);

        var steamCopies = new List<string>();
        string steam = ((Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")?.GetValue("SteamPath") as string) ?? "").Replace('/', '\\');
        int n = 0;
        foreach (var d in Directory.GetDirectories(Path.Combine(steam, "userdata")))
        {
            var f = Path.Combine(d, @"config\localconfig.vdf");
            if (!File.Exists(f)) continue;
            var copy = Path.Combine(dir, $"localconfig_{n++}.vdf");
            File.Copy(f, copy, true);
            steamCopies.Add(copy);
        }
        var steamBefore = steamCopies.Select(File.ReadAllBytes).ToList();
        Tweaks.PubgSettingsTweak.PathOverride = gusCopy;
        Tweaks.SteamOverlayTweak.FilesOverride = steamCopies;

        var state = new AppState();
        var ctx = new TweakContext(state);
        var pubg = new Tweaks.PubgSettingsTweak();
        var so = new Tweaks.SteamOverlayTweak();

        sb.AppendLine("[적용] " + pubg.Apply(ctx));
        sb.AppendLine("[적용] " + so.Apply(ctx));
        foreach (var line in File.ReadAllLines(gusCopy).Where(l => l.StartsWith("sg.") || l.StartsWith("bUseVSync") || l.StartsWith("bMotionBlur") || l.StartsWith("FullscreenMode") || l.StartsWith("PreferredFullscreenMode")))
            sb.AppendLine("   " + line);
        for (int i = 0; i < steamCopies.Count; i++)
        {
            string t = File.ReadAllText(steamCopies[i]);
            int idx = t.IndexOf("\"OverlayAppEnable\"");
            sb.AppendLine($"   steam[{i}] OverlayAppEnable: " + (idx < 0 ? "없음" : t.Substring(idx, 25).Replace("\t", " ")));
            int a = t.IndexOf("\"578080\"");
            if (a >= 0 && i == steamCopies.Count - 1) sb.AppendLine("   블록 시작:\n" + t.Substring(a, Math.Min(160, t.Length - a)));
        }
        sb.AppendLine("[재적용] " + pubg.Apply(ctx));
        sb.AppendLine("[복원] " + pubg.Restore(ctx));
        sb.AppendLine("[복원] " + so.Restore(ctx));
        sb.AppendLine("배그 설정 파일 원본과 동일: " + File.ReadAllBytes(gusCopy).SequenceEqual(gusBefore));
        for (int i = 0; i < steamCopies.Count; i++)
            sb.AppendLine($"Steam 설정[{i}] 원본과 동일: " + File.ReadAllBytes(steamCopies[i]).SequenceEqual(steamBefore[i]));
        sb.AppendLine("남은 백업: " + state.Backups.Count);

        sb.AppendLine();
        sb.AppendLine("== 메모리 안내");
        foreach (var c in SystemChecker.Run().Where(c => c.Guide.Length > 0)) { sb.AppendLine(c.Name + ": " + c.Detail); sb.AppendLine(c.Guide); }
        File.WriteAllText(Path.Combine(dir, "selftest.txt"), sb.ToString(), Encoding.UTF8);
        return 0;
    }

    static int NvRead(string path)
    {
        var sb = new StringBuilder();
        try
        {
            sb.AppendLine("NvAPI 사용 가능: " + NvApi.Available);
            using var nv = new NvApi();
            var prof = nv.FindProfileForExe("TslGame.exe");
            sb.AppendLine("배그 프로필: " + (prof == IntPtr.Zero ? "없음" : "찾음"));
            if (prof != IntPtr.Zero)
                foreach (var s in nv.EnumSettings(prof))
                    sb.AppendLine($"{(s.IsPredefined ? "  기본" : "★사용자")} 0x{s.Id:X8} type={s.Type} loc={s.Location} 값=0x{s.Value:X} (기본값 0x{s.PredefinedValue:X}) {s.Name}");
        }
        catch (Exception ex) { sb.AppendLine("오류: " + ex.Message); }
        File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
        return 0;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

    static int Snapshot(AppState state, string png, int tab)
    {
        using var f = new MainForm(state, preview: true) { StartPosition = FormStartPosition.Manual, Location = new Point(-4000, -4000), ShowInTaskbar = false };
        f.Show();
        var until = DateTime.Now.AddSeconds(tab switch { 0 => 12, 2 => 30, 5 => 25, _ => 5 });
        _ = f.SelectPageAsync(tab);
        if (Environment.GetEnvironmentVariable("BGBOOST_SCROLL") is { } sc) f.ScrollTweaks(int.Parse(sc));
        while (DateTime.Now < until) { Application.DoEvents(); Thread.Sleep(30); }
        if (Environment.GetEnvironmentVariable("BGBOOST_OVERLAY") != null)
        {
            f.DemoScanOverlay();
            for (int i = 0; i < 40; i++) { Application.DoEvents(); Thread.Sleep(30); }
        }
        using var bmp = new Bitmap(f.Width, f.Height);
        using (var gr = Graphics.FromImage(bmp))
        {
            var hdc = gr.GetHdc();
            bool ok = PrintWindow(f.Handle, hdc, 2);
            gr.ReleaseHdc(hdc);
            if (!ok) f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
        }
        bmp.Save(png, System.Drawing.Imaging.ImageFormat.Png);
        return 0;
    }
}
