using System.ComponentModel;
using System.Drawing.Drawing2D;
using BGBoost.Core;

namespace BGBoost.UI;

/// <summary>분류별 카드 안에 최적화 항목을 줄마다 그린다: 아이콘 · 이름/설명 · 위험도 · 상태 · 스위치.</summary>
internal sealed class TweakListView : Panel
{
    public enum Filter { All, Done, NotDone }

    public sealed record Item(Tweak Tweak, bool Selected, string Status, Color StatusColor, bool Done, string Detail);

    const int CardGap = 16, HeaderH = 50, RowH = 66, RowGap = 8, Pad = 14;

    List<(string Category, string Icon, List<Item> Items)> _groups = new();
    readonly List<(RectangleF Rect, Item Item)> _hits = new();
    Item? _hover;
    Filter _filter;
    bool _busy;

    public event Action<Tweak, bool>? ToggleRequested;

    public TweakListView()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Bg;
        AutoScroll = true;
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Filter CurrentFilter { get => _filter; set { _filter = value; Relayout(); } }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Busy { get => _busy; set { _busy = value; Cursor = value ? Cursors.WaitCursor : Cursors.Default; Invalidate(); } }

    public void SetItems(IEnumerable<(string Category, string Icon, List<Item> Items)> groups)
    {
        _groups = groups.ToList();
        Relayout();
    }

    IEnumerable<Item> Shown(List<Item> items) => _filter switch
    {
        Filter.Done => items.Where(i => i.Done),
        Filter.NotDone => items.Where(i => !i.Done),
        _ => items,
    };

