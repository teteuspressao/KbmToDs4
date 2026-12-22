using KbmToDs4.Core;
using KbmToDs4.Engine;
using W = System.Windows;
using WC = System.Windows.Controls;
using WI = System.Windows.Input;
using WM = System.Windows.Media;
using WS = System.Windows.Shapes;

namespace KbmToDs4.Gui;

/// <summary>
/// 3D controller (<see cref="ControllerModel"/>, WPF inside the WinForms window): drag to turn it, wheel to zoom, click a button to set it up.
/// Buttons light up and move live, and each one is linked to a card with its binding.
/// </summary>
internal sealed class ControllerView : System.Windows.Forms.Integration.ElementHost
{
    private const double CanvasW = 1280, CanvasH = 650;

    private static readonly Ds4Control[] LeftCards =
    {
        Ds4Control.L2, Ds4Control.L1, Ds4Control.Share,
        Ds4Control.DpadUp, Ds4Control.DpadLeft, Ds4Control.DpadRight, Ds4Control.DpadDown,
        Ds4Control.LeftStickUp, Ds4Control.LeftStickLeft, Ds4Control.LeftStickRight, Ds4Control.LeftStickDown,
        Ds4Control.L3,
    };

    private static readonly Ds4Control[] RightCards =
    {
        Ds4Control.R2, Ds4Control.R1, Ds4Control.Options, Ds4Control.TouchpadClick,
        Ds4Control.Triangle, Ds4Control.Circle, Ds4Control.Cross, Ds4Control.Square,
        Ds4Control.RightStickMouse, Ds4Control.R3, Ds4Control.PS,
    };

    /// <summary>Card of a control and the line that links it to the model.</summary>
    private sealed class Part
    {
        public WC.Border Card = null!;
        public WC.TextBlock Binding = null!;
        public WS.Polyline Link = null!;
        public W.Point CardEdge;
        public (WM.Color? Color, bool Solid, bool Hover)? Shown;
    }

    private readonly Dictionary<Ds4Control, Part> _parts = new();
    private readonly Dictionary<Ds4Control, string> _bindings = new();

    private readonly WC.Grid _root = new() { Focusable = true, FocusVisualStyle = null };
    private readonly WC.Canvas _canvas = new() { Width = CanvasW, Height = CanvasH };
    private readonly ControllerModel _model = new(C(DarkTheme.Background), Rgb(38, 58, 92));
    private readonly WC.TextBlock _readout = Label("", 11.5, C(DarkTheme.Muted));

    private readonly WC.Border _bubble = new();
    private readonly WC.TextBlock _bubbleName = Label("", 15, C(DarkTheme.Text), true), _bubbleText = Label("", 12, C(DarkTheme.Muted));
    private readonly WC.Border _bubbleChange, _bubbleClear;
    private readonly WC.TextBlock _bubbleChangeText = Label("", 12.5, WM.Colors.White, true);

    private EngineSnapshot _snap = new(Virtual.Ds4Report.Neutral, false, 0, false);
    private Ds4Control _hover, _selected, _capturing, _flash;
    private W.Point? _down;
    private bool _dragging, _ledActive;

    private static readonly WM.Color Led = WM.Color.FromRgb(56, 150, 255);

    /// <summary>A control was clicked, on the model or on its card.</summary>
    public event Action<Ds4Control>? ControlClicked;

    /// <summary>The user asked for a new input for the selected control.</summary>
    public event Action? AssignRequested;

    /// <summary>The user asked to clear a control (right-click or the bubble button).</summary>
    public event Action<Ds4Control>? ClearRequested;

