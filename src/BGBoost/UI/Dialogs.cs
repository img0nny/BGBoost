using System.Diagnostics;
using BGBoost.Core;

namespace BGBoost.UI;

/// <summary>원형 진행률 + 현재 단계 + 경과 시간을 보여 주는 작은 진행 창.</summary>
internal sealed class ProgressDialog : Form
{
    readonly string _title;
    float _value;
    string _step = "준비 중...";
    readonly Stopwatch _sw = Stopwatch.StartNew();
    readonly System.Windows.Forms.Timer _tick = new() { Interval = 500 };
    readonly FlatButton _cancel = new("취소");
    public CancellationTokenSource Cts { get; } = new();

    public ProgressDialog(string title)
    {
        _title = title;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        BackColor = Theme.Panel;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96f, 96f);
        ClientSize = new Size(340, 400);
        DoubleBuffered = true;
        _cancel.Bounds = new Rectangle(110, 344, 120, 38);
        _cancel.Click += (_, _) => { _cancel.Enabled = false; _step = "취소하는 중..."; Cts.Cancel(); Invalidate(); };
        Controls.Add(_cancel);
        _tick.Tick += (_, _) => Invalidate();
        _tick.Start();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        using var p = Theme.Round(new RectangleF(0, 0, Width, Height), 18);
        Region = new Region(p);
    }

    public void Report(double percent, string step) { _value = (float)(percent / 100); _step = step; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        Theme.DrawRound(g, Theme.Line, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 18, 1.5f);
        TextRenderer.DrawText(g, "", Theme.Glyph(12f), new Rectangle(28, 22, 30, 30), Theme.Accent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        TextRenderer.DrawText(g, _title, Theme.F(12f, FontStyle.Bold), new Point(62, 25), Theme.Text, TextFormatFlags.NoPrefix);
        var r = new RectangleF(85, 76, 170, 170);
        Ring.Draw(g, r, _value, Theme.Accent, 12, Theme.Line);
        TextRenderer.DrawText(g, $"{_value * 100:0}%", Theme.F(22f, FontStyle.Bold), Rectangle.Round(r), Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        TextRenderer.DrawText(g, _step, Theme.F(9f), new Rectangle(16, 262, Width - 32, 22), Theme.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, _sw.Elapsed.ToString(@"mm\:ss"), Theme.F(10f, FontStyle.Bold), new Rectangle(0, 288, Width, 22), Theme.Text, TextFormatFlags.HorizontalCenter);
        string eta = _value is > 0.03f and < 1f ? "남은 시간 약 " + TimeSpan.FromSeconds(_sw.Elapsed.TotalSeconds * (1 - _value) / _value).ToString(@"mm\:ss") : "남은 시간 계산 중...";
        TextRenderer.DrawText(g, eta, Theme.F(8.5f), new Rectangle(0, 312, Width, 20), Theme.Dim, TextFormatFlags.HorizontalCenter);
    }

    protected override void Dispose(bool disposing) { if (disposing) { _tick.Dispose(); Cts.Dispose(); } base.Dispose(disposing); }
}

/// <summary>중복 파일 찾기. 묶음마다 가장 먼저 만든 파일을 남기고 나머지를 골라 휴지통으로 보낸다.</summary>
internal sealed class DuplicateDialog : Form
{
    readonly ListView _list = new();
    readonly Label _info = new();
    readonly FlatButton _scan = new("검사 시작", "", primary: true);
    readonly FlatButton _delete = new("선택 파일 휴지통으로", "");
    CancellationTokenSource? _cts;

    public long Freed { get; private set; }

    public DuplicateDialog()
    {
        Text = "중복 파일 검사";
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96f, 96f);
        ClientSize = new Size(820, 580);
        Font = Theme.F(9f);

        var head = new Label { Text = "중복 파일 검사", Font = Theme.F(14f, FontStyle.Bold), AutoSize = true, Location = new Point(20, 16) };
        var sub = new Label
        {
            Text = "바탕화면 · 문서 · 다운로드 · 사진 · 동영상 · 음악에서 내용이 완전히 같은 1MB 이상 파일을 찾습니다.\n묶음마다 가장 먼저 만든 파일은 남기고 나머지를 미리 골라 둡니다. 지운 파일은 휴지통에서 되살릴 수 있습니다.",
            ForeColor = Theme.SubText, AutoSize = false, Bounds = new Rectangle(22, 50, 776, 40),
        };
        _list.Bounds = new Rectangle(20, 98, 780, 400);
        _list.View = View.Details;
        _list.CheckBoxes = true;
        _list.FullRowSelect = true;
        _list.BackColor = Theme.Panel;
        _list.ForeColor = Theme.Text;
        _list.BorderStyle = BorderStyle.None;
        _list.Columns.Add("파일", 560);
        _list.Columns.Add("크기", 90, HorizontalAlignment.Right);
        _list.Columns.Add("만든 날짜", 110);
        _list.ItemChecked += (_, _) => UpdateInfo();
        _list.HandleCreated += (_, _) => Theme.DarkScrollbars(_list);

        _info.Bounds = new Rectangle(20, 516, 380, 40);
        _info.ForeColor = Theme.SubText;
        _info.TextAlign = ContentAlignment.MiddleLeft;
        _scan.Bounds = new Rectangle(440, 514, 160, 44);
        _delete.Bounds = new Rectangle(610, 514, 190, 44);
        _delete.Enabled = false;
        _scan.Click += async (_, _) => await ScanAsync();
        _delete.Click += (_, _) => DeleteChecked();
        Controls.AddRange(new Control[] { head, sub, _list, _info, _scan, _delete });
        FormClosing += (_, _) => _cts?.Cancel();
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.DarkTitleBar(Handle); }

    async Task ScanAsync()
    {
        _scan.Enabled = _delete.Enabled = false;
        _list.Items.Clear();
        _list.Groups.Clear();
        _cts = new CancellationTokenSource();
        var prog = new Progress<string>(s => _info.Text = s);
        List<Cleaner.DupGroup> groups;
        try { groups = await Task.Run(() => Cleaner.FindDuplicates(prog, _cts.Token)); }
        catch (OperationCanceledException) { return; }
        catch (Exception ex) { _info.Text = "검사 실패: " + ex.Message; _scan.Enabled = true; return; }

        _list.BeginUpdate();
        int gi = 0;
        foreach (var g in groups)
        {
            var grp = new ListViewGroup($"묶음 {++gi} · {SysInfo.Size(g.Size)} × {g.Files.Count}개");
            _list.Groups.Add(grp);
            for (int i = 0; i < g.Files.Count; i++)
            {
                var it = new ListViewItem(new[] { g.Files[i], SysInfo.Size(g.Size), File.GetCreationTime(g.Files[i]).ToString("yyyy-MM-dd") }, grp)
                {
                    Checked = i > 0, Tag = g.Size, ForeColor = i == 0 ? Theme.On : Theme.Text,
                };
                _list.Items.Add(it);
            }
        }
        _list.EndUpdate();
        _scan.Enabled = true;
        _scan.Text = "다시 검사";
        UpdateInfo();
        if (groups.Count == 0) _info.Text = "중복 파일이 없습니다.";
    }

    void UpdateInfo()
    {
        var chk = _list.CheckedItems.Cast<ListViewItem>().ToList();
        long sum = chk.Sum(i => (long)i.Tag!);
        _info.Text = $"{_list.Groups.Count}개 묶음 · 선택 {chk.Count}개 · {SysInfo.Size(sum)} 확보 가능";
        _delete.Enabled = chk.Count > 0;
    }

    void DeleteChecked()
    {
        var chk = _list.CheckedItems.Cast<ListViewItem>().ToList();
        // 묶음의 모든 파일을 지우는 실수를 막는다
        foreach (ListViewGroup g in _list.Groups)
            if (g.Items.Count > 0 && g.Items.Cast<ListViewItem>().All(i => i.Checked))
            {
                MessageBox.Show(this, $"'{g.Header}'의 파일을 모두 골랐습니다. 묶음마다 하나는 남겨 주세요.", "중복 파일 검사", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
        long sum = chk.Sum(i => (long)i.Tag!);
        if (MessageBox.Show(this, $"선택한 {chk.Count}개 파일({SysInfo.Size(sum)})을 휴지통으로 보낼까요?", "중복 파일 검사",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        int ok = 0;
        foreach (var it in chk)
        {
            try
            {
                Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(it.Text, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                    Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                Freed += (long)it.Tag!;
                _list.Items.Remove(it);
                ok++;
            }
            catch { }
        }
        Store.Log($"[중복 파일] {ok}개 휴지통으로 이동");
        UpdateInfo();
        _info.Text = $"{ok}개 파일을 휴지통으로 보냈습니다. (휴지통을 비우면 공간이 확보됩니다)";
    }
}
