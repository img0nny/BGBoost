using BGBoost.Checks;
using BGBoost.Core;

namespace BGBoost.UI;

internal sealed partial class MainForm : Form
{
    const int W = 1080, H = 720, SideW = 236, CX = SideW + 28, CW = W - SideW - 56, PH = H - 88 - 20;

    readonly AppState _state;
    readonly bool _preview;

    // 왼쪽 메뉴
    readonly NavItem[] _nav;
    readonly Label _verLabel = new();
    readonly Label _updLabel = new();

    // 머리글
    readonly Label _pageTitle = new();
    readonly Label _pageIcon = new();
    readonly Label _pageSub = new();
    readonly FlatButton _boostPill = new("BOOST", "") { Radius = 18 };
    readonly Panel[] _pages;
    int _page;

    // 최적화
    readonly ProgressCard _progress = new();
    readonly TweakListView _tweaks = new();
    readonly FlatButton[] _filters;
    readonly FlatButton _btnApply = new("최적화 적용", "", primary: true);
    readonly FlatButton _btnRestore = new("모두 원래대로", "");
    readonly FlatButton _btnRecommended = new("권장 항목만", "") { Tint = Theme.On };
    readonly FlatButton _btnSelectAll = new("주의 항목까지 전부", "") { Tint = Theme.Warn };

    // 배그 설정

    // 설정
    readonly CheckBox _autoStart = new();
    readonly CheckBox _topMost = new();
    readonly CheckBox _autoUpdate = new();
    readonly FlatButton _btnCheckUpdate = new("지금 업데이트 확인", "");
    readonly Label _updDetail = new();

    // 트레이
    readonly NotifyIcon _tray = new();
    readonly ToolStripMenuItem _trayToggle = new();
    readonly Icon _iconOn = Theme.LoadIcon("tray-on.ico");
    readonly Icon _iconOff = Theme.LoadIcon("tray-off.ico");

    readonly System.Windows.Forms.Timer _pendingTimer = new() { Interval = 20000 };
    readonly System.Windows.Forms.Timer _startupTimer = new() { Interval = 400 };
    readonly System.Windows.Forms.Timer _updateTimer = new() { Interval = 15000 };
    bool _busy, _exiting, _allowShow, _trayHintShown, _syncingChecks, _updating;

    static readonly (string Glyph, string Text, string Sub)[] Pages =
    {
        ("", "대시보드", "BG Boost가 지금 PC에 해 둔 일"),
        ("", "최적화", "스위치로 항목을 켜고 끕니다. 바꾼 값은 모두 기록되어 언제든 되돌릴 수 있습니다"),
        ("", "파일 정리", "임시 파일 · 캐시 · 휴지통 · 중복 파일 정리"),
        ("", "시작 프로그램", "부팅 때 같이 켜지는 프로그램 관리 (작업 관리자와 같은 방식)"),
        ("", "시스템 검사", "Windows 기본 도구로 시스템 파일 · 디스크 · 보안 · 드라이버를 검사합니다"),
        ("", "설정", "자동 실행 · 자동 업데이트"),
    };

    public MainForm(AppState state, bool startHidden = false, bool preview = false)
    {
        _state = state;
        if (!preview) Engine.ClearRebootIfBooted(state);
        _preview = preview;
        _allowShow = !startHidden;
        Text = "BG Boost";
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96f, 96f);
        ClientSize = new Size(W, H);
        Font = Theme.F(9f);
        Icon = Theme.LoadIcon("app.ico");
        DoubleBuffered = true;