    public ControllerView()
    {
        BackColor = DarkTheme.Background;
        AccessibleName = "Controller mapping";
        TabStop = true;

        _root.Background = new WM.SolidColorBrush(C(DarkTheme.Background));
        foreach (var c in LeftCards.Concat(RightCards)) _parts[c] = new Part();
        BuildCards();
        (_bubbleChange, _bubbleClear) = BuildBubble();
        AddHints();

        _root.Children.Add(_model.Viewport); // full size and behind the canvas, so nothing is cut when it turns
        _root.Children.Add(new WC.Viewbox { Child = _canvas, Stretch = WM.Stretch.Uniform });
        Child = _root;

        _root.MouseMove += (_, e) => MoveTo(e.GetPosition(_canvas));
        _root.MouseLeave += (_, _) => { if (!_dragging) Hover(Ds4Control.None); };
        _root.MouseLeftButtonDown += (_, e) => { _root.Focus(); Press(e.GetPosition(_canvas)); _root.CaptureMouse(); };
        _root.MouseLeftButtonUp += (_, e) => { Release(e.GetPosition(_canvas)); _root.ReleaseMouseCapture(); }; // in this order: losing the capture cancels a click
        _root.LostMouseCapture += (_, _) => { _down = null; _dragging = false; };
        _root.MouseRightButtonUp += (_, e) => RightClick(e.GetPosition(_canvas));
        _root.MouseWheel += (_, e) => Zoom(e.Delta > 0 ? 1.1 : 1 / 1.1);
        _root.KeyDown += OnKey;
        _root.SizeChanged += (_, _) => SetView(_model.Yaw, _model.Pitch, _model.Zoom);
        RefreshAll();
    }

    // ------------------------------------------------------------------ state

    public Ds4Control Selected { get => _selected; set { _selected = value; RefreshAll(); } }
    public Ds4Control Capturing { get => _capturing; set { _capturing = value; RefreshAll(); } }
    public Ds4Control Flashing { get => _flash; set { _flash = value; RefreshAll(); } }

    public void SetBindings(IReadOnlyDictionary<Ds4Control, PhysicalInput> bindings)
    {
        _bindings.Clear();
        foreach (var (c, p) in bindings) _bindings[c] = p.DisplayName;
        RefreshAll();
    }

    public void UpdateSnapshot(EngineSnapshot s)
    {
        var (a, b) = (_snap.Report, s.Report);
        bool same = a.Equals(b) && s.Active == _snap.Active;
        _snap = s;
        if (same || !Visible) return;
        _model.Tilt(true, b.LX, b.LY);
        _model.Tilt(false, b.RX, b.RY);
        _readout.Text = $"LX {b.LX}   LY {b.LY}      RX {b.RX}   RY {b.RY}      L2 {b.L2}   R2 {b.R2}";
        RefreshAll();
    }

    // ------------------------------------------------------------------ helpers

    private static WM.Color C(Color c) => WM.Color.FromRgb(c.R, c.G, c.B);

    private static WM.Color Rgb(byte r, byte g, byte b) => WM.Color.FromRgb(r, g, b);

    private static WM.Color Mix(WM.Color a, WM.Color b, double t) => WM.Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    // ------------------------------------------------------------------ cards, bubble and hints

    private static WC.TextBlock Label(string text, double size, WM.Color color, bool bold = false) => new()
    {
        Text = text, FontSize = size, FontFamily = new WM.FontFamily("Segoe UI"), Foreground = new WM.SolidColorBrush(color),
        FontWeight = bold ? W.FontWeights.SemiBold : W.FontWeights.Normal, TextTrimming = W.TextTrimming.CharacterEllipsis,
    };

    private static void Place(W.UIElement e, double x, double y)
    {
        WC.Canvas.SetLeft(e, x);
        WC.Canvas.SetTop(e, y);
    }

