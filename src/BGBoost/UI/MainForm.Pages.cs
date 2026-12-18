using BGBoost.Checks;
using BGBoost.Core;

namespace BGBoost.UI;

internal sealed partial class MainForm
{
    // ═════════════════════════ 대시보드

    readonly RingCard _ringApplied = new("", "적용된 최적화 항목");
    readonly RingCard _ringLast = new("", "마지막 최적화");
    readonly RingCard _ringDisk = new("", "시스템 드라이브 여유 공간");
    readonly InfoCard _cardAv = new("", "실시간 보호", Theme.On, "보안");
    readonly InfoCard _cardCount = new("", "총 최적화 적용 횟수", Theme.Accent, "성능");
    readonly InfoCard _cardCleaned = new("\uE74D", "확보한 디스크 공간", Theme.Info, "정리");
    readonly SysInfoCard _sysCard = new();
    SysInfo? _sysInfo;

    Panel BuildDashboard()
    {
        var p = NewPage();
        int w3 = (CW - 32) / 3;
        var rings = new Card[] { _ringApplied, _ringLast, _ringDisk };
        var infos = new Card[] { _cardAv, _cardCount, _cardCleaned };
        for (int i = 0; i < 3; i++)
        {
            rings[i].Bounds = new Rectangle(i * (w3 + 16), 0, w3, 248);
            infos[i].Bounds = new Rectangle(i * (w3 + 16), 264, w3, 104);
        }
        _ringApplied.Cursor = _cardCount.Cursor = Cursors.Hand;
        _ringApplied.Click += async (_, _) => await SelectPageAsync(1);
        _ringDisk.Cursor = _cardCleaned.Cursor = Cursors.Hand;
        _ringDisk.Click += async (_, _) => await SelectPageAsync(2);
        _cardCleaned.Click += async (_, _) => await SelectPageAsync(2);
        _cardAv.Cursor = Cursors.Hand;
        _cardAv.Click += async (_, _) => await SelectPageAsync(4);
        _sysCard.Bounds = new Rectangle(0, 384, CW, PH - 384);
        p.Controls.AddRange(rings);
        p.Controls.AddRange(infos);
        p.Controls.Add(_sysCard);
        return p;
    }

    async Task LoadSysInfoAsync()
    {
        _sysInfo = await Task.Run(SysInfo.Read);
        _sysCard.Set(_sysInfo);
        RefreshDashboard(Counts().Done, Counts().Total);
    }

    void RefreshDashboard(int done, int total)
    {
        if (_state.Enabled)
        {
            float pct = total == 0 ? 1 : (float)done / total;
            _ringApplied.Set($"{done} / {total}", $"{pct * 100:0}%", pct, "고른 최적화 항목 중 적용된 비율", Theme.Accent);
        }
        else _ringApplied.Set("OFF", "최적화 꺼짐", 0, "오른쪽 위 BOOST 버튼으로 켜기", Theme.SubText);

        if (_state.LastChanged is { } last && _state.Enabled)
        {
            int days = (int)(DateTime.Today - last.Date).TotalDays;
            _ringLast.Set($"{days}일 전", last.ToString("yyyy-MM-dd"), Math.Max(0.04f, 1f - days / 30f), "마지막으로 최적화를 맞춘 날", days > 14 ? Theme.Warn : Theme.Accent);
        }
        else _ringLast.Set("-", "기록 없음", 0, "마지막으로 최적화를 맞춘 날");

        var (tot, free) = SysInfo.SystemDrive();
        if (tot > 0)
        {
            float f = (float)free / tot;
            _ringDisk.Set($"{f * 100:0}%", $"{free / (double)(1L << 30):0} / {tot / (double)(1L << 30):0} GB", f,
                Path.GetPathRoot(Environment.SystemDirectory)!.TrimEnd('\\') + " 드라이브 남은 공간", f < 0.1f ? Theme.Bad : f < 0.2f ? Theme.Warn : Theme.Info);
        }

        if (_sysInfo == null) _cardAv.Set("확인 중...", "백신 상태를 읽는 중", Theme.SubText);
        else if (_sysInfo.AvOn) _cardAv.Set("활성화됨", _sysInfo.AvName + " 사용 중", Theme.On);
        else _cardAv.Set("꺼짐", _sysInfo.AvKnown ? _sysInfo.AvName + " 꺼짐 · 눌러서 확인" : "실시간 보호 백신 없음", Theme.Bad);
        _cardCount.Set($"{_state.OptimizeCount}회", "설치 이후 최적화를 적용한 횟수", Theme.Accent);
        _cardCleaned.Set(SysInfo.Size(_state.CleanedBytes), "파일 정리로 지금까지 확보한 공간", Theme.Info);
    }

