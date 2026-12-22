namespace KbmToDs4.Gui;

internal static class DarkTheme
{
    public static readonly Color Background = Color.FromArgb(22, 22, 26);
    public static readonly Color Surface = Color.FromArgb(32, 32, 38);
    public static readonly Color SurfaceAlt = Color.FromArgb(44, 44, 52);
    public static readonly Color Border = Color.FromArgb(62, 62, 72);
    public static readonly Color Text = Color.FromArgb(228, 228, 234);
    public static readonly Color Muted = Color.FromArgb(140, 140, 152);
    public static readonly Color Accent = Color.FromArgb(64, 140, 255);
    public static readonly Color Ok = Color.FromArgb(46, 204, 113);
    public static readonly Color Error = Color.FromArgb(235, 80, 70);
    public static readonly Color Warn = Color.FromArgb(241, 196, 15);

    public static readonly Font Base = new("Segoe UI", 9.5f);
    public static readonly Font Bold = new("Segoe UI Semibold", 9.5f);
    public static readonly Font Title = new("Segoe UI Semibold", 15f);
    public static readonly Font Small = new("Segoe UI", 8.25f);

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);

    [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int SetWindowTheme(nint hwnd, string app, string? idList);

    /// <summary>Dark title bar for a window, dark scroll bars for anything else (ignored by older Windows versions).</summary>
    public static void UseDarkFrame(Control c) => c.HandleCreated += (_, _) =>
    {
        int on = 1;
        if (c is Form) _ = DwmSetWindowAttribute(c.Handle, 20, ref on, sizeof(int));
        else _ = SetWindowTheme(c.Handle, "DarkMode_Explorer", null);
    };

    public static System.Drawing.Drawing2D.GraphicsPath RoundRect(RectangleF r, float radius)
    {
        float d = Math.Max(1, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
        var p = new System.Drawing.Drawing2D.GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static Button MakeButton(string text, int width = 0)
    {
        var b = new Button
        {
            Text = text,
            FlatStyle = FlatStyle.Flat,
            BackColor = SurfaceAlt,
            ForeColor = Text,
            Font = Base,
            UseVisualStyleBackColor = false,
            Height = 30,
            Margin = new Padding(3),
            Cursor = Cursors.Hand,
        };
        b.FlatAppearance.BorderColor = Border;
        b.FlatAppearance.MouseOverBackColor = Color.FromArgb(58, 58, 70);
        b.FlatAppearance.MouseDownBackColor = Color.FromArgb(70, 70, 84);
        if (width > 0) b.Width = width;
        else b.AutoSize = true;
        return b;
    }

    public static Label MakeLabel(string text, Font? font = null, Color? color = null) => new()
    {
        Text = text,
        AutoSize = true,
        Font = font ?? Base,
        ForeColor = color ?? Text,
        Margin = new Padding(3, 7, 3, 3),
    };

    public static GroupBox MakeGroup(string text) => new()
    {
        Text = text,
        ForeColor = Text,
        Font = Bold,
        BackColor = Surface,
        Dock = DockStyle.Fill,
        Padding = new Padding(8),
        Margin = new Padding(4),
    };
}
