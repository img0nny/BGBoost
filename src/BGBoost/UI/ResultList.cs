namespace BGBoost.UI;

internal sealed record Row(string Title, string Detail, Color Dot, string Badge = "", string Guide = "");

/// <summary>상태 점 + 제목 + 설명 줄로 그리는 어두운 목록.</summary>
internal sealed class ResultList : ListBox
{
    public ResultList()
    {
        DrawMode = DrawMode.OwnerDrawVariable;
        BorderStyle = BorderStyle.None;
        BackColor = Theme.Panel;
        ForeColor = Theme.Text;
        IntegralHeight = false;
        SelectionMode = SelectionMode.None;
        SetStyle(ControlStyles.OptimizedDoubleBuffer, true);
    }

    public event Action<Row>? RowClicked;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int i = IndexFromPoint(e.Location);
        Cursor = i >= 0 && i < Items.Count && Items[i] is Row { Guide.Length: > 0 } ? Cursors.Hand : Cursors.Default;
        base.OnMouseMove(e);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        int i = IndexFromPoint(e.Location);
        if (i >= 0 && i < Items.Count && Items[i] is Row { Guide.Length: > 0 } r) RowClicked?.Invoke(r);
        base.OnMouseClick(e);
    }

    public void SetRows(IEnumerable<Row> rows)
    {
        BeginUpdate();
        Items.Clear();
        foreach (var r in rows) Items.Add(r);
        EndUpdate();
    }

    static readonly Font TitleFont = Theme.F(9.5f, FontStyle.Bold);
    static readonly Font DetailFont = Theme.F(8.5f);
    static readonly Font BadgeFont = Theme.F(8f, FontStyle.Bold);

    // 설명 줄 폭: 왼쪽 점(38) + 오른쪽 여백(20). 배지는 제목 줄에만 있으므로 설명은 전체 폭을 쓴다.
    int TextWidth => Math.Max(80, ClientSize.Width - 38 - 20);

    protected override void OnMeasureItem(MeasureItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count || Items[e.Index] is not Row r) { e.ItemHeight = 20; return; }
        int h = 12 + TextRenderer.MeasureText(r.Title, TitleFont).Height;
        if (r.Detail.Length > 0)
            h += TextRenderer.MeasureText(e.Graphics, r.Detail, DetailFont, new Size(TextWidth, 1000), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + 2;
        e.ItemHeight = Math.Min(255, h + 6);
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count || Items[e.Index] is not Row r) return;
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using (var bg = new SolidBrush(Theme.Panel)) g.FillRectangle(bg, e.Bounds);

        int x = e.Bounds.X + 16, y = e.Bounds.Y + 10;
        using (var dot = new SolidBrush(r.Dot)) g.FillEllipse(dot, x, y + 5, 9, 9);
        x += 22;

        int tw = TextWidth;
        TextRenderer.DrawText(g, r.Title, TitleFont, new Point(x, y), Theme.Text, TextFormatFlags.NoPrefix);
        if (r.Badge.Length > 0)
            TextRenderer.DrawText(g, r.Badge, BadgeFont, new Rectangle(e.Bounds.Right - 90, y + 1, 76, 20), r.Dot,
                TextFormatFlags.Right | TextFormatFlags.NoPrefix);
        if (r.Detail.Length > 0)
        {
            int ty = y + TextRenderer.MeasureText(r.Title, TitleFont).Height + 2;
            TextRenderer.DrawText(g, r.Detail, DetailFont, new Rectangle(x, ty, tw, e.Bounds.Bottom - ty), Theme.SubText,
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }
        using var line = new Pen(Theme.Line);
        g.DrawLine(line, e.Bounds.X + 16, e.Bounds.Bottom - 1, e.Bounds.Right - 16, e.Bounds.Bottom - 1);
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); RefreshItems(); }
}