        // ── 왼쪽 메뉴
        var side = new SidePanel { Bounds = new Rectangle(0, 0, SideW, H) };
        _nav = new NavItem[Pages.Length];
        for (int i = 0; i < Pages.Length; i++)
        {
            int idx = i;
            _nav[i] = new NavItem(Pages[i].Glyph, Pages[i].Text) { Location = new Point(20, 108 + i * 48) };
            _nav[i].Click += async (_, _) => await SelectPageAsync(idx);
            side.Controls.Add(_nav[i]);
        }
        _verLabel.SetBounds(28, H - 58, SideW - 40, 20);
        _verLabel.ForeColor = Theme.SubText;
        _verLabel.Font = Theme.F(8.5f, FontStyle.Bold);
        _verLabel.Text = "v" + Updater.CurrentText;
        _updLabel.SetBounds(28, H - 38, SideW - 40, 20);
        _updLabel.ForeColor = Theme.Dim;
        _updLabel.Font = Theme.F(8f);
        _verLabel.BackColor = _updLabel.BackColor = Theme.Sidebar;
        side.Controls.AddRange(new Control[] { _verLabel, _updLabel });

        // ── 머리글
        _pageIcon.SetBounds(CX, 26, 40, 40);
        _pageIcon.Font = Theme.Glyph(15f);
        _pageIcon.ForeColor = Theme.Accent;
        _pageIcon.TextAlign = ContentAlignment.MiddleCenter;
        _pageIcon.BackColor = Theme.AccentDark;
        _pageTitle.SetBounds(CX + 52, 22, 400, 30);
        _pageTitle.Font = Theme.F(16f, FontStyle.Bold);
        _pageSub.SetBounds(CX + 54, 50, CW - 260, 20);
        _pageSub.Font = Theme.F(8.5f);
        _pageSub.ForeColor = Theme.SubText;
        _boostPill.Bounds = new Rectangle(CX + CW - 168, 28, 168, 36);
        _boostPill.TextFont = Theme.F(9f, FontStyle.Bold);
        _boostPill.Click += async (_, _) => { if (_state.RebootItems.Count > 0) PromptReboot(-1); else await RunAsync(!_state.Enabled, quiet: false); };

        _pages = new[] { BuildDashboard(), BuildTweaksPage(), BuildCleanPage(), BuildStartupPage(), BuildScanPage(), BuildSettingsPage() };
        _filters = _pages[1].Controls.OfType<FlatButton>().Where(b => b.Tag is TweakListView.Filter).ToArray();
        foreach (var p in _pages) { p.Bounds = new Rectangle(CX, 88, CW, PH); p.Visible = false; }

        Controls.Add(side);
        Controls.AddRange(new Control[] { _pageIcon, _pageTitle, _pageSub, _boostPill });
        Controls.AddRange(_pages);

        BuildTray();

        _pendingTimer.Tick += async (_, _) => await TryCompletePendingAsync();
        _startupTimer.Tick += async (_, _) => { _startupTimer.Stop(); await StartupAsync(); };
        _updateTimer.Tick += async (_, _) => await CheckUpdateAsync(manual: false);
        if (!_preview) _startupTimer.Start();