    /// <summary>시스템 정보 표.</summary>
    sealed class SysInfoCard : Card
    {
        (string Glyph, string Label, string Value)[] _rows =
        {
            ("", "프로세서", "읽는 중..."), ("", "그래픽카드", ""), ("", "메모리", ""),
            ("", "메인보드", ""), ("", "운영 체제", ""), ("", "저장 장치", ""),
        };

        public void Set(SysInfo s)
        {
            _rows = new[]
            {
                ("", "프로세서", s.Cpu), ("", "그래픽카드", s.Gpu), ("", "메모리", s.RamGB > 0 ? $"{s.RamGB:0} GB" : ""),
                ("", "메인보드", s.Board), ("", "운영 체제", s.Os), ("", "저장 장치", s.Disk),
            };
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            TextRenderer.DrawText(g, "시스템 정보", Theme.F(11f, FontStyle.Bold), new Point(22, 16), Theme.Text, TextFormatFlags.NoPrefix);
            int rowH = Math.Min(32, (Height - 58) / _rows.Length);
            using var pen = new Pen(Theme.Line);
            using var icon = Theme.Glyph(10f);
            using var label = Theme.F(9f);
            using var value = Theme.F(9f, FontStyle.Bold);
            for (int i = 0; i < _rows.Length; i++)
            {
                int y = 50 + i * rowH;
                TextRenderer.DrawText(g, _rows[i].Glyph, icon, new Rectangle(22, y, 24, rowH), Theme.Accent, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, _rows[i].Label, label, new Rectangle(52, y, 120, rowH), Theme.SubText, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, _rows[i].Value, value, new Rectangle(190, y, Width - 210, rowH), Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                if (i < _rows.Length - 1) g.DrawLine(pen, 22, y + rowH, Width - 22, y + rowH);
            }
        }
    }

    // ═════════════════════════ 파일 정리

    readonly InfoCard _cleanTotal = new("", "정리 가능 용량", Theme.Accent);
    readonly InfoCard _cleanLast = new("", "마지막 스캔", Theme.Info);
    readonly InfoCard _cleanSum = new("", "누적 정리 용량", Theme.On);
    readonly InfoCard _cleanState = new("", "현재 상태", Theme.SubText);
    readonly ToggleList _cleanList = new() { RowHeight = 54, RightWidth = 86 };
    readonly DriveCard _driveCard = new();
    readonly FlatButton _btnCleanScan = new("정크 파일 스캔", "", primary: true);
    readonly FlatButton _btnClean = new("선택 파일 정리", "");
    readonly Dictionary<string, bool> _cleanOn = Cleaner.All.ToDictionary(c => c.Id, c => c.Default);
    readonly Dictionary<string, long> _cleanSizes = new();
    bool _cleanScanned, _cleaning;

