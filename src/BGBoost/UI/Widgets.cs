using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace BGBoost.UI;

/// <summary>원형 게이지 그리기.</summary>
internal static class Ring
{
    public static void Draw(Graphics g, RectangleF r, float value, Color color, float thickness, Color? track = null)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rr = RectangleF.Inflate(r, -thickness / 2, -thickness / 2);
        using (var tp = new Pen(track ?? Theme.Mix(Theme.Panel, color, 0.14f), thickness)) g.DrawEllipse(tp, rr);
        if (value <= 0) return;
        using var br = new LinearGradientBrush(r, Theme.Mix(color, Color.White, 0.25f), color, 45f);
        using var p = new Pen(br, thickness) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(p, rr, -90, Math.Max(1f, 360f * Math.Min(1f, value)));
    }
}

/// <summary>제목 + 큰 원형 게이지 + 설명 카드 (대시보드 윗줄).</summary>
internal sealed class RingCard : Card
{
    readonly string _glyph, _title;
    string _big = "-", _small = "", _foot = "";
    float _value;
    Color _color = Theme.Accent;

    public RingCard(string glyph, string title) { _glyph = glyph; _title = title; }

    public void Set(string big, string small, float value, string foot, Color? color = null)
    {
        _big = big; _small = small; _value = value; _foot = foot; _color = color ?? Theme.Accent; Invalidate();
    }

    static readonly Font TitleFont = Theme.F(10f, FontStyle.Bold);
    static readonly Font BigFont = Theme.F(19f, FontStyle.Bold);
    static readonly Font SmallFont = Theme.F(8.5f);
    static readonly Font FootFont = Theme.F(8.5f);
    static readonly Font IconFont = Theme.Glyph(11f);

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        var chip = new RectangleF(18, 16, 32, 32);
        Theme.FillRound(g, Theme.Mix(Theme.Panel, _color, 0.18f), chip, 9);
        TextRenderer.DrawText(g, _glyph, IconFont, Rectangle.Round(chip), _color, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, _title, TitleFont, new Point(60, 22), Theme.Text, TextFormatFlags.NoPrefix);

        float d = Math.Min(Width - 80, Height - 110);
        var r = new RectangleF((Width - d) / 2, 62, d, d);
        Ring.Draw(g, r, _value, _color, 13);
        var center = Rectangle.Round(r);
        TextRenderer.DrawText(g, _big, BigFont, center with { Y = center.Y - 10 }, Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, _small, SmallFont, center with { Y = center.Y + 24 }, Theme.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, _foot, FootFont, new Rectangle(10, Height - 34, Width - 20, 20), Theme.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
    }
}

/// <summary>아이콘 칩 + 작은 제목 + 큰 값 (+ 설명, 오른쪽 위 꼬리표).</summary>
internal sealed class InfoCard : Card
{
    readonly string _glyph, _label, _tag;
    string _value = "-", _sub = "";
    Color _color;

    public InfoCard(string glyph, string label, Color color, string tag = "")
    {
        _glyph = glyph; _label = label; _color = color; _tag = tag;
    }

    public void Set(string value, string sub, Color? color = null) { _value = value; _sub = sub; if (color is { } c) _color = c; Invalidate(); }

