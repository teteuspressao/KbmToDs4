using System.Drawing.Drawing2D;
using System.Globalization;
using KbmToDs4.Aim;
using KbmToDs4.Engine;

namespace KbmToDs4.Gui;

/// <summary>Rounded button; Checked marks the current page or option.</summary>
internal sealed class PillButton : Button
{
    private bool _hover, _down, _checked;

    public PillButton(string text, int width, int height = 34)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Text = text;
        Size = new Size(width, height);
        Font = DarkTheme.Bold;
        ForeColor = DarkTheme.Text;
        Margin = new Padding(3);
        Cursor = Cursors.Hand;
    }

    public Color Fill { get; set; } = DarkTheme.SurfaceAlt;
    public bool Checked { get => _checked; set { _checked = value; Invalidate(); } }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; base.OnMouseLeave(e); Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { _down = true; base.OnMouseDown(e); Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; base.OnMouseUp(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? DarkTheme.Background);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var fill = _checked ? DarkTheme.Accent : Fill;
        if (!Enabled) fill = DarkTheme.Surface;
        else if (_down) fill = ControlPaint.Dark(fill, 0.02f);
        else if (_hover) fill = ControlPaint.Light(fill, 0.25f);
        using var path = DarkTheme.RoundRect(new RectangleF(1, 1, Width - 3, Height - 3), 8);
        using (var b = new SolidBrush(fill)) g.FillPath(b, path);
        if (Focused && ShowFocusCues)
        {
            using var pen = new Pen(DarkTheme.Text, 1.5f);
            g.DrawPath(pen, path);
        }
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, !Enabled ? DarkTheme.Muted : _checked ? Color.White : ForeColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
}

/// <summary>On/off switch with a caption.</summary>
internal sealed class SwitchBox : CheckBox
{
    public SwitchBox(string text)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Text = text;
        AutoSize = false;
        Font = DarkTheme.Base;
        Size = new Size(TextRenderer.MeasureText(text, Font).Width + 62, 32);
        Margin = new Padding(3, 3, 14, 3);
        Cursor = Cursors.Hand;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? DarkTheme.Surface);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float y = (Height - 20) / 2f;
        using (var track = DarkTheme.RoundRect(new RectangleF(2, y, 38, 20), 10))
        {
            using var b = new SolidBrush(Checked && Enabled ? DarkTheme.Accent : DarkTheme.Border);
            g.FillPath(b, track);
            if (Focused && ShowFocusCues)
            {
                using var pen = new Pen(DarkTheme.Text, 1.5f);
                g.DrawPath(pen, track);
            }
        }
        using (var knob = new SolidBrush(Enabled ? Color.White : DarkTheme.Muted))
            g.FillEllipse(knob, Checked ? 22 : 4, y + 2, 16, 16);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(48, 0, Width - 48, Height), Enabled ? DarkTheme.Text : DarkTheme.Muted,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
    }
}

/// <summary>Flat slider that matches the dark theme.</summary>
internal sealed class FlatSlider : Control
{
    private int _value;
    private bool _drag;

    public FlatSlider(int min, int max)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Minimum = min;
        Maximum = max;
        _value = min;
        Height = 30;
        TabStop = true;
        Cursor = Cursors.Hand;
    }

    public int Minimum { get; }
    public int Maximum { get; }
    public event EventHandler? ValueChanged;

    public int Value
    {
        get => _value;
        set
        {
            value = Math.Clamp(value, Minimum, Maximum);
            if (value == _value) return;
            _value = value;
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void FromMouse(int x) =>
        Value = Minimum + (int)Math.Round((x - 9.0) / Math.Max(1, Width - 18) * (Maximum - Minimum));

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        _drag = true;
        FromMouse(e.X);
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_drag) FromMouse(e.X);
    }

    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _drag = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override bool IsInputKey(Keys k) => k is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(k);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int page = Math.Max(1, (Maximum - Minimum) / 20);
        switch (e.KeyCode)
        {
            case Keys.Left or Keys.Down: Value--; break;
            case Keys.Right or Keys.Up: Value++; break;
            case Keys.PageDown: Value -= page; break;
            case Keys.PageUp: Value += page; break;
            case Keys.Home: Value = Minimum; break;
            case Keys.End: Value = Maximum; break;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? DarkTheme.Surface);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float cy = Height / 2f, x = 9 + (Width - 18) * (float)(_value - Minimum) / Math.Max(1, Maximum - Minimum);
        using (var rail = new Pen(DarkTheme.Border, 5) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawLine(rail, 9, cy, Width - 9, cy);
        using (var on = new Pen(DarkTheme.Accent, 5) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            if (x > 9.5f) g.DrawLine(on, 9, cy, x, cy);
        float r = _drag || Focused ? 8.5f : 7;
        using (var knob = new SolidBrush(Color.White)) g.FillEllipse(knob, x - r, cy - r, r * 2, r * 2);
        using (var ring = new Pen(DarkTheme.Accent, 2.5f)) g.DrawEllipse(ring, x - r, cy - r, r * 2, r * 2);
    }
}

