using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace BGBoost.UI;

/// <summary>가운데 큰 원형 원클릭 버튼.</summary>
internal sealed class PowerButton : Control
{
    public enum Mode { Off, On, Busy }

    Mode _mode = Mode.Off;
    bool _hover, _down;
    float _spin;
    float _progress; // 0~1
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 16 };

    public PowerButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                 ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        Cursor = Cursors.Hand;
        _timer.Tick += (_, _) => { _spin = (_spin + 6f) % 360f; Invalidate(); };
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Mode State
    {
        get => _mode;
        set
        {
            _mode = value;
            _timer.Enabled = value == Mode.Busy;
            Cursor = value == Mode.Busy ? Cursors.WaitCursor : Cursors.Hand;
            Invalidate();
        }
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public float Progress { get => _progress; set { _progress = Math.Clamp(value, 0, 1); Invalidate(); } }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.Clear(BackColor.A == 255 ? BackColor : Parent?.BackColor ?? Theme.Bg);

        float size = Math.Min(Width, Height);
        float pad = size * 0.06f;
        var outer = new RectangleF((Width - size) / 2 + pad, (Height - size) / 2 + pad, size - pad * 2, size - pad * 2);
        if (_down && _mode != Mode.Busy) outer.Inflate(-3, -3);

        Color accent = _mode switch { Mode.On => Theme.On, Mode.Busy => Theme.Accent, _ => Theme.Dim };

        // 바깥 글로우
        if (_mode != Mode.Off || _hover)
        {
            for (int i = 6; i >= 1; i--)
            {
                var r = outer; r.Inflate(i * 2.2f, i * 2.2f);
                using var pen = new Pen(Color.FromArgb(_mode == Mode.Off ? 6 : 14, accent), 3f);
                g.DrawEllipse(pen, r);
            }
        }

        // 본체
        using (var path = new GraphicsPath())
        {
            path.AddEllipse(outer);
            using var brush = new PathGradientBrush(path)
            {
                CenterColor = _hover && _mode != Mode.Busy ? Theme.PanelHover : Theme.Panel,
                SurroundColors = new[] { Color.FromArgb(14, 18, 26) },
                CenterPoint = new PointF(outer.X + outer.Width / 2, outer.Y + outer.Height * 0.35f),
            };
            g.FillEllipse(brush, outer);
        }

        // 테두리 링
        float ringW = Math.Max(6f, size * 0.035f);
        var ring = outer; ring.Inflate(-ringW, -ringW);
        using (var track = new Pen(Theme.Line, ringW)) g.DrawEllipse(track, ring);
        using (var pen = new Pen(accent, ringW) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            if (_mode == Mode.Busy)
            {
                if (_progress > 0) g.DrawArc(pen, ring, -90, 360f * _progress);
                using var spinPen = new Pen(Color.FromArgb(120, accent), ringW * 0.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                var inner = ring; inner.Inflate(-ringW * 1.4f, -ringW * 1.4f);
                g.DrawArc(spinPen, inner, _spin, 70);
            }
            else if (_mode == Mode.On) g.DrawEllipse(pen, ring);
        }

        // 전원 아이콘
        float cx = outer.X + outer.Width / 2, cy = outer.Y + outer.Height * 0.40f;
        float ir = size * 0.11f;
        Color iconColor = _mode == Mode.Off ? (_hover ? Theme.Text : Theme.SubText) : accent;
        using (var ip = new Pen(iconColor, size * 0.028f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            g.DrawArc(ip, cx - ir, cy - ir, ir * 2, ir * 2, -60, 300);
            g.DrawLine(ip, cx, cy - ir * 1.25f, cx, cy - ir * 0.1f);
        }

        // 글자
        string top = "BOOST";
        string bottom = _mode switch { Mode.On => "ON", Mode.Busy => $"{(int)(_progress * 100)}%", _ => "OFF" };
        using var f1 = Theme.F(size * 0.045f, FontStyle.Bold);
        using var f2 = Theme.F(size * 0.085f, FontStyle.Bold);
        using var sb1 = new SolidBrush(Theme.SubText);
        using var sb2 = new SolidBrush(_mode == Mode.Off ? Theme.Text : accent);
        var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(top, f1, sb1, new RectangleF(outer.X, cy + ir * 1.55f, outer.Width, size * 0.07f), sf);
        g.DrawString(bottom, f2, sb2, new RectangleF(outer.X, cy + ir * 2.05f, outer.Width, size * 0.14f), sf);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _timer.Dispose();
        base.Dispose(disposing);
    }
}