    private void BuildCards()
    {
        foreach (var part in _parts.Values)
        {
            part.Link = new WS.Polyline { StrokeThickness = 2, StrokeLineJoin = WM.PenLineJoin.Round, Visibility = W.Visibility.Collapsed };
            _canvas.Children.Add(part.Link);
        }
        void Column(Ds4Control[] list, double x, bool left)
        {
            for (int i = 0; i < list.Length; i++)
            {
                var c = list[i];
                var part = _parts[c];
                double y = 10 + i * 52;
                part.Binding = Label("", 14, C(DarkTheme.Text), true);
                var badge = new WC.Border
                {
                    Width = 30, Height = 30, CornerRadius = new(8), Background = new WM.SolidColorBrush(Rgb(20, 21, 27)), Margin = new(7, 0, 8, 0),
                    Child = new WC.Image { Source = new WM.DrawingImage(Glyph(c, SymbolColor(c))), Stretch = WM.Stretch.None },
                };
                var text = new WC.StackPanel { VerticalAlignment = W.VerticalAlignment.Center, Width = 164 };
                text.Children.Add(Label(Title(c), 11.5, C(DarkTheme.Muted)));
                text.Children.Add(part.Binding);
                var row = new WC.StackPanel { Orientation = WC.Orientation.Horizontal };
                row.Children.Add(badge);
                row.Children.Add(text);
                part.Card = new WC.Border { Width = 222, Height = 45, CornerRadius = new(9), BorderThickness = new(1.2), Child = row, Tag = c };
                part.CardEdge = new(left ? x + 222 : x, y + 22);
                Place(part.Card, x, y);
                _canvas.Children.Add(part.Card);
            }
        }
        Column(LeftCards, 8, true);
        Column(RightCards, CanvasW - 230, false);
    }

    private (WC.Border, WC.Border) BuildBubble()
    {
        WC.Border Button(WC.TextBlock text, WM.Color fill) => new()
        {
            Background = new WM.SolidColorBrush(fill), CornerRadius = new(6), Padding = new(12, 5, 12, 6), Margin = new(0, 8, 8, 0), Child = text,
        };
        var change = Button(_bubbleChangeText, C(DarkTheme.Accent));
        var clear = Button(Label("Clear", 12.5, C(DarkTheme.Text), true), Rgb(66, 68, 80));
        var buttons = new WC.StackPanel { Orientation = WC.Orientation.Horizontal, Children = { change, clear } };
        _bubble.Child = new WC.StackPanel { Children = { _bubbleName, _bubbleText, buttons } };
        _bubble.Background = new WM.SolidColorBrush(WM.Color.FromArgb(244, 30, 31, 39));
        _bubble.BorderBrush = new WM.SolidColorBrush(C(DarkTheme.Accent));
        _bubble.BorderThickness = new(1.5);
        _bubble.CornerRadius = new(10);
        _bubble.Padding = new(14, 9, 6, 11);
        _bubble.MinWidth = 170;
        _bubble.Visibility = W.Visibility.Collapsed;
        _canvas.Children.Add(_bubble);
        return (change, clear);
    }

    private void AddHints()
    {
        var hint = Label("Drag to turn  ·  wheel to zoom  ·  double-click to reset", 12, C(DarkTheme.Muted));
        foreach (var (t, y) in new[] { (hint, 606.0), (_readout, 626.0) })
        {
            t.Width = 480;
            t.TextAlignment = W.TextAlignment.Center;
            t.IsHitTestVisible = false;
            Place(t, CanvasW / 2 - 240, y);
            _canvas.Children.Add(t);
        }
    }

    // ------------------------------------------------------------------ view and hit testing

    /// <summary>Scale of the canvas inside the window.</summary>
    private double CanvasScale => Math.Max(0.05, Math.Min(_root.ActualWidth / CanvasW, _root.ActualHeight / CanvasH));

    private W.Point ToCanvas(W.Point p) =>
        new((p.X - _root.ActualWidth / 2) / CanvasScale + CanvasW / 2, (p.Y - _root.ActualHeight / 2) / CanvasScale + CanvasH / 2);

    private W.Point ToWindow(W.Point p) =>
        new((p.X - CanvasW / 2) * CanvasScale + _root.ActualWidth / 2, (p.Y - CanvasH / 2) * CanvasScale + _root.ActualHeight / 2);

    private W.Point Project(Ds4Control c) => ToCanvas(_model.Project(c));

    private void Connect(Ds4Control c, Part part)
    {
        var a = Project(c);
        double elbow = part.CardEdge.X + (part.CardEdge.X < CanvasW / 2 ? 24 : -24);
        part.Link.Points = new WM.PointCollection { part.CardEdge, new(elbow, part.CardEdge.Y), a };
    }