    Panel BuildCleanPage()
    {
        var p = NewPage();
        int w4 = (CW - 48) / 4;
        var tops = new[] { _cleanTotal, _cleanLast, _cleanSum, _cleanState };
        for (int i = 0; i < 4; i++) tops[i].Bounds = new Rectangle(i * (w4 + 16), 0, w4, 80);

        const int leftW = 500;
        var listCard = new Card { Bounds = new Rectangle(0, 96, leftW, PH - 96) };
        _cleanList.Bounds = new Rectangle(14, 52, leftW - 24, listCard.Height - 66);
        _cleanList.Toggled += (i, on) => { _cleanOn[Cleaner.All[i].Id] = on; RefreshCleanList(); };
        listCard.Controls.AddRange(new Control[] { CardText.Title("정리 항목", new Point(20, 16)), _cleanList });

        int rx = leftW + 16, rw = CW - rx;
        _driveCard.Bounds = new Rectangle(rx, 96, rw, 150);

        var quick = new Card { Bounds = new Rectangle(rx, 262, rw, 162) };
        _btnCleanScan.Bounds = new Rectangle(18, 52, rw - 36, 42);
        _btnClean.Bounds = new Rectangle(18, 104, rw - 36, 42);
        _btnCleanScan.Click += async (_, _) => await ScanJunkAsync();
        _btnClean.Click += async (_, _) => await CleanAsync();
        quick.Controls.AddRange(new Control[] { CardText.Title("빠른 작업", new Point(20, 16)), _btnCleanScan, _btnClean });

        var dup = new Card { Bounds = new Rectangle(rx, 440, rw, PH - 440) };
        var dupText = new Label { Text = "같은 파일이 여러 번 저장돼 있으면 찾아서 정리합니다.", ForeColor = Theme.SubText, BackColor = Theme.Panel, Bounds = new Rectangle(20, 46, rw - 40, 36) };
        var dupBtn = new FlatButton("중복 파일 검사", "") { Tint = Color.FromArgb(180, 130, 255), Bounds = new Rectangle(18, dup.Height - 60, rw - 36, 42) };
        dupBtn.Click += (_, _) =>
        {
            using var d = new DuplicateDialog { TopMost = TopMost };
            d.ShowDialog(this);
            _driveCard.Refresh();
            RefreshAll();
        };
        dup.Controls.AddRange(new Control[] { CardText.Title("중복 파일 검사", new Point(20, 16)), dupText, dupBtn });

        p.Controls.AddRange(tops);
        p.Controls.AddRange(new Control[] { listCard, _driveCard, quick, dup });
        RefreshCleanList();
        return p;
    }

    void RefreshCleanList()
    {
        _cleanList.SetRows(Cleaner.All.Select(c =>
        {
            string size = _cleanSizes.TryGetValue(c.Id, out var s) ? (s > 0 ? SysInfo.Size(s) : "없음") : _cleaning ? "정리 중..." : "--";
            return new ToggleList.Row(c.Icon, null, c.Name, c.Description, size, s > 100L << 20 ? Theme.Accent : Theme.SubText, On: _cleanOn[c.Id]);
        }));
        long sel = Cleaner.All.Where(c => _cleanOn[c.Id]).Sum(c => _cleanSizes.GetValueOrDefault(c.Id));
        _cleanTotal.Set(_cleanScanned ? SysInfo.Size(sel) : "--", _cleanScanned ? "선택한 항목 기준" : "스캔을 눌러 확인", Theme.Accent);
        _cleanLast.Set(_state.LastCleanScan is { } t ? Ago(t) : "없음", _state.LastCleanScan?.ToString("M월 d일 HH:mm") ?? "", Theme.Info);
        _cleanSum.Set(SysInfo.Size(_state.CleanedBytes), "지금까지 확보한 공간", Theme.On);
        _btnClean.Enabled = _cleanScanned && sel > 0 && !_cleaning;
    }

    static string Ago(DateTime t)
    {
        var d = DateTime.Now - t;
        return d.TotalMinutes < 1 ? "방금" : d.TotalHours < 1 ? $"{(int)d.TotalMinutes}분 전" : d.TotalDays < 1 ? $"{(int)d.TotalHours}시간 전" : $"{(int)d.TotalDays}일 전";
    }

    async Task ScanJunkAsync()
    {
        if (_cleaning) return;
        _cleaning = true;
        _cleanSizes.Clear();
        _cleanList.Busy = true;
        _btnCleanScan.Enabled = false;
        _cleanState.Set("스캔 중", "파일 크기를 세는 중...", Theme.Accent);
        RefreshCleanList();
        try
        {
            foreach (var c in Cleaner.All)
            {
                _cleanSizes[c.Id] = await Task.Run(() => Cleaner.Measure(c));
                RefreshCleanList();
            }
            _cleanScanned = true;
            _state.LastCleanScan = DateTime.Now;
            if (!_preview) Store.Save(_state);
            _cleanState.Set("스캔 완료", "정리할 항목을 고르세요", Theme.On);
        }
        finally
        {
            _cleaning = false;
            _cleanList.Busy = false;
            _btnCleanScan.Enabled = true;
            RefreshCleanList();
        }
    }