    static readonly Font LabelFont = Theme.F(8.5f);
    static readonly Font ValueFont = Theme.F(16f, FontStyle.Bold);
    static readonly Font SmallValue = Theme.F(13f, FontStyle.Bold);
    static readonly Font SubFont = Theme.F(8f);
    static readonly Font TagFont = Theme.F(7.5f, FontStyle.Bold);
    static readonly Font IconFont = Theme.Glyph(14f);

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        bool compact = Height < 90;
        int chipSize = compact ? 40 : 46;
        int top = (Height - chipSize) / 2 - (compact ? 0 : 8);
        var chip = new RectangleF(18, top, chipSize, chipSize);
        Theme.FillRound(g, Theme.Mix(Theme.Panel, _color, 0.2f), chip, 12);
        TextRenderer.DrawText(g, _glyph, IconFont, Rectangle.Round(chip), _color, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        int x = 18 + chipSize + 14;
        int tagW = _tag.Length > 0 ? TextRenderer.MeasureText(_tag, TagFont).Width + 30 : 10;
        TextRenderer.DrawText(g, _label, LabelFont, new Rectangle(x, top, Width - x - tagW, 18), Theme.SubText, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, _value, compact ? SmallValue : ValueFont, new Rectangle(x - 2, top + 16, Width - x - 10, 34), _color, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        if (_sub.Length > 0)
        {
            var subRect = compact ? new Rectangle(x, top + 40, Width - x - 10, 16) : new Rectangle(x, top + 52, Width - x - 12, 18);
            TextRenderer.DrawText(g, _sub, SubFont, subRect, Theme.SubText, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
        if (_tag.Length > 0)
        {
            var sz = TextRenderer.MeasureText(_tag, TagFont);
            var tr = new RectangleF(Width - sz.Width - 26, 12, sz.Width + 12, 20);
            Theme.FillRound(g, Theme.Mix(Theme.Panel, _color, 0.22f), tr, 6);
            TextRenderer.DrawText(g, _tag, TagFont, Rectangle.Round(tr), _color, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }
}

/// <summary>카드 제목 글자 (카드 배경색).</summary>
internal static class CardText
{
    public static Label Title(string text, Point at) => new()
    {
        Text = text, Font = Theme.F(11f, FontStyle.Bold), ForeColor = Theme.Text, BackColor = Theme.Panel, AutoSize = true, Location = at,
    };
}

/// <summary>아이콘 · 제목/설명 · 오른쪽 글자 두 개 · 스위치 · (삭제 버튼) 줄 목록.</summary>
internal sealed class ToggleList : Panel
{
    public sealed record Row(string Glyph, Image? Image, string Title, string Desc, string Right, Color RightColor,
                             string Right2 = "", Color Right2Color = default, bool On = false, bool HasSwitch = true, bool Deletable = false);

    List<Row> _rows = new();
    int _hover = -1;
    bool _busy;
    public int RowHeight { get; set; } = 58;
    public int RightWidth { get; set; } = 90;
    public int Right2Width { get; set; }

    public event Action<int, bool>? Toggled;
    public event Action<int>? DeleteClicked;

    public ToggleList()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Panel;
        AutoScroll = true;
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Busy { get => _busy; set { _busy = value; Invalidate(); } }

    public IReadOnlyList<Row> Rows => _rows;

    public void SetRows(IEnumerable<Row> rows)
    {
        _rows = rows.ToList();
        AutoScrollMinSize = new Size(0, _rows.Count * (RowHeight + 6));
        Invalidate();
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.DarkScrollbars(this); }
    protected override void OnScroll(ScrollEventArgs se) { base.OnScroll(se); Invalidate(); }
    protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); Invalidate(); }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); if (!Focused) Focus(); }

    static readonly Font TitleFont = Theme.F(9.5f, FontStyle.Bold);
    static readonly Font DescFont = Theme.F(8f);
    static readonly Font RightFont = Theme.F(8.5f, FontStyle.Bold);
    static readonly Font IconFont = Theme.Glyph(12f);

    RectangleF RowRect(int i) => new(2, i * (RowHeight + 6) + AutoScrollPosition.Y, ClientSize.Width - 6, RowHeight);
    static RectangleF SwitchRect(RectangleF r, Row row) => new(r.Right - (row.Deletable ? 98 : 58), r.Y + (r.Height - 22) / 2, 42, 22);
    static RectangleF DeleteRect(RectangleF r) => new(r.Right - 44, r.Y + (r.Height - 30) / 2, 30, 30);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        for (int i = 0; i < _rows.Count; i++)
        {
            var r = RowRect(i);
            if (r.Bottom < 0 || r.Y > Height) continue;
            var row = _rows[i];
            bool hover = i == _hover && !_busy;
            Theme.FillRound(g, hover ? Theme.PanelHover : Theme.RowBg, r, 10);

            var chip = new RectangleF(r.X + 10, r.Y + (r.Height - 36) / 2, 36, 36);
            Theme.FillRound(g, Theme.Mix(Theme.RowBg, Theme.Accent, 0.12f), chip, 9);
            if (row.Image != null) g.DrawImage(row.Image, chip.X + 6, chip.Y + 6, 24, 24);
            else TextRenderer.DrawText(g, row.Glyph, IconFont, Rectangle.Round(chip), row.On || !row.HasSwitch ? Theme.Accent : Theme.Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            float right = row.HasSwitch ? SwitchRect(r, row).X - 12 : r.Right - 14;
            if (!row.HasSwitch && row.Deletable) right = DeleteRect(r).X - 12;
            if (row.HasSwitch) Switch.Draw(g, SwitchRect(r, row), row.On, hover, !_busy);
            if (row.Deletable)
            {
                var d = DeleteRect(r);
                Theme.DrawRound(g, Theme.Mix(Theme.RowBg, Theme.Bad, 0.6f), d, 7);
                TextRenderer.DrawText(g, "", Theme.Glyph(9.5f), Rectangle.Round(d), Theme.Bad, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
            if (Right2Width > 0)
            {
                var r2 = new Rectangle((int)(right - Right2Width), (int)r.Y, Right2Width, (int)r.Height);
                TextRenderer.DrawText(g, row.Right2, RightFont, r2, row.Right2Color, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                right -= Right2Width + 4;
            }
            var r1 = new Rectangle((int)(right - RightWidth), (int)r.Y, RightWidth, (int)r.Height);
            TextRenderer.DrawText(g, row.Right, RightFont, r1, row.RightColor, (Right2Width > 0 ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Right) | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            int tx = (int)chip.Right + 12, tw = (int)(r1.X - tx - 8);
            bool hasDesc = row.Desc.Length > 0;
            TextRenderer.DrawText(g, row.Title, TitleFont, new Rectangle(tx, (int)r.Y + (hasDesc ? 9 : 0), tw, hasDesc ? 22 : (int)r.Height),
                row.On || !row.HasSwitch ? Theme.Text : Theme.SubText, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | (hasDesc ? 0 : TextFormatFlags.VerticalCenter));
            if (hasDesc)
                TextRenderer.DrawText(g, row.Desc, DescFont, new Rectangle(tx, (int)r.Y + 30, tw, (int)r.Height - 32), Theme.SubText, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    int Hit(Point p)
    {
        for (int i = 0; i < _rows.Count; i++) if (RowRect(i).Contains(p)) return i;
        return -1;
    }

    readonly ToolTip _tip = new() { InitialDelay = 400 };

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int h = Hit(e.Location);
        if (h != _hover)
        {
            _hover = h;
            _tip.SetToolTip(this, h >= 0 ? _rows[h].Desc : "");
            Invalidate();
        }
        bool clickable = h >= 0 && !_busy && (_rows[h].HasSwitch || (_rows[h].Deletable && DeleteRect(RowRect(h)).Contains(e.Location)));
        Cursor = _busy ? Cursors.WaitCursor : clickable ? Cursors.Hand : Cursors.Default;
    }

    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = -1; Invalidate(); }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (_busy || e.Button != MouseButtons.Left) return;
        int h = Hit(e.Location);
        if (h < 0) return;
        var row = _rows[h];
        if (row.Deletable && DeleteRect(RowRect(h)).Contains(e.Location)) { DeleteClicked?.Invoke(h); return; }
        if (row.HasSwitch) Toggled?.Invoke(h, !row.On);
    }

    protected override void Dispose(bool disposing) { if (disposing) _tip.Dispose(); base.Dispose(disposing); }
}