    private void PlaceBubble()
    {
        bool show = _selected != Ds4Control.None && !_dragging;
        _bubble.Visibility = show ? W.Visibility.Visible : W.Visibility.Collapsed;
        if (!show) return;
        _bubble.Measure(new W.Size(400, 400));
        var a = Project(Ds4Control.TouchpadClick); // over the touchpad, so it never covers another button
        double w = _bubble.DesiredSize.Width, h = _bubble.DesiredSize.Height;
        Place(_bubble, Math.Clamp(a.X - w / 2, 240, CanvasW - 240 - w), Math.Clamp(a.Y - h / 2, 6, CanvasH - h - 50));
    }

    private static bool Over(W.FrameworkElement e, W.Point p, WC.Canvas canvas) =>
        e.IsVisible && new W.Rect(e.TranslatePoint(new(0, 0), canvas), e.RenderSize).Contains(p);

    internal Ds4Control HitTest(W.Point p)
    {
        foreach (var (c, part) in _parts)
            if (new W.Rect(WC.Canvas.GetLeft(part.Card), WC.Canvas.GetTop(part.Card), part.Card.Width, part.Card.Height).Contains(p)) return c;
        return _model.HitTest(ToWindow(p));
    }

    /// <summary>Canvas position of a control on the model, or of its card.</summary>
    internal W.Point Locate(Ds4Control c, bool card)
    {
        var part = _parts[c];
        return card ? new(WC.Canvas.GetLeft(part.Card) + 100, WC.Canvas.GetTop(part.Card) + 20) : Project(c);
    }

    internal void SetView(double yaw, double pitch, double zoom = 1)
    {
        _model.SetView(yaw, pitch, zoom, CanvasScale);
        foreach (var (c, part) in _parts)
            if (part.Link.Visibility == W.Visibility.Visible) Connect(c, part);
        PlaceBubble();
    }

    // ------------------------------------------------------------------ input

    private DateTime _lastEmptyClick;

    private void Zoom(double factor) => SetView(_model.Yaw, _model.Pitch, _model.Zoom * factor);

    internal void Press(W.Point p) => _down = p;

    internal void MoveTo(W.Point p)
    {
        if (_down is not { } from)
        {
            Hover(Over(_bubble, p, _canvas) ? Ds4Control.None : HitTest(p));
            bool hand = _hover != Ds4Control.None || Over(_bubbleChange, p, _canvas) || Over(_bubbleClear, p, _canvas);
            _root.Cursor = hand ? WI.Cursors.Hand : WI.Cursors.SizeAll;
            return;
        }
        if (!_dragging && (p - from).Length < 5) return;
        _dragging = true;
        SetView(_model.Yaw + (p.X - from.X) * 0.4, _model.Pitch + (p.Y - from.Y) * 0.4, _model.Zoom);
        _down = p;
    }

    internal void Release(W.Point p)
    {
        bool click = _down != null && !_dragging;
        _down = null;
        _dragging = false;
        PlaceBubble();
        if (!click) return;
        if (Over(_bubble, p, _canvas))
        {
            if (_capturing != Ds4Control.None) return;
            if (Over(_bubbleChange, p, _canvas)) AssignRequested?.Invoke();
            else if (Over(_bubbleClear, p, _canvas)) ClearRequested?.Invoke(_selected);
            return;
        }
        var c = HitTest(p);
        if (c != Ds4Control.None) { ControlClicked?.Invoke(c); return; }
        if ((DateTime.UtcNow - _lastEmptyClick).TotalMilliseconds < 400) SetView(ControllerModel.HomeYaw, ControllerModel.HomePitch);
        _lastEmptyClick = DateTime.UtcNow;
        if (_capturing == Ds4Control.None) ControlClicked?.Invoke(Ds4Control.None);
    }

    internal void RightClick(W.Point p)
    {
        var c = HitTest(p);
        if (c != Ds4Control.None) ClearRequested?.Invoke(c);
    }