    async Task CleanAsync()
    {
        var sel = Cleaner.All.Where(c => _cleanOn[c.Id] && _cleanSizes.GetValueOrDefault(c.Id) > 0).ToList();
        if (sel.Count == 0) return;
        long est = sel.Sum(c => _cleanSizes[c.Id]);
        if (MessageBox.Show(this, $"선택한 {sel.Count}개 항목 ({SysInfo.Size(est)})을 정리할까요?\n\n" + string.Join("\n", sel.Select(c => "· " + c.Name)) +
                                  "\n\n사용 중인 파일은 건너뜁니다. 휴지통은 되살릴 수 없습니다.", "파일 정리", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        _cleaning = true;
        _cleanList.Busy = true;
        _btnCleanScan.Enabled = _btnClean.Enabled = false;
        long freed = 0;
        try
        {
            foreach (var c in sel)
            {
                _cleanState.Set("정리 중", c.Name, Theme.Accent);
                freed += await Task.Run(() => Cleaner.Clean(c));
            }
            _state.CleanedBytes += freed;
            Store.Save(_state);
        }
        finally
        {
            _cleaning = false;
            _cleanList.Busy = false;
        }
        _driveCard.Refresh();
        await ScanJunkAsync();
        _cleanState.Set("정리 완료", SysInfo.Size(freed) + " 확보", Theme.On);
        RefreshAll();
    }

    /// <summary>드라이브 사용량 카드.</summary>
    sealed class DriveCard : Card
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            string root = Path.GetPathRoot(Environment.SystemDirectory)!;
            var (total, free) = SysInfo.SystemDrive();
            string fs = "";
            try { fs = new DriveInfo(root).DriveFormat; } catch { }
            TextRenderer.DrawText(g, "드라이브 사용량", Theme.F(11f, FontStyle.Bold), new Point(20, 16), Theme.Text, TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, root.TrimEnd('\\') + "  " + fs, Theme.F(10f, FontStyle.Bold), new Point(20, 50), Theme.Accent, TextFormatFlags.NoPrefix);
            float used = total == 0 ? 0 : 1f - (float)free / total;
            TextRenderer.DrawText(g, $"{used * 100:0}% 사용", Theme.F(9.5f, FontStyle.Bold), new Rectangle(0, 50, Width - 20, 22), Theme.Info, TextFormatFlags.Right | TextFormatFlags.NoPrefix);
            var bar = new RectangleF(20, 82, Width - 40, 10);
            Theme.FillRound(g, Theme.Line, bar, 5);
            Theme.FillRound(g, used > 0.9f ? Theme.Bad : used > 0.8f ? Theme.Warn : Theme.Info, bar with { Width = Math.Max(10, bar.Width * used) }, 5);
            TextRenderer.DrawText(g, $"여유 {SysInfo.Size(free)}  /  전체 {SysInfo.Size(total)}", Theme.F(8.5f), new Point(20, 104), Theme.SubText, TextFormatFlags.NoPrefix);
        }
    }

    // ═════════════════════════ 시작 프로그램

    readonly InfoCard _stAll = new("", "전체 시작 프로그램", Theme.Info);
    readonly InfoCard _stOn = new("", "사용 중", Theme.On);
    readonly InfoCard _stOff = new("", "사용 안 함", Theme.Bad);
    readonly ToggleList _stList = new() { RowHeight = 56, RightWidth = 72, Right2Width = 70 };
    readonly FlatButton _delayZero = new("0초 (지연 없음)") { Radius = 16 };
    readonly FlatButton _delayDefault = new("Windows 기본") { Radius = 16 };
    List<StartupManager.Entry> _startup = new();
    readonly Dictionary<string, Image?> _stIcons = new();

