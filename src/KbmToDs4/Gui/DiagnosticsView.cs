using System.Drawing.Drawing2D;
using KbmToDs4.Core;
using KbmToDs4.Engine;

namespace KbmToDs4.Gui;

/// <summary>Diagnóstico ao vivo: apenas o estado atual dos botões e dos eixos (com L3/R3).</summary>
internal sealed class DiagnosticsView : Control
{
    private EngineSnapshot _snap;

    public DiagnosticsView()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = DarkTheme.Surface;
        ForeColor = DarkTheme.Text;
        Font = DarkTheme.Small;
    }

    public void UpdateSnapshot(EngineSnapshot s)
    {
        if (s.Equals(_snap)) return;
        _snap = s;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);

        var r = _snap.Report;
        int d = Math.Clamp(Math.Min((Width - 40) / 2 - 70, Height - 120), 60, 130);

        DrawStick(g, new Rectangle(10, 10, d, d), r.LX, r.LY, "L3", r.IsPressed(Ds4Control.L3));
        DrawStick(g, new Rectangle(10 + d + 80, 10, d, d), r.RX, r.RY, "R3", r.IsPressed(Ds4Control.R3));

        using var text = new SolidBrush(DarkTheme.Text);
        using var muted = new SolidBrush(DarkTheme.Muted);
        g.DrawString($"LX {r.LX,3}\nLY {r.LY,3}", Font, text, 14 + d, 14);
        g.DrawString($"RX {r.RX,3}\nRY {r.RY,3}", Font, text, 14 + 2 * d + 80, 14);
        g.DrawString($"L2 {r.L2,3}   R2 {r.R2,3}   Loop {_snap.LoopHz:0} Hz   " +
                     (_snap.PadConnected ? "Virtual DS4 OK" : "Virtual DS4 MISSING"),
            Font, _snap.PadConnected ? muted : text, 10, d + 18);

        // Botões digitais
        int x = 10, y = d + 42, w = 62, h = 24;
        foreach (var c in Ds4ControlInfo.DigitalButtons)
        {
            if (x + w > Width - 6)
            {
                x = 10;
                y += h + 6;
            }
            bool on = r.IsPressed(c);
            var rc = new Rectangle(x, y, w, h);
            using (var bg = new SolidBrush(on ? DarkTheme.Accent : DarkTheme.SurfaceAlt))
                g.FillRectangle(bg, rc);
            using (var pen = new Pen(on ? DarkTheme.Accent : DarkTheme.Border))
                g.DrawRectangle(pen, rc);
            TextRenderer.DrawText(g, Ds4ControlInfo.ShortName(c), DarkTheme.Bold, rc,
                on ? Color.White : DarkTheme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            x += w + 6;
        }
    }

    private static void DrawStick(Graphics g, Rectangle area, byte ax, byte ay, string clickLabel, bool clicked)
    {
        using var ring = new Pen(clicked ? DarkTheme.Ok : DarkTheme.Border, clicked ? 3 : 2);
        using var fill = new SolidBrush(DarkTheme.SurfaceAlt);
        g.FillEllipse(fill, area);
        g.DrawEllipse(ring, area);

        using var cross = new Pen(DarkTheme.Border) { DashStyle = DashStyle.Dot };
        int cx = area.X + area.Width / 2, cy = area.Y + area.Height / 2;
        g.DrawLine(cross, area.Left, cy, area.Right, cy);
        g.DrawLine(cross, cx, area.Top, cx, area.Bottom);

        float px = cx + (ax - 128) / 128f * (area.Width / 2f - 6);
        float py = cy + (ay - 128) / 128f * (area.Height / 2f - 6);
        using var dot = new SolidBrush(clicked ? DarkTheme.Ok : DarkTheme.Accent);
        g.FillEllipse(dot, px - 6, py - 6, 12, 12);

        TextRenderer.DrawText(g, clickLabel, DarkTheme.Bold, new Rectangle(area.X, area.Bottom - 22, area.Width, 18),
            clicked ? DarkTheme.Ok : DarkTheme.Muted, TextFormatFlags.HorizontalCenter);
    }
}