    private void OnKey(object sender, WI.KeyEventArgs e)
    {
        if (_capturing != Ds4Control.None) return;
        var order = LeftCards.Concat(RightCards).ToArray();
        int i = Array.IndexOf(order, _selected);
        switch (e.Key)
        {
            case WI.Key.Down: ControlClicked?.Invoke(order[(i + 1) % order.Length]); break;
            case WI.Key.Up: ControlClicked?.Invoke(order[i <= 0 ? order.Length - 1 : i - 1]); break;
            case WI.Key.Left: SetView(_model.Yaw - 8, _model.Pitch, _model.Zoom); break;
            case WI.Key.Right: SetView(_model.Yaw + 8, _model.Pitch, _model.Zoom); break;
            case WI.Key.Enter when i >= 0: AssignRequested?.Invoke(); break;
            case WI.Key.Delete when i >= 0: ClearRequested?.Invoke(_selected); break;
            default: return;
        }
        e.Handled = true;
    }

    private void Hover(Ds4Control c)
    {
        if (_hover == c) return;
        _hover = c;
        RefreshAll();
    }

    // ------------------------------------------------------------------ highlight

    private static WM.Color SymbolColor(Ds4Control c) => c switch
    {
        Ds4Control.Triangle => Rgb(72, 214, 176),
        Ds4Control.Circle => Rgb(255, 104, 112),
        Ds4Control.Cross => Rgb(120, 164, 255),
        Ds4Control.Square => Rgb(236, 132, 212),
        _ => C(DarkTheme.Text),
    };

    private bool IsOn(Ds4Control c)
    {
        var r = _snap.Report;
        return c == Ds4Control.RightStickMouse ? r.RX != 128 || r.RY != 128 : r.IsPressed(c);
    }

    private void RefreshAll()
    {
        if (_ledActive != _snap.Active)
        {
            _ledActive = _snap.Active;
            _model.SetLed(_snap.Active ? C(DarkTheme.Ok) : Led);
        }
        foreach (var (c, part) in _parts)
        {
            bool on = IsOn(c), solid = on || c == _capturing || c == _flash, bound = _bindings.TryGetValue(c, out var text);
            WM.Color? color = c == _flash ? C(DarkTheme.Error) : c == _capturing ? C(DarkTheme.Warn)
                : on || c == _selected ? C(DarkTheme.Accent) : null;
            part.Binding.Text = c == _capturing ? "Press an input…" : bound ? text : "Not set";
            part.Binding.Opacity = bound || c == _capturing ? 1 : 0.55;
            var state = (color, solid, c == _hover);
            if (part.Shown == state) continue;
            part.Shown = state;

            var glow = color ?? C(DarkTheme.Accent);
            double strength = solid ? 0.85 : color != null ? 0.5 : c == _hover ? 0.25 : 0;
            _model.Highlight(c, glow, strength, on);

            var surface = C(DarkTheme.Surface);
            part.Card.Background = new WM.SolidColorBrush(color is { } k ? Mix(surface, k, 0.24) : c == _hover ? C(DarkTheme.SurfaceAlt) : surface);
            part.Card.BorderBrush = new WM.SolidColorBrush(color ?? C(c == _hover ? DarkTheme.Muted : DarkTheme.Border));
            bool link = color != null || c == _hover;
            part.Link.Visibility = link ? W.Visibility.Visible : W.Visibility.Collapsed;
            if (!link) continue;
            part.Link.Stroke = new WM.SolidColorBrush(glow);
            Connect(c, part);
        }
        if (_selected != Ds4Control.None)
        {
            bool bound = _bindings.TryGetValue(_selected, out var text), waiting = _capturing == _selected, aim = _selected == Ds4Control.RightStickMouse;
            _bubbleName.Text = Title(_selected);
            _bubbleText.Text = waiting ? "Press a key, mouse button or scroll…" : bound ? "Set to " + text : "Not set";
            _bubbleChangeText.Text = aim ? bound ? "Aim settings" : "Use mouse" : bound ? "Change" : "Assign";
            _bubbleChange.Visibility = waiting ? W.Visibility.Collapsed : W.Visibility.Visible;
            _bubbleClear.Visibility = waiting || !bound ? W.Visibility.Collapsed : W.Visibility.Visible;
            _bubble.BorderBrush = new WM.SolidColorBrush(C(waiting ? DarkTheme.Warn : DarkTheme.Accent));
        }
        PlaceBubble();
    }