    Panel BuildStartupPage()
    {
        var p = NewPage();
        int w3 = (CW - 32) / 3;
        var tops = new[] { _stAll, _stOn, _stOff };
        for (int i = 0; i < 3; i++) tops[i].Bounds = new Rectangle(i * (w3 + 16), 0, w3, 84);

        var card = new Card { Bounds = new Rectangle(0, 100, CW, PH - 100 - 96) };
        var head = new Label { Text = "상태                영향", ForeColor = Theme.SubText, BackColor = Theme.Panel, Font = Theme.F(8.5f, FontStyle.Bold), AutoSize = true };
        head.Location = new Point(CW - 304, 22);
        var head2 = new Label { Text = "켜기 · 삭제", ForeColor = Theme.SubText, BackColor = Theme.Panel, Font = Theme.F(8.5f, FontStyle.Bold), AutoSize = true, Location = new Point(CW - 110, 22) };
        _stList.Bounds = new Rectangle(14, 52, CW - 28, card.Height - 64);
        _stList.Toggled += async (i, on) => await StartupToggleAsync(i, on);
        _stList.DeleteClicked += async i => await StartupDeleteAsync(i);
        card.Controls.AddRange(new Control[] { CardText.Title("시작 프로그램 관리", new Point(20, 16)), head, head2, _stList });

        var extra = new Card { Bounds = new Rectangle(0, PH - 80, CW, 80) };
        var t1 = new Label { Text = "시작 지연 시간", Font = Theme.F(10f, FontStyle.Bold), BackColor = Theme.Panel, AutoSize = true, Location = new Point(22, 16) };
        var t2 = new Label { Text = "로그인 후 시작 프로그램을 일부러 늦게 켜는 대기 시간입니다. 0초면 바로 켜집니다.", ForeColor = Theme.SubText, BackColor = Theme.Panel, AutoSize = true, Location = new Point(22, 44) };
        _delayZero.Bounds = new Rectangle(CW - 300, 22, 150, 36);
        _delayDefault.Bounds = new Rectangle(CW - 142, 22, 120, 36);
        _delayZero.TextFont = _delayDefault.TextFont = Theme.F(9f, FontStyle.Bold);
        var delayTweak = Engine.All.First(t => t.Id == "startup-delay");
        _delayZero.Click += async (_, _) => { if (!Engine.IsSelected(_state, delayTweak)) await ToggleAsync(delayTweak, true); SyncDelay(); };
        _delayDefault.Click += async (_, _) => { if (Engine.IsSelected(_state, delayTweak)) await ToggleAsync(delayTweak, false); SyncDelay(); };
        SyncDelay();
        extra.Controls.AddRange(new Control[] { t1, t2, _delayZero, _delayDefault });

        p.Controls.AddRange(tops);
        p.Controls.AddRange(new Control[] { card, extra });
        return p;
    }

    async Task LoadStartupAsync()
    {
        _startup = await Task.Run(StartupManager.List);
        foreach (var e in _startup.Where(e => !_stIcons.ContainsKey(e.ExePath)))
            _stIcons[e.ExePath] = StartupManager.IconFor(e)?.ToBitmap();
        int on = _startup.Count(e => e.Enabled);
        _stAll.Set($"{_startup.Count}개", "부팅 때 실행되도록 등록된 프로그램", Theme.Info);
        _stOn.Set($"{on}개", "지금 사용 중", Theme.On);
        _stOff.Set($"{_startup.Count - on}개", "꺼 둔 프로그램", Theme.Bad);
        _stList.SetRows(_startup.Select(e => new ToggleList.Row("", _stIcons.GetValueOrDefault(e.ExePath), e.Name, $"{e.Where} · {e.Command}",
            e.Enabled ? "사용 중" : "사용 안 함", e.Enabled ? Theme.On : Theme.SubText,
            e.Impact, e.Impact switch { "높음" => Theme.Bad, "중간" => Theme.Warn, "낮음" => Theme.On, _ => Theme.SubText },
            On: e.Enabled, Deletable: true)));
        SyncDelay();
    }

    void SyncDelay()
    {
        bool zero = Engine.IsSelected(_state, Engine.All.First(t => t.Id == "startup-delay"));
        _delayZero.Primary = zero; _delayDefault.Primary = !zero;
        _delayZero.Invalidate(); _delayDefault.Invalidate();
    }