        RefreshAll();
        _ = LoadSysInfoAsync();
        _ = SelectPageAsync(0);
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.DarkTitleBar(Handle); }

    /// <summary>왼쪽 메뉴 배경 + 로고.</summary>
    sealed class SidePanel : Panel
    {
        readonly Icon _logo = Theme.LoadIcon("app.ico");
        public SidePanel() { DoubleBuffered = true; BackColor = Theme.Sidebar; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var ic = new Icon(_logo, 40, 40)) g.DrawIcon(ic, new Rectangle(24, 28, 40, 40));
            TextRenderer.DrawText(g, "BG BOOST", Theme.F(15f, FontStyle.Bold), new Point(72, 24), Theme.Text, TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, "PUBG  PERFORMANCE  TUNER", Theme.F(6.5f, FontStyle.Bold), new Point(75, 52), Theme.Accent, TextFormatFlags.NoPrefix);
            using var pen = new Pen(Theme.Line);
            g.DrawLine(pen, 20, 90, Width - 20, 90);
            g.DrawLine(pen, 20, Height - 72, Width - 20, Height - 72);
            g.DrawLine(pen, Width - 1, 0, Width - 1, Height);
        }
        protected override void Dispose(bool disposing) { if (disposing) _logo.Dispose(); base.Dispose(disposing); }
    }

    static Panel NewPage() => new() { BackColor = Theme.Bg };

    /// <summary>스냅샷 확인용: 최적화 목록을 아래로 내린다.</summary>
    public void ScrollTweaks(int y) { _tweaks.AutoScrollPosition = new Point(0, y); _tweaks.Invalidate(); }
    /// <summary>스냅샷 확인용: 검사 진행 덮개를 예시 값으로 띄운다.</summary>
    public void DemoScanOverlay()
    {
        var d = new ProgressDialog("시스템 검사 중...", Checks.Scanner.Items.Select(i => (i.Id, i.Name)));
        d.Show(this);
        d.Report(5, "", "sfc"); d.Report(52, "", "__done:sfc"); d.Report(55, "", "dism"); d.Report(56, "", "__done:dism"); d.Report(58, "chkdsk /scan 실행 중... 23%", "chkdsk");
    }

    /// <summary>스냅샷·외부 호출용.</summary>
    public Task SelectPageAsync(int idx)
    {
        _page = idx;
        for (int i = 0; i < _nav.Length; i++) _nav[i].Selected = i == idx;
        for (int i = 0; i < _pages.Length; i++) _pages[i].Visible = i == idx;
        _pageIcon.Text = Pages[idx].Glyph;
        _pageTitle.Text = Pages[idx].Text;
        _pageSub.Text = idx == 5 ? "BG Boost " + Updater.CurrentText : Pages[idx].Sub;
        return idx switch
        {
            2 => _cleanScanned ? Task.CompletedTask : ScanJunkAsync(),
            3 => LoadStartupAsync(),
            4 => _scanResults.Count == 0 ? LoadHardwareChecksAsync() : Task.CompletedTask,
            _ => Task.CompletedTask,
        };
    }

    // ───────────────────────── 최적화 페이지

    Panel BuildTweaksPage()
    {
        var p = NewPage();
        _progress.Bounds = new Rectangle(0, 0, CW, 82);

        _btnRecommended.Bounds = new Rectangle(0, 98, 132, 36);
        _btnSelectAll.Bounds = new Rectangle(142, 98, 172, 36);
        _btnRecommended.TextFont = _btnSelectAll.TextFont = Theme.F(9f, FontStyle.Bold);
        _btnRecommended.Radius = _btnSelectAll.Radius = 18;
        _btnRecommended.Click += async (_, _) => await SetAllChoicesAsync(includeCaution: false);
        _btnSelectAll.Click += async (_, _) => await SetAllChoicesAsync(includeCaution: true);
        p.Controls.AddRange(new Control[] { _progress, _btnRecommended, _btnSelectAll });

        (string, TweakListView.Filter)[] filters = { ("전체", TweakListView.Filter.All), ("적용됨", TweakListView.Filter.Done), ("미적용", TweakListView.Filter.NotDone) };
        for (int i = 0; i < filters.Length; i++)
        {
            var f = new FlatButton(filters[i].Item1) { Tag = filters[i].Item2, Radius = 18, TextFont = Theme.F(9f, FontStyle.Bold), Bounds = new Rectangle(CW - (3 - i) * 92, 98, 84, 36) };
            f.Click += (s, _) =>
            {
                _tweaks.CurrentFilter = (TweakListView.Filter)((Control)s!).Tag!;
                foreach (var b in _filters) { b.Primary = ReferenceEquals(b, s); b.Invalidate(); }
            };
            f.Primary = i == 0;
            p.Controls.Add(f);
        }

        _tweaks.Bounds = new Rectangle(0, 150, CW, PH - 150 - 70);
        _tweaks.ToggleRequested += async (t, on) => await ToggleAsync(t, on);

        _btnApply.Bounds = new Rectangle((CW - 300 - 170 - 12) / 2, _tweaks.Bottom + 16, 300, 48);
        _btnApply.TextFont = Theme.F(11f, FontStyle.Bold);
        _btnRestore.Bounds = new Rectangle(_btnApply.Right + 12, _tweaks.Bottom + 16, 170, 48);
        _btnApply.Click += async (_, _) => await RunAsync(true, quiet: false);
        _btnRestore.Click += async (_, _) => await RunAsync(false, quiet: false);
        p.Controls.AddRange(new Control[] { _tweaks, _btnApply, _btnRestore });
        return p;
    }

    Panel BuildSettingsPage()
    {
        var p = NewPage();
        var card = new Card { Bounds = new Rectangle(0, 0, CW, 250) };
        StyleCheck(_autoStart, "Windows 시작 시 자동 실행 (트레이에서 조용히 최적화 유지)", new Point(24, 56));
        StyleCheck(_topMost, "창을 항상 위에 표시", new Point(24, 92));
        StyleCheck(_autoUpdate, "새 버전이 나오면 자동으로 업데이트", new Point(24, 128));
        _autoStart.CheckedChanged += (_, _) => { if (!_syncingChecks) SetAutoStart(_autoStart.Checked); };
        _topMost.CheckedChanged += (_, _) => TopMost = _topMost.Checked;
        _syncingChecks = true; _autoUpdate.Checked = _state.AutoUpdate; _syncingChecks = false;
        _autoUpdate.CheckedChanged += (_, _) => { if (_syncingChecks) return; _state.AutoUpdate = _autoUpdate.Checked; Store.Save(_state); RefreshAll(); };
        var logs = new FlatButton("기록 폴더 열기", "") { Bounds = new Rectangle(22, 180, 170, 42) };
        logs.Click += (_, _) => { try { System.Diagnostics.Process.Start("explorer.exe", Store.Dir); } catch { } };
        card.Controls.AddRange(new Control[] { CardText.Title("일반", new Point(22, 18)), _autoStart, _topMost, _autoUpdate, logs });

        var card2 = new Card { Bounds = new Rectangle(0, 266, CW, 190) };
        _updDetail.SetBounds(24, 52, CW - 48, 70);
        _updDetail.BackColor = Theme.Panel;
        _updDetail.ForeColor = Theme.SubText;
        _updDetail.Font = Theme.F(9f);
        _btnCheckUpdate.Bounds = new Rectangle(22, 128, 200, 42);
        _btnCheckUpdate.Click += async (_, _) => await CheckUpdateAsync(manual: true);
        card2.Controls.AddRange(new Control[] { CardText.Title("업데이트", new Point(22, 18)), _updDetail, _btnCheckUpdate });
        p.Controls.AddRange(new Control[] { card, card2 });
        UpdateUpdateText(null);
        return p;
    }

    static void StyleCheck(CheckBox c, string text, Point at)
    {
        c.Text = text;
        c.ForeColor = Theme.Text;
        c.BackColor = Theme.Panel;
        c.Font = Theme.F(9.5f);
        c.AutoSize = true;
        c.Location = at;
        c.Cursor = Cursors.Hand;
    }

    void ShowGuide(Row r)
    {
        using var dlg = new GuideDialog(r.Title + " 해결 방법", r.Guide);
        dlg.TopMost = TopMost;
        dlg.ShowDialog(this);
    }

    // ───────────────────────── 트레이

    void BuildTray()
    {
        var menu = new ContextMenuStrip { ShowImageMargin = false, Font = Theme.F(9f) };
        menu.Items.Add("BG Boost 열기", null, (_, _) => ShowFromTray()).Font = Theme.F(9f, FontStyle.Bold);
        menu.Items.Add(new ToolStripSeparator());
        _trayToggle.Click += async (_, _) => await RunAsync(!_state.Enabled, quiet: false);
        menu.Items.Add(_trayToggle);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("종료", null, (_, _) => ExitApp());
        menu.Opening += (_, _) => _trayToggle.Enabled = !_busy;

        _tray.ContextMenuStrip = menu;
        _tray.Icon = _iconOff;
        _tray.Text = "BG Boost";
        _tray.Visible = !_preview;
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowFromTray(); };
    }

    public void ShowFromTray()
    {
        _allowShow = true;
        Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
    }

    void ExitApp()
    {
        if (_busy || _updating || _scanning) { ShowFromTray(); MessageBox.Show(this, "처리가 끝날 때까지 기다려 주세요.", "BG Boost", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
        _exiting = true;
        _tray.Visible = false;
        Close();
    }

    protected override void SetVisibleCore(bool value)
    {
        if (!_allowShow)
        {
            value = false;
            if (!IsHandleCreated) CreateHandle();
        }
        base.SetVisibleCore(value);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_exiting && !_preview && e.CloseReason == CloseReason.UserClosing)
        {
            // 닫기 = 트레이로 숨기기. 게임 종료 후 반영 같은 대기 작업을 계속 처리한다.
            e.Cancel = true;
            Hide();
            if (!_trayHintShown)
            {
                _trayHintShown = true;
                _tray.ShowBalloonTip(3000, "BG Boost는 트레이에서 실행 중입니다", "최적화는 그대로 유지됩니다. 완전히 끄려면 트레이 아이콘 → 종료", ToolTipIcon.None);
            }
            return;
        }
        if (_busy && !_exiting) { e.Cancel = true; return; }
        _tray.Visible = false;
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _tray.Dispose(); _iconOn.Dispose(); _iconOff.Dispose(); }
        base.Dispose(disposing);
    }

    // ───────────────────────── 시작 시 자동 처리

    async Task StartupAsync()
    {
        // 첫 실행이면 Windows 시작 시 자동 실행을 등록 (사용자가 나중에 끄면 그대로 둔다)
        bool autoOn = await Task.Run(() =>
        {
            if (!_state.AutoStartConfigured)
            {
                AutoStart.Enable(out _);
                _state.AutoStartConfigured = true;
                Store.Save(_state);
            }
            else AutoStart.RefreshPathIfMoved();
            return AutoStart.IsEnabled();
        });
        _syncingChecks = true;
        _autoStart.Checked = autoOn;
        _syncingChecks = false;

        // 이미 맞춰진 항목은 건드리지 않고, Windows 업데이트 등으로 풀린 항목만 다시 맞춘다.
        // 최적화를 켜 둔 상태면 확인만 하고, 꺼 두었으면 그대로 둔다 (처음 실행할 때만 자동으로 켠다)
        if (_state.Enabled || _state.LastChanged == null) await RunAsync(true, quiet: true);

        _updateTimer.Start(); // 15초 뒤 첫 업데이트 확인, 이후 6시간마다
        await LoadHardwareChecksAsync();
    }

    void SetAutoStart(bool on)
    {
        if (on)
        {
            if (!AutoStart.Enable(out var err))
            {
                MessageBox.Show(this, "자동 실행을 등록하지 못했습니다.\n" + err, "BG Boost", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _syncingChecks = true; _autoStart.Checked = false; _syncingChecks = false;
            }
        }
        else AutoStart.Disable();
    }

    // ───────────────────────── 상태 표시

    (int Done, int Total, int Pending, int Fail) Counts()
    {
        int done = 0, total = 0, pending = 0, fail = 0;
        foreach (var t in Engine.Selected(_state))
        {
            var r = _state.Enabled ? _state.LastResults.FirstOrDefault(x => x.Id == t.Id) : null;
            if (r?.Status == TweakStatus.Skipped) continue;
            total++;
            if (r?.Status is TweakStatus.Applied or TweakStatus.AlreadyOk) done++;
            else if (r?.Status == TweakStatus.Pending) pending++;
            else if (r?.Status == TweakStatus.Failed) fail++;
        }
        return (done, total, pending, fail);
    }

    TweakListView.Item BuildItem(Tweak t)
    {
        bool sel = Engine.IsSelected(_state, t);
        if (!sel) return new(t, false, "꺼짐", Theme.Dim, false, "");
        if (_state.RebootItems.Contains(t.Id)) return new(t, true, "재부팅 후", Theme.Warn, false, "재부팅하면 반영됩니다");
        var r = _state.Enabled ? _state.LastResults.FirstOrDefault(x => x.Id == t.Id) : null;
        return r?.Status switch
        {
            TweakStatus.Applied or TweakStatus.AlreadyOk => new(t, true, "적용됨", Theme.On, true, ""),
            TweakStatus.Pending => new(t, true, "대기", Theme.Warn, false, r.Detail),
            TweakStatus.Skipped => new(t, true, "해당 없음", Theme.SubText, true, r.Detail),
            TweakStatus.Failed => new(t, true, "실패", Theme.Bad, false, r.Detail),
            _ => new(t, true, "미적용", Theme.SubText, false, ""),
        };
    }

    void RefreshAll()
    {
        _pendingTimer.Enabled = !_preview && Engine.HasPending(_state);
        _trayToggle.Text = _state.Enabled ? "최적화 끄기 (원래대로)" : "최적화 켜기";
        _tray.Icon = _state.Enabled ? _iconOn : _iconOff;

        var (done, total, pending, fail) = Counts();
        _tweaks.SetItems(Engine.Categories
            .Select(c => (c.Name, c.Icon, Engine.All.Where(t => t.Category == c.Name).Select(BuildItem).ToList()))
            .Where(g => g.Item3.Count > 0));
        _nav[1].Badge = pending > 0 ? pending.ToString() : "";
        RefreshDashboard(done, total);
        RefreshScanSummary();

        if (_busy) return;
        _btnApply.Enabled = _btnRestore.Enabled = true;
        _boostPill.Text = _state.RebootItems.Count > 0 ? "재부팅 필요" : _state.Enabled ? "BOOST ON" : "BOOST OFF";
        _boostPill.Tint = _state.RebootItems.Count > 0 || pending > 0 ? Theme.Warn : _state.Enabled ? Theme.On : Theme.SubText;
        _boostPill.Invalidate();

        if (_state.Enabled)
        {
            float pct = total == 0 ? 1 : (float)done / total;
            _progress.Set($"적용 완료  {done} / {total}개" + (pending > 0 ? $"   ·   대기 {pending}" : "") + (fail > 0 ? $"   ·   실패 {fail}" : ""), $"{pct * 100:0}%", pct);
            _tray.Text = pending > 0 ? $"BG Boost · {pending}개 반영 대기" : "BG Boost · 최적화 켜짐";
        }
        else
        {
            _progress.Set($"최적화 꺼짐  ·  {total}개 항목 선택됨", "0%", 0);
            _tray.Text = "BG Boost · 최적화 꺼짐";
        }
    }

    // ───────────────────────── 적용 / 복원

    void SetBusy(bool busy)
    {
        _busy = busy;
        _tweaks.Busy = busy;
        _btnApply.Enabled = _btnRestore.Enabled = _btnRecommended.Enabled = _btnSelectAll.Enabled = _boostPill.Enabled = !busy;
        _trayToggle.Enabled = !busy;
    }

    async Task RunAsync(bool turnOn, bool quiet)
    {
        if (_busy) return;
        int rebootBefore = _state.RebootItems.Count;
        SetBusy(true);
        _boostPill.Text = quiet ? "상태 확인 중..." : turnOn ? "적용 중..." : "되돌리는 중...";
        _boostPill.Tint = Theme.Accent;

        var progress = new Progress<(int Done, int Total, string Name)>(p =>
        {
            float v = p.Total == 0 ? 1 : (float)p.Done / p.Total;
            if (p.Name.Length > 0) _progress.Set((quiet ? "상태 확인 · " : turnOn ? "적용 중 · " : "되돌리는 중 · ") + p.Name, $"{v * 100:0}%", v);
        });

        try
        {
            await Task.Run(() => turnOn ? Engine.ApplyAll(_state, progress, verify: quiet) : Engine.RestoreAll(_state, progress));
            int applied = _state.LastResults.Count(r => r.Status == TweakStatus.Applied);
            if (turnOn && (!quiet || applied > 0)) { _state.OptimizeCount++; Store.Save(_state); }
            if (quiet && !Visible && applied > 0)
                _tray.ShowBalloonTip(4000, "BG Boost 최적화 적용", $"풀려 있던 {applied}개 항목을 다시 맞췄습니다", ToolTipIcon.None);
        }
        catch (Exception ex)
        {
            Store.Log("전체 처리 오류: " + ex);
            if (Visible) MessageBox.Show(this, "처리 중 오류가 발생했습니다.\n" + ex.Message + "\n\n로그: " + Store.LogFile, "BG Boost", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            else _tray.ShowBalloonTip(4000, "BG Boost 오류", ex.Message, ToolTipIcon.Warning);
        }
        finally
        {
            SetBusy(false);
            RefreshAll();
            PromptReboot(rebootBefore);
        }
    }

    async Task ToggleAsync(Tweak t, bool on)
    {
        if (_busy) return;
        if (on && t.Risk == Risk.Caution && !t.Recommended)
        {
            var ok = MessageBox.Show(this, $"{t.Name}\n\n{t.Description}\n\n주의 항목입니다. 켤까요? (언제든 다시 끌 수 있습니다)", "BG Boost",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (ok != DialogResult.Yes) return;
        }
        int rebootBefore = _state.RebootItems.Count;
        SetBusy(true);
        try { await Task.Run(() => Engine.SetChoice(_state, t.Id, on)); }
        catch (Exception ex) { Store.Log("개별 처리 오류: " + ex); }
        finally { SetBusy(false); RefreshAll(); PromptReboot(rebootBefore); }
    }

    async Task SetAllChoicesAsync(bool includeCaution)
    {
        if (_busy) return;
        if (includeCaution)
        {
            var names = string.Join("\n", Engine.All.Where(t => !t.Recommended).Select(t => "· " + t.Name));
            var ok = MessageBox.Show(this, "아래 선택 항목까지 모두 켭니다. 사용 방식에 따라 불편할 수 있습니다.\n\n" + names + "\n\n계속할까요?", "BG Boost",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (ok != DialogResult.Yes) return;
        }
        _state.Choices.Clear();
        if (includeCaution) foreach (var t in Engine.All) _state.Choices[t.Id] = true;
        Store.Save(_state);
        if (_state.Enabled) await RunAsync(true, quiet: false);
        else RefreshAll();
    }

    async Task TryCompletePendingAsync()
    {
        if (_busy || !Engine.HasPending(_state)) return;
        _busy = true;
        bool done;
        try { done = await Task.Run(() => Engine.CompletePending(_state)); }
        finally { _busy = false; }
        if (done)
        {
            RefreshAll();
            if (!Engine.HasPending(_state) && _state.Enabled)
                _tray.ShowBalloonTip(3000, "BG Boost", "대기 중이던 최적화까지 모두 반영했습니다.", ToolTipIcon.None);
        }
    }

    // ───────────────────────── 자동 업데이트

    void UpdateUpdateText(string? extra)
    {
        string when = _state.LastUpdateCheck is { } t ? $"마지막 확인 {t:M월 d일 HH:mm}" : "아직 확인 안 함";
        _updLabel.Text = extra ?? (Updater.ManifestUrl.Length == 0 ? "업데이트 꺼짐" : "● " + when);
        _updDetail.Text = $"현재 버전 v{Updater.CurrentText} · {when}\n" +
                          "새 버전이 올라오면 내려받아 파일 지문(SHA-256)을 확인한 뒤에만 교체하고, 프로그램이 스스로 다시 켜집니다.\n" +
                          "배그가 실행 중일 때는 게임을 끈 뒤에 업데이트합니다." + (extra != null ? "\n" + extra : "");
    }

    async Task CheckUpdateAsync(bool manual)
    {
        _updateTimer.Interval = 6 * 60 * 60 * 1000;
        if (_updating || _preview) return;
        if (!manual && !_state.AutoUpdate) return;
        _updating = true;
        _btnCheckUpdate.Enabled = false;
        UpdateUpdateText("업데이트 확인 중...");
        try
        {
            var m = await Updater.CheckAsync();
            _state.LastUpdateCheck = DateTime.Now;
            Store.Save(_state);
            if (m == null)
            {
                UpdateUpdateText(null);
                if (manual) MessageBox.Show(this, "최신 버전입니다. (v" + Updater.CurrentText + ")", "BG Boost", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!manual && (Pubg.IsRunning() || _busy || _scanning))
            {
                _updateTimer.Interval = 10 * 60 * 1000; // 게임 중이면 10분 뒤 다시
                UpdateUpdateText($"v{m.Version} 대기 (게임 종료 후 설치)");
                return;
            }
            UpdateUpdateText($"v{m.Version} 내려받는 중...");
            string exe = await Updater.DownloadAndSwapAsync(m);
            if (!Visible) _tray.ShowBalloonTip(3000, "BG Boost 업데이트", $"v{m.Version}으로 업데이트했습니다." + (m.Notes.Length > 0 ? "\n" + m.Notes : ""), ToolTipIcon.None);
            Updater.Relaunch(exe, tray: !Visible);
            _updating = false;
            _exiting = true;
            _tray.Visible = false;
            Close();
        }
        catch (Exception ex)
        {
            Store.Log("업데이트 실패: " + ex.Message);
            UpdateUpdateText(manual ? "업데이트 확인 실패: " + ex.Message : null);
            if (manual) MessageBox.Show(this, "업데이트를 확인하지 못했습니다.\n" + ex.Message, "BG Boost", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            _updating = false;
            _btnCheckUpdate.Enabled = true;
        }
    }



    // ───────────────────────── 재부팅 안내

    /// <summary>새로 재부팅이 필요해진 항목이 있으면 재부팅을 진행한다고 알리고 확인을 받는다.</summary>
    void PromptReboot(int before)
    {
        int n = _state.RebootItems.Count;
        if (n == 0 || n <= before) return;
        var names = string.Join("\n", _state.RebootItems.Select(id => "· " + (Engine.All.FirstOrDefault(t => t.Id == id)?.Name ?? id)));
        if (!Visible)
        {
            _tray.ShowBalloonTip(5000, "BG Boost · 재부팅 필요", $"{n}개 항목은 PC를 다시 켜면 반영됩니다.", ToolTipIcon.None);
            return;
        }
        var ok = MessageBox.Show(this,
            "재부팅해야 반영되는 항목이 있습니다.\n\n" + names +
            "\n\n지금 PC를 재부팅합니다. 열려 있는 작업을 저장한 뒤 [예]를 누르세요. (15초 뒤 재부팅)\n[아니요]를 누르면 다음에 PC를 켤 때 반영됩니다.",
            "BG Boost · 재부팅 필요", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
        if (ok != DialogResult.Yes) return;
        Store.Log("[재부팅] 사용자 확인 후 15초 뒤 재부팅");
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("shutdown.exe", "/r /t 15 /c \"BG Boost: 최적화 반영을 위해 15초 후 재부팅합니다\"")
                { UseShellExecute = false, CreateNoWindow = true })?.Dispose();
        }
        catch (Exception ex) { MessageBox.Show(this, "재부팅하지 못했습니다: " + ex.Message, "BG Boost"); }
    }
}
