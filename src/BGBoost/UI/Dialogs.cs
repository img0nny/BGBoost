using System.Diagnostics;
using BGBoost.Core;

namespace BGBoost.UI;

/// <summary>프로그램 창 안에 겹쳐 띄우는 진행 표시: 원형 진행률 · 현재 단계 · 경과/남은 시간 · 검사 목록.</summary>
internal sealed class ProgressDialog : Control
{
    const int CardW = 420, Row = 26;
    readonly string _title;
    readonly (string Id, string Name)[] _items;
    string? _current;
    readonly HashSet<string> _done = new();
    float _value;
    string _step = "준비 중...";
    readonly Stopwatch _sw = Stopwatch.StartNew();
    readonly System.Windows.Forms.Timer _tick = new() { Interval = 500 };
    readonly FlatButton _cancel = new("취소");
    Bitmap? _backdrop;
    public CancellationTokenSource Cts { get; } = new();

    public ProgressDialog(string title, IEnumerable<(string Id, string Name)>? items = null)
    {
        _title = title;
        _items = items?.ToArray() ?? Array.Empty<(string, string)>();
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Selectable, true);
        _cancel.Click += (_, _) => { _cancel.Enabled = false; _step = "취소하는 중..."; Cts.Cancel(); Invalidate(); };
        Controls.Add(_cancel);
        _tick.Tick += (_, _) => Invalidate(CardRect());
        _tick.Start();
    }

    int CardH => 372 + (_items.Length > 0 ? 34 + _items.Length * Row : 0);
    Rectangle CardRect() => new((Width - CardW) / 2, Math.Max(8, (Height - CardH) / 2), CardW, CardH);

    /// <summary>창 안 전체를 덮고, 지금 화면을 어둡게 깔아 둔다.</summary>
    public void Show(Form owner)
    {
        var size = owner.ClientSize;
        try
        {
            // 창 전체(제목 표시줄 포함)를 찍은 뒤 클라이언트 영역만 잘라 쓴다
            var origin = owner.PointToScreen(Point.Empty);
            int ox = origin.X - owner.Left, oy = origin.Y - owner.Top;
            using var full = new Bitmap(owner.Width, owner.Height);
            using (var fg = Graphics.FromImage(full))
            {
                var hdc = fg.GetHdc();
                bool ok = PrintWindow(owner.Handle, hdc, 2);
                fg.ReleaseHdc(hdc);
                if (!ok) owner.DrawToBitmap(full, new Rectangle(0, 0, owner.Width, owner.Height));
            }
            _backdrop = new Bitmap(size.Width, size.Height);
            using var g = Graphics.FromImage(_backdrop);
            g.DrawImage(full, new Rectangle(0, 0, size.Width, size.Height), new Rectangle(ox, oy, size.Width, size.Height), GraphicsUnit.Pixel);
            using var dim = new SolidBrush(Color.FromArgb(170, 8, 9, 11));
            g.FillRectangle(dim, 0, 0, size.Width, size.Height);
        }
        catch { _backdrop?.Dispose(); _backdrop = null; }
        Bounds = new Rectangle(Point.Empty, size);
        Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        owner.Controls.Add(this);
        BringToFront();
        Layout2();
        Focus();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

    public void Close() { Parent?.Controls.Remove(this); }

    protected override void OnResize(EventArgs e) { base.OnResize(e); Layout2(); }

    void Layout2()
    {
        var c = CardRect();
        _cancel.Bounds = new Rectangle(c.X + (CardW - 130) / 2, c.Bottom - 56, 130, 38);
        Invalidate();
    }

    public void Report(double percent, string step, string? currentId = null)
    {
        _value = (float)(percent / 100);
        _step = step;
        if (currentId?.StartsWith("__done:") == true) _done.Add(currentId[7..]);
        else if (currentId != null && currentId != _current)
        {
            if (_current != null) _done.Add(_current);
            _current = currentId;
        }
        Invalidate(CardRect());
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        if (_backdrop != null) g.DrawImageUnscaled(_backdrop, 0, 0); else g.Clear(Theme.Bg);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var c = CardRect();
        Theme.FillRound(g, Theme.Panel, c, 18);
        Theme.DrawRound(g, Theme.Line, new RectangleF(c.X + 0.5f, c.Y + 0.5f, c.Width - 1, c.Height - 1), 18, 1.5f);
        int x = c.X, y = c.Y;
        TextRenderer.DrawText(g, "\uE9D9", Theme.Glyph(12f), new Rectangle(x + 24, y + 20, 30, 30), Theme.Accent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        TextRenderer.DrawText(g, _title, Theme.F(12f, FontStyle.Bold), new Point(x + 58, y + 24), Theme.Text, TextFormatFlags.NoPrefix);

        var r = new RectangleF(x + (CardW - 150) / 2f, y + 66, 150, 150);
        Ring.Draw(g, r, _value, Theme.Accent, 12, Theme.Line);
        TextRenderer.DrawText(g, $"{_value * 100:0}%", Theme.F(20f, FontStyle.Bold), Rectangle.Round(r), Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        TextRenderer.DrawText(g, _step, Theme.F(9f), new Rectangle(x + 16, y + 230, CardW - 32, 22), Theme.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, "경과 " + _sw.Elapsed.ToString(@"mm\:ss"), Theme.F(10f, FontStyle.Bold), new Rectangle(x, y + 256, CardW, 22), Theme.Text, TextFormatFlags.HorizontalCenter);
        string eta = _value is > 0.03f and < 1f ? "남은 시간 약 " + TimeSpan.FromSeconds(_sw.Elapsed.TotalSeconds * (1 - _value) / _value).ToString(@"mm\:ss") : "남은 시간 계산 중...";
        TextRenderer.DrawText(g, eta, Theme.F(8.5f), new Rectangle(x, y + 280, CardW, 20), Theme.Dim, TextFormatFlags.HorizontalCenter);

        if (_items.Length == 0) return;
        int ly = y + 312;
        using (var pen = new Pen(Theme.Line)) g.DrawLine(pen, x + 24, ly, x + CardW - 24, ly);
        TextRenderer.DrawText(g, "검사 목록", Theme.F(9f, FontStyle.Bold), new Point(x + 26, ly + 10), Theme.SubText);
        TextRenderer.DrawText(g, $"{_done.Count} / {_items.Length}", Theme.F(9f), new Rectangle(x, ly + 10, CardW - 26, 20), Theme.Dim, TextFormatFlags.Right);
        ly += 34;
        foreach (var (id, name) in _items)
        {
            bool done = _done.Contains(id), cur = id == _current && !done;
            var row = new Rectangle(x + 18, ly, CardW - 36, Row - 2);
            if (cur) Theme.FillRound(g, Theme.Mix(Theme.Panel, Theme.Accent, 0.14f), row, 8);
            string glyph = done ? "\uE73E" : cur ? "\uE768" : "\uECCA";
            Color col = done ? Theme.On : cur ? Theme.Accent : Theme.Dim;
            TextRenderer.DrawText(g, glyph, Theme.Glyph(9f), new Rectangle(row.X + 6, row.Y, 22, row.Height), col, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, name, Theme.F(9f, cur ? FontStyle.Bold : FontStyle.Regular), new Rectangle(row.X + 34, row.Y, row.Width - 110, row.Height),
                cur ? Theme.Text : done ? Theme.SubText : Theme.Dim, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            string st = done ? "완료" : cur ? "검사 중" : "대기";
            TextRenderer.DrawText(g, st, Theme.F(8.5f), new Rectangle(row.Right - 80, row.Y, 72, row.Height), col, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            ly += Row;
        }
    }

    // 덮개 뒤 컨트롤로 클릭·키가 가지 않게 막는다
    protected override bool IsInputKey(Keys keyData) => true;

    protected override void Dispose(bool disposing) { if (disposing) { _tick.Dispose(); Cts.Dispose(); _backdrop?.Dispose(); } base.Dispose(disposing); }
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
