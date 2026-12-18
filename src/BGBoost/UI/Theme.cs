using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace BGBoost.UI;

internal static class Theme
{
    // 차콜 바탕 + 앰버 포인트
    public static readonly Color Bg = Color.FromArgb(15, 16, 19);
    public static readonly Color Sidebar = Color.FromArgb(20, 21, 25);
    public static readonly Color Panel = Color.FromArgb(25, 27, 32);       // 카드
    public static readonly Color PanelHover = Color.FromArgb(34, 37, 44);
    public static readonly Color RowBg = Color.FromArgb(31, 33, 39);       // 카드 안 줄
    public static readonly Color Line = Color.FromArgb(44, 47, 56);
    public static readonly Color Text = Color.FromArgb(236, 238, 242);
    public static readonly Color SubText = Color.FromArgb(140, 146, 158);
    public static readonly Color Dim = Color.FromArgb(82, 88, 100);
    public static readonly Color Accent = Color.FromArgb(255, 170, 36);
    public static readonly Color AccentDark = Color.FromArgb(70, 50, 18);
    public static readonly Color On = Color.FromArgb(56, 201, 120);
    public static readonly Color OnBg = Color.FromArgb(22, 58, 40);
    public static readonly Color Warn = Color.FromArgb(250, 190, 50);
    public static readonly Color WarnBg = Color.FromArgb(62, 50, 20);
    public static readonly Color Bad = Color.FromArgb(240, 96, 96);
    public static readonly Color Info = Color.FromArgb(96, 165, 250);

    /// <summary>exe에 넣어 둔 아이콘(Assets\*.ico) 읽기.</summary>
    public static Icon LoadIcon(string name)
    {
        using var s = typeof(Theme).Assembly.GetManifestResourceStream("BGBoost.Assets." + name)
                      ?? throw new FileNotFoundException(name);
        return new Icon(s);
    }

    public static Font F(float size, FontStyle style = FontStyle.Regular) => new("맑은 고딕", size, style, GraphicsUnit.Point);

    static string? _iconFamily;
    /// <summary>Windows 11 아이콘 글꼴 (없으면 Windows 10의 MDL2).</summary>
    public static Font Glyph(float size)
    {
        _iconFamily ??= FontFamily.Families.Any(f => f.Name == "Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";
        return new Font(_iconFamily, size, FontStyle.Regular, GraphicsUnit.Point);
    }

    public static GraphicsPath Round(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void FillRound(Graphics g, Color c, RectangleF r, float radius)
    {
        using var p = Round(r, radius);
        using var b = new SolidBrush(c);
        g.FillPath(b, p);
    }

    public static void DrawRound(Graphics g, Color c, RectangleF r, float radius, float width = 1f)
    {
        using var p = Round(r, radius);
        using var pen = new Pen(c, width);
        g.DrawPath(pen, p);
    }

    public static Color Mix(Color a, Color b, float t) => Color.FromArgb(
        (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    // ── 창 제목줄·스크롤바 어둡게
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hwnd, string? app, string? idList);

    public static void DarkTitleBar(IntPtr hwnd)
    {
        int on = 1;
        DwmSetWindowAttribute(hwnd, 20, ref on, 4);                 // DWMWA_USE_IMMERSIVE_DARK_MODE
        int caption = 0x00131110;                                   // COLORREF(BGR) = Bg
        DwmSetWindowAttribute(hwnd, 35, ref caption, 4);            // DWMWA_CAPTION_COLOR (Win11)
    }

    public static void DarkScrollbars(Control c)
    {
        try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch { }
    }
}