    void Relayout()
    {
        int h = 0;
        foreach (var g in _groups)
        {
            int n = Shown(g.Items).Count();
            if (n == 0) continue;
            h += HeaderH + n * (RowH + RowGap) + Pad - RowGap + 6 + CardGap;
        }
        AutoScrollMinSize = new Size(0, Math.Max(0, h));
        Invalidate();
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.DarkScrollbars(this); }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); if (!Focused) Focus(); }
    protected override void OnScroll(ScrollEventArgs se) { base.OnScroll(se); Invalidate(); }
    protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); Invalidate(); }

    static readonly Font HeadFont = Theme.F(11f, FontStyle.Bold);
    static readonly Font CountFont = Theme.F(8.5f);
    static readonly Font TitleFont = Theme.F(10f, FontStyle.Bold);
    static readonly Font DescFont = Theme.F(8.5f);
    static readonly Font PillFont = Theme.F(8f, FontStyle.Bold);
    static readonly Font HeadIcon = Theme.Glyph(11f);
    static readonly Font RowIcon = Theme.Glyph(12f);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        _hits.Clear();

        float w = ClientSize.Width - 4;
        float y = AutoScrollPosition.Y, y0 = y;
        foreach (var grp in _groups)
        {
            var items = Shown(grp.Items).ToList();
            if (items.Count == 0) continue;
            float cardH = HeaderH + items.Count * (RowH + RowGap) - RowGap + Pad + 6;
            var card = new RectangleF(0.5f, y + 0.5f, w - 1, cardH);
            Theme.FillRound(g, Theme.Panel, card, 14);
            Theme.DrawRound(g, Theme.Mix(Theme.Panel, Color.White, 0.05f), card, 14);

            TextRenderer.DrawText(g, grp.Icon, HeadIcon, new Rectangle(18, (int)y + 14, 24, 24), Theme.Accent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, grp.Category, HeadFont, new Point(46, (int)y + 15), Theme.Text, TextFormatFlags.NoPrefix);
            int done = grp.Items.Count(i => i.Done);
            TextRenderer.DrawText(g, $"{done}/{grp.Items.Count}", CountFont, new Rectangle((int)w - 90, (int)y + 16, 70, 20), Theme.SubText, TextFormatFlags.Right | TextFormatFlags.NoPrefix);
            using (var pen = new Pen(Theme.Line)) g.DrawLine(pen, 16, y + HeaderH - 6, w - 16, y + HeaderH - 6);

            float ry = y + HeaderH;
            foreach (var it in items)
            {
                var row = new RectangleF(Pad, ry, w - Pad * 2, RowH);
                DrawRow(g, row, it);
                _hits.Add((row, it));
                ry += RowH + RowGap;
            }
            y += cardH + CardGap;
        }
        if (_groups.Count > 0 && y == y0)
            TextRenderer.DrawText(g, "해당하는 항목이 없습니다", TitleFont, new Rectangle(0, 40, (int)w, 30), Theme.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
    }

    void DrawRow(Graphics g, RectangleF r, Item it)
    {
        bool hover = ReferenceEquals(it, _hover) && !_busy;
        Theme.FillRound(g, hover ? Theme.PanelHover : Theme.RowBg, r, 10);
        if (hover) Theme.DrawRound(g, Theme.Mix(Theme.Line, Theme.Accent, 0.35f), r, 10);

        var t = it.Tweak;
        var iconColor = it.Selected ? Theme.Accent : Theme.Dim;
        TextRenderer.DrawText(g, t.Icon, RowIcon, new Rectangle((int)r.X + 10, (int)r.Y, 30, (int)r.Height), iconColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        // 오른쪽부터: 스위치 · 상태 · 위험도
        var sw = new RectangleF(r.Right - 62, r.Y + (r.Height - 24) / 2, 46, 24);
        Switch.Draw(g, sw, it.Selected, hover, !_busy);

        var stat = new RectangleF(sw.X - 104, r.Y + (r.Height - 28) / 2, 92, 28);
        Theme.FillRound(g, Theme.Mix(Theme.RowBg, it.StatusColor, 0.16f), stat, 14);
        Theme.DrawRound(g, Theme.Mix(Theme.RowBg, it.StatusColor, 0.45f), stat, 14);
        using (var dot = new SolidBrush(it.StatusColor)) g.FillEllipse(dot, stat.X + 12, stat.Y + 10.5f, 7, 7);
        TextRenderer.DrawText(g, it.Status, PillFont, new Rectangle((int)stat.X + 22, (int)stat.Y, (int)stat.Width - 26, (int)stat.Height), it.StatusColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        bool caution = t.Risk == Risk.Caution;
        var riskColor = caution ? Theme.Warn : Theme.On;
        var risk = new RectangleF(stat.X - 52, stat.Y, 44, 28);
        Theme.FillRound(g, Theme.Mix(Theme.RowBg, riskColor, 0.12f), risk, 8);
        TextRenderer.DrawText(g, caution ? "주의" : "안전", PillFont, Rectangle.Round(risk), riskColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        int tx = (int)r.X + 48, tw = (int)(risk.X - tx - 12);
        string title = t.Name + (t.NeedsReboot ? "  · 재부팅 필요" : "") + (t.Recommended ? "" : "  · 선택");
        TextRenderer.DrawText(g, title, TitleFont, new Rectangle(tx, (int)r.Y + 10, tw, 22), it.Selected ? Theme.Text : Theme.SubText, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        string desc = it.Detail.Length > 0 ? it.Detail : t.Description;
        TextRenderer.DrawText(g, desc, DescFont, new Rectangle(tx, (int)r.Y + 32, tw, (int)r.Height - 34), Theme.SubText, TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
    }

    Item? HitTest(Point p)
    {
        var q = new PointF(p.X, p.Y);
        foreach (var (rect, item) in _hits) if (rect.Contains(q)) return item;
        return null;
    }

    readonly ToolTip _tip = new() { InitialDelay = 500, AutoPopDelay = 15000 };

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var h = HitTest(e.Location);
        if (!ReferenceEquals(h, _hover))
        {
            _hover = h;
            Cursor = _busy ? Cursors.WaitCursor : h != null ? Cursors.Hand : Cursors.Default;
            _tip.SetToolTip(this, h == null ? "" : h.Tweak.Description);
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = null; Invalidate(); }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (_busy || e.Button != MouseButtons.Left) return;
        if (HitTest(e.Location) is { } it) ToggleRequested?.Invoke(it.Tweak, !it.Selected);
    }

    protected override void Dispose(bool disposing) { if (disposing) _tip.Dispose(); base.Dispose(disposing); }
}