    // ------------------------------------------------------------------ names and symbols

    public static string Title(Ds4Control c) => c switch
    {
        Ds4Control.LeftStickUp => "Left stick up",
        Ds4Control.LeftStickDown => "Left stick down",
        Ds4Control.LeftStickLeft => "Left stick left",
        Ds4Control.LeftStickRight => "Left stick right",
        Ds4Control.RightStickMouse => "Right stick (aim)",
        Ds4Control.L3 => "Left stick click",
        Ds4Control.R3 => "Right stick click",
        Ds4Control.L1 => "Left bumper",
        Ds4Control.R1 => "Right bumper",
        Ds4Control.L2 => "Left trigger",
        Ds4Control.R2 => "Right trigger",
        Ds4Control.Cross => "Cross",
        Ds4Control.Square => "Square",
        Ds4Control.Triangle => "Triangle",
        Ds4Control.Circle => "Circle",
        Ds4Control.PS => "PS button",
        Ds4Control.TouchpadClick => "Touchpad click",
        _ => Ds4ControlInfo.DisplayName(c),
    };

    /// <summary>Symbol drawn in a 30 x 30 box.</summary>
    private static WM.Drawing Glyph(Ds4Control c, WM.Color color)
    {
        var brush = new WM.SolidColorBrush(color);
        var pen = new WM.Pen(brush, 2.2) { LineJoin = WM.PenLineJoin.Round, StartLineCap = WM.PenLineCap.Round, EndLineCap = WM.PenLineCap.Round };
        var group = new WM.DrawingGroup();
        using (var d = group.Open())
        {
            d.DrawRectangle(WM.Brushes.Transparent, null, new(0, 0, 30, 30));
            void Path(string data, bool fill) => d.DrawGeometry(fill ? brush : null, fill ? null : pen, WM.Geometry.Parse(data));
            switch (c)
            {
                case Ds4Control.Triangle: Path("M15,7 L23,21 L7,21 Z", false); break;
                case Ds4Control.Circle: d.DrawEllipse(null, pen, new(15, 15), 8, 8); break;
                case Ds4Control.Cross: Path("M8.5,8.5 L21.5,21.5 M21.5,8.5 L8.5,21.5", false); break;
                case Ds4Control.Square: d.DrawRectangle(null, pen, new(8.5, 8.5, 13, 13)); break;
                case Ds4Control.DpadUp or Ds4Control.LeftStickUp: Path("M15,10 L20,19 L10,19 Z", true); break;
                case Ds4Control.DpadDown or Ds4Control.LeftStickDown: Path("M15,20 L20,11 L10,11 Z", true); break;
                case Ds4Control.DpadLeft or Ds4Control.LeftStickLeft: Path("M10,15 L19,10 L19,20 Z", true); break;
                case Ds4Control.DpadRight or Ds4Control.LeftStickRight: Path("M20,15 L11,10 L11,20 Z", true); break;
                case Ds4Control.Options: Path("M8,10 L22,10 M8,15 L22,15 M8,20 L22,20", false); break;
                case Ds4Control.Share: Path("M9,9 L12,17 M15,7 L15,16 M21,9 L18,17", false); break;
                case Ds4Control.TouchpadClick: d.DrawRoundedRectangle(null, pen, new(6, 9, 18, 12), 2, 2); break;
                case Ds4Control.RightStickMouse:
                    d.DrawEllipse(null, pen, new(15, 15), 8, 8);
                    d.DrawEllipse(brush, null, new(15, 15), 3, 3);
                    break;
                default:
                    var t = new WM.FormattedText(c.ToString(), System.Globalization.CultureInfo.InvariantCulture, W.FlowDirection.LeftToRight,
                        new WM.Typeface(new WM.FontFamily("Segoe UI"), W.FontStyles.Normal, W.FontWeights.SemiBold, W.FontStretches.Normal), 13, brush, 1);
                    d.DrawText(t, new(15 - t.Width / 2, 15 - t.Height / 2));
                    break;
            }
        }
        group.Freeze();
        return group;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _model.Dispose();
        base.Dispose(disposing);
    }
}