/// <summary>Box to type an exact number. Applied with Enter or when leaving; Up/Down step; accepts comma or dot.</summary>
internal sealed class NumberBox : Panel
{
    private readonly TextBox _box = new() { BorderStyle = BorderStyle.None, TextAlign = HorizontalAlignment.Right };
    private readonly int _min, _max, _divisor;
    private int _value;

    public NumberBox(int min, int max, int divisor)
    {
        (_min, _max, _divisor, _value) = (min, max, divisor, min);
        BackColor = DarkTheme.SurfaceAlt;
        Height = 28;
        Margin = new Padding(3);
        _box.BackColor = BackColor;
        _box.ForeColor = DarkTheme.Text;
        _box.Font = DarkTheme.Bold;
        Controls.Add(_box);
        _box.Leave += (_, _) => Commit();
        _box.KeyDown += (_, e) =>
        {
            int step = divisor >= 100 ? 5 : 1;
            if (e.KeyCode == Keys.Enter) Commit();
            else if (e.KeyCode == Keys.Up) { Commit(); Value += step; }
            else if (e.KeyCode == Keys.Down) { Commit(); Value -= step; }
            else return;
            e.Handled = e.SuppressKeyPress = true;
        };
        ShowValue();
    }

    public event EventHandler? ValueChanged;

    public int Value
    {
        get => _value;
        set
        {
            value = Math.Clamp(value, _min, _max);
            bool changed = value != _value;
            _value = value;
            ShowValue();
            if (changed) ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void ShowValue() =>
        _box.Text = ((decimal)_value / _divisor).ToString(_divisor >= 100 ? "0.00" : _divisor >= 10 ? "0.0" : "0");

    internal void Commit(string? typed = null)
    {
        typed ??= _box.Text;
        if (decimal.TryParse(typed.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out var v))
            Value = (int)Math.Round(Math.Clamp(v, (decimal)_min / _divisor, (decimal)_max / _divisor) * _divisor);
        else
            ShowValue();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        _box.SetBounds(6, Math.Max(0, (Height - _box.PreferredHeight) / 2), Math.Max(10, Width - 14), _box.PreferredHeight);
    }
}

/// <summary>Live right stick position and the response curve in use.</summary>
internal sealed class AimPreview : Control
{
    private EngineSnapshot _snap = new(Virtual.Ds4Report.Neutral, false, 0, false);
    private AimSettings _aim = AimSettings.Default;

    public AimPreview()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        BackColor = DarkTheme.Surface;
    }

    public void SetAim(AimSettings s) { _aim = s; Invalidate(); }

    public void UpdateSnapshot(EngineSnapshot s)
    {
        bool changed = !s.Report.Equals(_snap.Report);
        _snap = s;
        if (changed && Visible) Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        const TextFormatFlags mid = TextFormatFlags.HorizontalCenter | TextFormatFlags.Top;
        int size = Math.Max(60, Math.Min(Width - 40, (Height - 130) / 2));
        int x = (Width - size) / 2;
        var r = _snap.Report;

        TextRenderer.DrawText(g, "Right stick, live", DarkTheme.Bold, new Rectangle(0, 6, Width, 22), DarkTheme.Text, mid);
        var circle = new RectangleF(x, 34, size, size);
        using (var b = new SolidBrush(DarkTheme.Background)) g.FillEllipse(b, circle);
        using (var p = new Pen(DarkTheme.Border, 2)) g.DrawEllipse(p, circle);
        float cx = circle.X + size / 2f, cy = circle.Y + size / 2f, reach = size / 2f - 10;
        using (var p = new Pen(DarkTheme.Border) { DashStyle = DashStyle.Dot })
        {
            g.DrawLine(p, circle.Left, cy, circle.Right, cy);
            g.DrawLine(p, cx, circle.Top, cx, circle.Bottom);
        }
        float px = cx + (r.RX - 128) / 128f * reach, py = cy + (r.RY - 128) / 128f * reach;
        using (var p = new Pen(DarkTheme.Accent, 3)) g.DrawLine(p, cx, cy, px, py);
        using (var b = new SolidBrush(DarkTheme.Accent)) g.FillEllipse(b, px - 9, py - 9, 18, 18);

        int top = 34 + size + 34;
        TextRenderer.DrawText(g, "Response curve", DarkTheme.Bold, new Rectangle(0, top - 26, Width, 22), DarkTheme.Text, mid);
        var plot = new RectangleF(x, top, size, size);
        using (var b = new SolidBrush(DarkTheme.Background)) g.FillRectangle(b, plot);
        using (var p = new Pen(DarkTheme.Border)) g.DrawRectangle(p, plot.X, plot.Y, plot.Width, plot.Height);
        var pts = new PointF[61];
        for (int i = 0; i < pts.Length; i++)
        {
            double input = Math.Max(1e-4, i / 60.0);
            double output = MouseToStickEngine.Shape(input, 0, _aim).X;
            pts[i] = new PointF(plot.X + (float)input * plot.Width, plot.Bottom - (float)output * plot.Height);
        }
        using (var p = new Pen(DarkTheme.Accent, 2.5f) { LineJoin = LineJoin.Round }) g.DrawLines(p, pts);
        TextRenderer.DrawText(g, "Mouse speed →  stick tilt ↑", DarkTheme.Small,
            new Rectangle(0, top + size + 6, Width, 20), DarkTheme.Muted, mid);
    }
}