    async Task StartupToggleAsync(int i, bool on)
    {
        if (_preview || i >= _startup.Count) return;
        var e = _startup[i];
        try { await Task.Run(() => StartupManager.SetEnabled(e, on)); }
        catch (Exception ex) { MessageBox.Show(this, "바꾸지 못했습니다.\n" + ex.Message, "시작 프로그램", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        await LoadStartupAsync();
    }

    async Task StartupDeleteAsync(int i)
    {
        if (_preview || i >= _startup.Count) return;
        var e = _startup[i];
        if (MessageBox.Show(this, $"'{e.Name}'을(를) 시작 프로그램 목록에서 지울까요?\n\n{e.Command}\n\n프로그램 자체는 지워지지 않습니다. 잠시 끄기만 하려면 스위치를 쓰세요.\n(지운 기록은 BG Boost 기록 폴더의 startup-removed.json에 남습니다)",
                "시작 프로그램 삭제", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        try { await Task.Run(() => StartupManager.Remove(e)); }
        catch (Exception ex) { MessageBox.Show(this, "지우지 못했습니다.\n" + ex.Message, "시작 프로그램", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        await LoadStartupAsync();
    }

    // ═════════════════════════ 시스템 검사

    readonly ScanHero _scanHero = new();
    readonly FlatButton _btnScan = new("검사 실행", "", primary: true);
    readonly CheckBox _autoFix = new();
    readonly ToggleList _scanItems = new() { RowHeight = 44, RightWidth = 64 };
    readonly SummaryCard _scanSummary = new();
    readonly ResultList _scanAdvice = new();
    readonly Dictionary<string, bool> _scanOn = Scanner.Items.ToDictionary(i => i.Id, _ => true);
    List<CheckResult> _scanResults = new();
    bool _scanning, _fullScanDone;

    Panel BuildScanPage()
    {
        var p = NewPage();
        var top = new Card { Bounds = new Rectangle(0, 0, CW, 300) };
        _scanHero.Bounds = new Rectangle(10, 10, 320, 220);
        _scanHero.BackColor = Theme.Panel;
        _btnScan.Bounds = new Rectangle(80, 228, 180, 40);
        _btnScan.Click += async (_, _) => await RunScanAsync();
        StyleCheck(_autoFix, "알려진 문제 자동 수정", new Point(96, 272));
        _autoFix.Font = Theme.F(8.5f);
        _autoFix.ForeColor = Theme.SubText;
        _autoFix.Checked = true;
        var div = new Panel { BackColor = Theme.Line, Bounds = new Rectangle(340, 20, 1, 260) };
        _scanItems.Bounds = new Rectangle(356, 48, CW - 372, 240);
        _scanItems.Toggled += (i, on) => { _scanOn[Scanner.Items[i].Id] = on; RefreshScanSummary(); };
        top.Controls.AddRange(new Control[] { _scanHero, _btnScan, _autoFix, div, CardText.Title("검사 항목", new Point(358, 14)), _scanItems });

        _scanSummary.Bounds = new Rectangle(0, 316, CW, 92);

        var adv = new Card { Bounds = new Rectangle(0, 424, CW, PH - 424) };
        _scanAdvice.BackColor = Theme.Panel;
        _scanAdvice.Bounds = new Rectangle(8, 46, CW - 16, adv.Height - 54);
        _scanAdvice.HandleCreated += (_, _) => Theme.DarkScrollbars(_scanAdvice);
        _scanAdvice.RowClicked += ShowGuide;
        adv.Controls.AddRange(new Control[] { CardText.Title("권장 사항", new Point(20, 14)), _scanAdvice });

        p.Controls.AddRange(new Control[] { top, _scanSummary, adv });
        return p;
    }

    /// <summary>시작할 때 빠른 하드웨어 점검만 미리 해 둔다 (오래 걸리는 검사는 버튼을 눌렀을 때만).</summary>
    async Task LoadHardwareChecksAsync()
    {
        if (_fullScanDone) return;
        try
        {
            var hw = await Task.Run(SystemChecker.Run);
            if (!_fullScanDone) _scanResults = hw.Select(c => c with { Name = "하드웨어 · " + c.Name }).ToList();
        }
        catch { }
        RefreshScanSummary();
    }

    static string ItemOf(CheckResult r) => r.Name switch
    {
        "시스템 파일 무결성" => "sfc",
        "Windows 이미지 상태" => "dism",
        "디스크 오류" => "chkdsk",
        "실시간 보호" or "방화벽" or "사용자 계정 컨트롤" => "security",
        "개인정보 설정" => "privacy",
        "드라이버 상태" => "drivers",
        "시작 프로그램" => "startup",
        "불필요한 파일" => "junk",
        "드라이브 여유 공간" => "space",
        _ when r.Name.StartsWith("하드웨어") => "hardware",
        _ => "",
    };

    static (Color, string) LevelStyle(CheckLevel l) => l switch
    {
        CheckLevel.Ok => (Theme.On, "정상"),
        CheckLevel.Warn => (Theme.Warn, "주의"),
        CheckLevel.Bad => (Theme.Bad, "위험"),
        _ => (Theme.Info, "안내"),
    };

    void RefreshScanSummary()
    {
        var byItem = _scanResults.GroupBy(ItemOf).ToDictionary(g => g.Key, g => g.Max(r => r.Level switch { CheckLevel.Bad => 3, CheckLevel.Warn => 2, CheckLevel.Info => 1, _ => 0 }));
        _scanItems.SetRows(Scanner.Items.Select(it =>
        {
            string st = "미검사"; Color c = Theme.Dim;
            if (byItem.TryGetValue(it.Id, out var lv) && (_fullScanDone || it.Id == "hardware"))
                (c, st) = lv switch { 3 => (Theme.Bad, "위험"), 2 => (Theme.Warn, "주의"), 1 => (Theme.Info, "안내"), _ => (Theme.On, "정상") };
            return new ToggleList.Row(it.Icon, null, it.Name, "", st, c, On: _scanOn[it.Id]);
        }));

        int ok = _scanResults.Count(r => r.Level == CheckLevel.Ok);
        int warn = _scanResults.Count(r => r.Level is CheckLevel.Warn or CheckLevel.Info);
        int bad = _scanResults.Count(r => r.Level == CheckLevel.Bad);
        _scanSummary.Set(_scanResults.Count, ok, warn, bad);
        _nav[4].Badge = warn + bad > 0 && _scanResults.Any(r => r.Level is CheckLevel.Warn or CheckLevel.Bad) ? (_scanResults.Count(r => r.Level is CheckLevel.Warn or CheckLevel.Bad)).ToString() : "";

        if (!_fullScanDone)
            _scanHero.Set("검사 필요", _state.LastSystemScan is { } t ? $"마지막 검사 {t:M월 d일}" : "아직 전체 검사를 하지 않았습니다", Theme.SubText, 0.0f);
        else if (bad > 0) _scanHero.Set($"위험 {bad}개", "아래 권장 사항을 확인하세요", Theme.Bad, 1f);
        else if (_scanResults.Any(r => r.Level == CheckLevel.Warn)) _scanHero.Set($"주의 {_scanResults.Count(r => r.Level == CheckLevel.Warn)}개", "아래 권장 사항을 확인하세요", Theme.Warn, 1f);
        else _scanHero.Set("시스템 정상", "문제가 발견되지 않았습니다", Theme.On, 1f);

        var rows = _scanResults.Where(r => r.Level != CheckLevel.Ok)
            .OrderByDescending(r => r.Level switch { CheckLevel.Bad => 3, CheckLevel.Warn => 2, _ => 1 })
            .Select(r =>
            {
                var (c, badge) = LevelStyle(r.Level);
                string detail = r.Advice.Length > 0 ? $"{r.Detail}\n→ {r.Advice}" : r.Detail;
                return new Row(r.Name, detail, c, r.Guide.Length > 0 ? "방법 보기 ›" : badge, r.Guide);
            }).ToList();
        if (rows.Count == 0)
            rows.Add(_fullScanDone
                ? new Row("권장 사항 없음", "모든 검사 항목이 정상입니다.", Theme.On)
                : new Row("아직 전체 검사를 실행하지 않았습니다", "'검사 실행'을 눌러 시스템 상태를 확인하세요. 시스템 파일 검사는 10~20분 걸립니다.", Theme.SubText));
        _scanAdvice.SetRows(rows);
    }

    async Task RunScanAsync()
    {
        if (_scanning) return;
        var ids = _scanOn.Where(kv => kv.Value).Select(kv => kv.Key).ToList();
        if (ids.Count == 0) return;
        if (Pubg.IsRunning() && ids.Any(id => Scanner.Items.First(i => i.Id == id).Slow) &&
            MessageBox.Show(this, "배그가 실행 중입니다. 시스템 파일·디스크 검사는 디스크를 많이 써서 게임이 끊길 수 있습니다.\n그래도 검사할까요?", "시스템 검사",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;

        _scanning = true;
        _btnScan.Enabled = false;
        _scanItems.Busy = true;
        using var dlg = new ProgressDialog("시스템 검사 중...", Scanner.Items.Where(i => ids.Contains(i.Id)).Select(i => (i.Id, i.Name)));
        dlg.Show(this);
        var prog = new Progress<Scanner.Progress>(pr => dlg.Report(pr.Percent, pr.Step, pr.Current));
        try
        {
            var res = await Scanner.RunAsync(ids, _autoFix.Checked, prog, dlg.Cts.Token);
            // 이번에 검사하지 않은 항목의 이전 결과는 남겨 둔다
            _scanResults = _scanResults.Where(r => !ids.Contains(ItemOf(r))).Concat(res).ToList();
            _fullScanDone = true;
            _state.LastSystemScan = DateTime.Now;
            Store.Save(_state);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Store.Log("시스템 검사 오류: " + ex);
            MessageBox.Show(this, "검사 중 오류가 발생했습니다.\n" + ex.Message, "시스템 검사", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            dlg.Close();
            _scanning = false;
            _btnScan.Enabled = true;
            _scanItems.Busy = false;
            RefreshScanSummary();
            Activate();
        }
    }

    /// <summary>방패 아이콘이 든 원형 상태 표시.</summary>
    sealed class ScanHero : Control
    {
        string _title = "", _sub = "";
        Color _color = Theme.SubText;
        float _value;

        public ScanHero() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); }

        public void Set(string title, string sub, Color color, float value) { _title = title; _sub = sub; _color = color; _value = value; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            float d = 118;
            var r = new RectangleF((Width - d) / 2, 12, d, d);
            for (int i = 3; i >= 1; i--)
            {
                var halo = RectangleF.Inflate(r, i * 7, i * 7);
                using var b = new SolidBrush(Theme.Mix(BackColor, _color, 0.05f * (4 - i)));
                g.FillEllipse(b, halo);
            }
            Ring.Draw(g, r, _value, _color, 7, Theme.Mix(BackColor, _color, 0.25f));
            TextRenderer.DrawText(g, "", Theme.Glyph(30f), Rectangle.Round(r), _color, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, _title, Theme.F(16f, FontStyle.Bold), new Rectangle(0, 150, Width, 34), Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, _sub, Theme.F(8.5f), new Rectangle(0, 186, Width, 22), Theme.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>검사 요약: 항목 · 정상 · 주의 · 위험.</summary>
    sealed class SummaryCard : Card
    {
        int _all, _ok, _warn, _bad;
        public void Set(int all, int ok, int warn, int bad) { _all = all; _ok = ok; _warn = warn; _bad = bad; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            (string Glyph, string Label, int Value, Color Color)[] cols =
            {
                ("", "검사 결과", _all, Theme.Info), ("", "정상", _ok, Theme.On), ("", "주의", _warn, Theme.Warn), ("", "위험", _bad, Theme.Bad),
            };
            int w = (Width - 40) / 4;
            using var icon = Theme.Glyph(11f);
            using var label = Theme.F(8.5f);
            using var value = Theme.F(15f, FontStyle.Bold);
            for (int i = 0; i < 4; i++)
            {
                int x = 20 + i * w;
                var chip = new RectangleF(x, 26, 40, 40);
                Theme.FillRound(g, Theme.Mix(Theme.Panel, cols[i].Color, 0.2f), chip, 20);
                TextRenderer.DrawText(g, cols[i].Glyph, icon, Rectangle.Round(chip), cols[i].Color, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                TextRenderer.DrawText(g, cols[i].Label, label, new Point(x + 50, 22), Theme.SubText, TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, $"{cols[i].Value}개", value, new Point(x + 48, 40), cols[i].Color, TextFormatFlags.NoPrefix);
            }
        }
    }
}
