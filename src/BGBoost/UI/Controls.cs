using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace BGBoost.UI;

/// <summary>직접 그리는 컨트롤의 공통 설정.</summary>
internal abstract class Painted : Control
{
    protected bool Hover, Down;

    protected Painted()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                 ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
    }

    protected override void OnMouseEnter(EventArgs e) { Hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { Hover = Down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { Down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { Down = false; Invalidate(); base.OnMouseUp(e); }

    protected static Graphics Smooth(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        return g;
    }
}

/// <summary>왼쪽 메뉴 한 줄 (아이콘 + 글자, 선택 시 앰버 막대).</summary>
internal sealed class NavItem : Painted
{
    public NavItem(string glyph, string text) { Glyph = glyph; Text = text; Cursor = Cursors.Hand; Size = new Size(196, 42); }

    public string Glyph { get; }

    bool _selected;
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Selected { get => _selected; set { _selected = value; Invalidate(); } }

    string _badge = "";
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Badge { get => _badge; set { _badge = value; Invalidate(); } }

    static readonly Font TextFont = Theme.F(10f, FontStyle.Bold);
    static readonly Font IconFont = Theme.Glyph(11f);
    static readonly Font BadgeFont = Theme.F(7.5f, FontStyle.Bold);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Smooth(e);
        var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
        if (_selected) Theme.FillRound(g, Theme.Mix(Theme.Sidebar, Theme.Accent, 0.16f), r, 9);
        else if (Hover) Theme.FillRound(g, Theme.PanelHover, r, 9);
        if (_selected) Theme.FillRound(g, Theme.Accent, new RectangleF(0, 11, 3.5f, Height - 22), 2);

        var fg = _selected ? Theme.Accent : Hover ? Theme.Text : Theme.SubText;
        TextRenderer.DrawText(g, Glyph, IconFont, new Rectangle(14, 0, 24, Height), fg, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, Text, TextFont, new Rectangle(46, 0, Width - 46, Height), _selected ? Theme.Text : fg, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        if (_badge.Length > 0)
        {
            var sz = TextRenderer.MeasureText(_badge, BadgeFont);
            var br = new RectangleF(Width - sz.Width - 18, (Height - 18) / 2f, sz.Width + 6, 18);
            Theme.FillRound(g, Theme.Warn, br, 9);
            TextRenderer.DrawText(g, _badge, BadgeFont, Rectangle.Round(br), Color.Black, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }
}

/// <summary>둥근 버튼. Primary = 앰버 채움, 아니면 어두운 테두리 버튼.</summary>
internal sealed class FlatButton : Painted
{
    public FlatButton(string text, string glyph = "", bool primary = false)
    {
        Text = text; Glyph = glyph; Primary = primary; Cursor = Cursors.Hand; Size = new Size(140, 40);
    }

    public string Glyph { get; set; }
    public bool Primary { get; set; }
    /// <summary>채움 대신 쓸 강조색 (예: 초록 칩).</summary>
    public Color? Tint { get; set; }
    public float Radius { get; set; } = 10;
    public Font TextFont { get; set; } = Theme.F(10f, FontStyle.Bold);

    protected override void OnEnabledChanged(EventArgs e) { Cursor = Enabled ? Cursors.Hand : Cursors.Default; Invalidate(); base.OnEnabledChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Smooth(e);
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        Color fill, fg, border;
        if (Primary)
        {
            fill = !Enabled ? Theme.Mix(Theme.Accent, Theme.Bg, 0.6f) : Down ? Theme.Mix(Theme.Accent, Color.Black, 0.15f) : Hover ? Theme.Mix(Theme.Accent, Color.White, 0.12f) : Theme.Accent;
            fg = Color.FromArgb(20, 16, 10); border = fill;
        }
        else if (Tint is { } t)
        {
            fill = Theme.Mix(Theme.Bg, t, Hover ? 0.24f : 0.14f); fg = t; border = Theme.Mix(Theme.Bg, t, 0.55f);
        }
        else
        {
            fill = Down ? Theme.Line : Hover ? Theme.PanelHover : Theme.Panel; fg = Enabled ? Theme.Text : Theme.Dim; border = Theme.Line;
        }
        Theme.FillRound(g, fill, r, Radius);
        Theme.DrawRound(g, border, r, Radius);

        using var icon = Theme.Glyph(TextFont.Size * 0.95f);
        var ts = TextRenderer.MeasureText(Text, TextFont);
        int gw = Glyph.Length > 0 ? TextRenderer.MeasureText(Glyph, icon).Width : 0;
        int total = ts.Width + (gw > 0 ? gw - 4 : 0);
        int x = (Width - total) / 2;
        if (gw > 0)
        {
            TextRenderer.DrawText(g, Glyph, icon, new Rectangle(x, 0, gw, Height), fg, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            x += gw - 4;
        }
        TextRenderer.DrawText(g, Text, TextFont, new Rectangle(x, 0, ts.Width + 4, Height), fg, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}

/// <summary>둥근 카드 배경 패널.</summary>
internal class Card : Panel
{
    public Card()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Bg;
        Padding = new Padding(18);
    }

    public Color Fill { get; set; } = Theme.Panel;

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        Theme.FillRound(e.Graphics, Fill, r, 14);
        Theme.DrawRound(e.Graphics, Theme.Mix(Fill, Color.White, 0.06f), r, 14);
        base.OnPaint(e);
    }
}

/// <summary>"적용 n / m개" + 진행 막대 카드.</summary>
internal sealed class ProgressCard : Card
{
    string _title = "", _right = "";
    float _value;

    public void Set(string title, string right, float value) { _title = title; _right = right; _value = Math.Clamp(value, 0, 1); Invalidate(); }

    static readonly Font TitleFont = Theme.F(11.5f, FontStyle.Bold);
    static readonly Font PctFont = Theme.F(15f, FontStyle.Bold);

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        TextRenderer.DrawText(g, _title, TitleFont, new Point(22, 18), Theme.Text, TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, _right, PctFont, new Rectangle(Width - 160, 12, 138, 34), Theme.Accent, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        var bar = new RectangleF(22, Height - 26, Width - 44, 8);
        Theme.FillRound(g, Theme.Line, bar, 4);
        if (_value > 0)
        {
            var fill = bar with { Width = Math.Max(8, bar.Width * _value) };
            using var br = new LinearGradientBrush(fill, Theme.Mix(Theme.Accent, Color.Red, 0.25f), Theme.Accent, LinearGradientMode.Horizontal);
            using var p = Theme.Round(fill, 4);
            g.FillPath(br, p);
        }
    }
}

/// <summary>작은 숫자 카드 (대시보드).</summary>
internal sealed class StatCard : Card
{
    public StatCard(string glyph, string label) { _glyph = glyph; _label = label; }
    readonly string _glyph, _label;
    string _value = "-", _sub = "";
    Color _color = Theme.Text;

    public void Set(string value, string sub, Color color) { _value = value; _sub = sub; _color = color; Invalidate(); }

    static readonly Font LabelFont = Theme.F(9f, FontStyle.Bold);
    static readonly Font ValueFont = Theme.F(17f, FontStyle.Bold);
    static readonly Font SubFont = Theme.F(8.5f);
    static readonly Font IconFont = Theme.Glyph(12f);

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        var chip = new RectangleF(18, 18, 32, 32);
        Theme.FillRound(g, Theme.Mix(Theme.Panel, _color, 0.16f), chip, 9);
        TextRenderer.DrawText(g, _glyph, IconFont, Rectangle.Round(chip), _color, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, _label, LabelFont, new Point(60, 24), Theme.SubText, TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, _value, ValueFont, new Point(16, 60), Theme.Text, TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, _sub, SubFont, new Rectangle(18, Height - 30, Width - 30, 20), Theme.SubText, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
    }
}

/// <summary>켬/끔 스위치.</summary>
internal static class Switch
{
    public static void Draw(Graphics g, RectangleF r, bool on, bool hover, bool enabled = true)
    {
        var track = on ? (enabled ? Theme.Accent : Theme.Mix(Theme.Accent, Theme.Bg, 0.5f)) : hover ? Theme.Mix(Theme.Line, Color.White, 0.08f) : Theme.Line;
        Theme.FillRound(g, track, r, r.Height / 2);
        float d = r.Height - 6;
        float x = on ? r.Right - d - 3 : r.X + 3;
        using var knob = new SolidBrush(on ? Color.FromArgb(25, 20, 12) : Theme.SubText);
        g.FillEllipse(knob, x, r.Y + 3, d, d);
    }
}
