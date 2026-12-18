namespace BGBoost.UI;

/// <summary>단계별 안내를 보여 주는 어두운 창.</summary>
internal sealed class GuideDialog : Form
{
    public GuideDialog(string title, string body)
    {
        Text = title;
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96f, 96f);
        ClientSize = new Size(560, 560);

        var head = new Label { Text = title, Font = Theme.F(13f, FontStyle.Bold), ForeColor = Theme.Text, AutoSize = true, Location = new Point(20, 16) };
        var box = new TextBox
        {
            Multiline = true, ReadOnly = true, BorderStyle = BorderStyle.None, ScrollBars = ScrollBars.Vertical,
            BackColor = Theme.Panel, ForeColor = Theme.Text, Font = Theme.F(9.5f),
            Bounds = new Rectangle(20, 56, 520, 440), Text = body.Replace("\n", "\r\n").Replace("\r\r\n", "\r\n"),
            TabStop = false,
        };
        var ok = new Button
        {
            Text = "확인", FlatStyle = FlatStyle.Flat, BackColor = Theme.Accent, ForeColor = Color.Black,
            Font = Theme.F(9.5f, FontStyle.Bold), Bounds = new Rectangle(440, 510, 100, 34), DialogResult = DialogResult.OK,
        };
        ok.FlatAppearance.BorderSize = 0;
        AcceptButton = ok;
        Controls.AddRange(new Control[] { head, box, ok });
        Shown += (_, _) => { box.SelectionStart = 0; box.SelectionLength = 0; ok.Focus(); };
    }
}
