using System.Numerics;
using System.Reflection;
using HelixToolkit;
using HelixToolkit.Maths;
using HelixToolkit.SharpDX;
using HelixToolkit.Wpf.SharpDX;
using KbmToDs4.Core;
using M3 = System.Windows.Media.Media3D;
using Mesh = HelixToolkit.SharpDX.MeshGeometry3D;
using W = System.Windows;
using WM = System.Windows.Media;

namespace KbmToDs4.Gui;

/// <summary>
/// The rendered controller. The model is "Playstation 5 Dualsense" by AHarmlessPotato (CC BY 4.0), split by button and
/// without the brand marks; see Assets/Controller/CREDITS.md. Drawn with physically based materials (HelixToolkit).
/// </summary>
internal sealed class ControllerModel : IDisposable
{
    public const double HomeYaw = -16, HomePitch = 24;
    private const double Distance = 7;
    private const double Scale = 345; // canvas units per model unit at the center (the model is 2 units wide)

    private sealed class Part
    {
        public readonly List<(PBRMaterial Material, Color4 Base)> Materials = new();
        public readonly M3.TranslateTransform3D Move = new();
        public M3.Point3D Anchor;
        public M3.Vector3D Press;
        public MeshGeometryModel3D? Overlay; // only visible while highlighted
        public PBRMaterial? OverlayMaterial;
    }

    private readonly Dictionary<Ds4Control, Part> _parts = new();
    private readonly List<(Ds4Control Control, Vector3[] P, int[] I, Vector3 Min, Vector3 Max)> _solids = new(); // for clicks
    private readonly GroupModel3D _root = new();
    private readonly M3.AxisAngleRotation3D _yaw = new(new(0, 1, 0), HomeYaw), _pitch = new(new(1, 0, 0), HomePitch);
    private readonly M3.AxisAngleRotation3D _leftTilt = new(new(1, 0, 0), 0), _rightTilt = new(new(1, 0, 0), 0);
    private readonly PerspectiveCamera _camera = new();
    private readonly List<PBRMaterial> _led = new();
    private readonly DefaultEffectsManager _effects = new();
    private double _zoom = 1, _canvasScale = 1;

    public Viewport3DX Viewport { get; }

    /// <param name="glow">Color of the soft light behind the controller.</param>
    public ControllerModel(WM.Color background, WM.Color glow)
    {
        Viewport = new Viewport3DX
        {
            EffectsManager = _effects, Camera = _camera, BackgroundColor = background, IsHitTestVisible = false, Focusable = false,
            ShowViewCube = false, ShowCoordinateSystem = false, MSAA = MSAALevel.Eight, FXAALevel = FXAALevel.None,
            EnableSSAO = true, SSAOSamplingRadius = 0.12, SSAOIntensity = 1.2, SSAOQuality = SSAOQuality.High, IsShadowMappingEnabled = true,
            IsInertiaEnabled = false, IsPanEnabled = false, IsRotationEnabled = false, IsZoomEnabled = false, EnableCursorPosition = false,
        };
        _root.Transform = new M3.Transform3DGroup { Children = { new M3.RotateTransform3D(_yaw), new M3.RotateTransform3D(_pitch) } };
        Viewport.Items.Add(new EnvironmentMap3D { Texture = Studio.Environment(), SkipRendering = true });
        Viewport.Items.Add(new ShadowMap3D { Resolution = new(2048, 2048), AutoCoverCompleteScene = true, IsSceneDynamic = true, Intensity = 0.55, Bias = 0.002 });
        Viewport.Items.Add(new PostEffectBloom { EffectName = "glow", ThresholdColor = WM.Color.FromRgb(110, 110, 110), NumberOfBlurPass = 3, BloomCombineIntensity = 0.45 });
        Viewport.Items.Add(new AmbientLight3D { Color = WM.Color.FromRgb(6, 6, 8) });
        Viewport.Items.Add(new DirectionalLight3D { Color = WM.Color.FromRgb(135, 131, 125), Direction = new(0.75, -1, -0.8) });
        var gradient = new WM.RadialGradientBrush(glow, background) { RadiusX = 0.42, RadiusY = 0.62 };
        Viewport.Items.Add(new ScreenQuadModel3D { Texture = Picture(512, d => d.DrawRectangle(gradient, null, new(0, 0, 512, 512))) });
        Load();
        AddExtras();
        Viewport.Items.Add(_root);
        _camera.UpDirection = new(0, 1, 0);
        _camera.LookDirection = new(0, 0, -Distance);
        _camera.Position = new(0, 0, Distance);
        _camera.NearPlaneDistance = 1;
        _camera.FarPlaneDistance = 20;
        SetLed(WM.Color.FromRgb(56, 150, 255));
    }

    // ------------------------------------------------------------------ loading

    private static Stream Asset(string name) => Assembly.GetExecutingAssembly().GetManifestResourceStream("Controller." + name)
        ?? throw new InvalidOperationException("Missing resource " + name);

    private static TextureModel Texture(string name)
    {
        var ms = new MemoryStream();
        using (var s = Asset(name)) s.CopyTo(ms);
        ms.Position = 0;
        return TextureModel.Create(ms)!;
    }

    private static PBRMaterial Pbr(Color4 color, double metal, double rough) => new()
    {
        AlbedoColor = color, MetallicFactor = metal, RoughnessFactor = rough, AmbientOcclusionFactor = 1, ReflectanceFactor = 0.5,
        RenderEnvironmentMap = true, IrradianceMap = Studio.Irradiance(), RenderIrradianceMap = true, RenderShadowMap = true, EnableAutoTangent = false,
    };

    private void Load()
    {
        var shell = new Color4(0.98f, 1f, 0.955f, 1);
        var (bodyColor, bodyRough, bodyNormal) = (Texture("body_color.jpg"), Texture("body_rough.jpg"), Texture("body_normal.png"));
        var (partsColor, partsRough, partsNormal) = (Texture("parts_color.png"), Texture("parts_rough.jpg"), Texture("parts_normal.jpg"));
        var (backRough, backNormal) = (Texture("back_rough.jpg"), Texture("back_normal.jpg"));
        var ledMap = Texture("led.jpg");

        PBRMaterial Make(int kind)
        {
            var m = Pbr(kind == 2 ? new Color4(0.62f, 0.62f, 0.62f, 1) : shell, 1, 1);
            (m.AlbedoMap, m.RoughnessMetallicMap, m.NormalMap) = kind switch
            {
                0 => (bodyColor, bodyRough, bodyNormal),
                1 => (partsColor, partsRough, partsNormal),
                _ => (null, backRough, backNormal),
            };
            m.RoughnessFactor = kind == 2 ? 0.9 : 0.72; // satin instead of chalk
            return m;
        }

        using var r = new BinaryReader(new BufferedStream(Asset("controller.bin"), 1 << 16));
        var groups = new Dictionary<Ds4Control, List<Vector3[]>>();
        var home = _root.Transform.Value;
        for (int count = r.ReadInt32(); count > 0; count--)
        {
            var key = r.ReadString().Split('|');
            int kind = r.ReadInt32(), n = r.ReadInt32();
            var mesh = new Mesh { Positions = new(n), Normals = new(n), Tangents = new(n), BiTangents = new(n), TextureCoordinates = new(n) };
            for (int i = 0; i < n; i++)
            {
                Vector3 V() => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                mesh.Positions.Add(V());
                var normal = V();
                var tangent = V();
                float w = r.ReadSingle();
                mesh.Normals.Add(normal);
                mesh.Tangents.Add(tangent);
                mesh.BiTangents.Add(Vector3.Cross(normal, tangent) * w);
                mesh.TextureCoordinates.Add(new Vector2(r.ReadSingle(), r.ReadSingle()));
            }
            int tris = r.ReadInt32();
            mesh.Indices = new IntCollection(tris);
            for (int i = 0; i < tris; i++) mesh.Indices.Add(r.ReadInt32());

            var material = Make(kind);
            var element = new MeshGeometryModel3D { Geometry = mesh, Material = material, CullMode = SharpDX.Direct3D11.CullMode.None, IsTransparent = key.Length > 2 };
            if (key[0] == "Led")
            {
                material.EmissiveMap = ledMap;
                _led.Add(material);
                element.PostEffects = "glow";
            }
            bool isButton = Enum.TryParse<Ds4Control>(key[0], out var control);
            AddSolid(control, mesh);
            if (!isButton)
            {
                _root.Children.Add(element);
                continue;
            }

            var part = PartOf(control);
            part.Materials.Add((material, shell));
            if (key.Length > 2 || control is Ds4Control.TouchpadClick or Ds4Control.L1 or Ds4Control.R1 or Ds4Control.L2 or Ds4Control.R2)
                (material.ClearCoatStrength, material.ClearCoatRoughness) = (0.6, key.Length > 2 ? 0.15 : 0.25);
            if (control is Ds4Control.L3 or Ds4Control.R3)
            {
                var pivot = new M3.Point3D(control == Ds4Control.L3 ? -0.318 : 0.318, 0, 0.24);
                element.Transform = new M3.Transform3DGroup
                    { Children = { part.Move, new M3.RotateTransform3D(control == Ds4Control.L3 ? _leftTilt : _rightTilt, pivot) } };
            }
            else element.Transform = part.Move;
            _root.Children.Add(element);
            if (!groups.TryGetValue(control, out var list)) groups[control] = list = new();
            list.Add(mesh.Positions.ToArray());
            list.Add(mesh.Normals.ToArray());
        }

        // Anchor: a point of the part that faces the viewer in the starting position
        foreach (var (control, data) in groups)
        {
            var seen = new List<(M3.Point3D P, M3.Point3D View)>();
            for (int k = 0; k < data.Count; k += 2)
                for (int i = 0; i < data[k].Length; i++)
                {
                    var (p, n) = (data[k][i], data[k + 1][i]);
                    if (home.Transform(new M3.Vector3D(n.X, n.Y, n.Z)).Z < 0.35) continue;
                    var point = new M3.Point3D(p.X, p.Y, p.Z);
                    seen.Add((point, home.Transform(point)));
                }
            if (control is Ds4Control.L2 or Ds4Control.R2) // mostly hidden behind the bumper: use the edge that shows
            {
                double top = seen.Max(s => s.View.Y);
                seen = seen.Where(s => s.View.Y > top - 0.03).ToList();
            }
            double cx = seen.Average(s => s.View.X), cy = seen.Average(s => s.View.Y);
            _parts[control].Anchor = seen.MinBy(s => Math.Pow(s.View.X - cx, 2) + Math.Pow(s.View.Y - cy, 2)).P;
        }
        foreach (var (control, part) in _parts)
            part.Press = control switch
            {
                Ds4Control.L2 or Ds4Control.R2 => new(0, -0.02, 0.02),
                Ds4Control.L1 or Ds4Control.R1 => new(0, -0.012, -0.008),
                Ds4Control.TouchpadClick or Ds4Control.Share or Ds4Control.Options => new(0, 0, -0.008),
                _ => new(0, 0, -0.018),
            };
    }

    private Part PartOf(Ds4Control c)
    {
        if (!_parts.TryGetValue(c, out var p)) _parts[c] = p = new Part();
        return p;
    }

    /// <summary>Pieces the original model does not have: a neutral PS button and the stick direction marks.</summary>
    private void AddExtras()
    {
        const float slope = 0.24f;
        var ringMaterial = Pbr(new Color4(0.02f, 0.02f, 0.02f, 1), 0, 0.4);
        _led.Add(ringMaterial);
        _root.Children.Add(new MeshGeometryModel3D
            { Geometry = ControllerMesh.Ring(0, 0.018f, 0.052f, 0.060f, 0, 360, 0.23f, 0.272f, slope), Material = ringMaterial, CullMode = SharpDX.Direct3D11.CullMode.None });

        var ps = PartOf(Ds4Control.PS);
        var black = new Color4(0.03f, 0.03f, 0.035f, 1);
        var disc = Pbr(black, 0, 0.35);
        var face = Pbr(new Color4(1, 1, 1, 1), 0, 0.35);
        face.AlbedoMap = Label("PS");
        ps.Materials.Add((disc, black));
        ps.Materials.Add((face, new Color4(1, 1, 1, 1)));
        ps.Press = new(0, 0, -0.008);
        ps.Anchor = new(0, 0.018, 0.272);
        foreach (var (mesh, material) in new[]
                 {
                     (ControllerMesh.Ring(0, 0.018f, 0, 0.050f, 0, 360, 0.23f, 0.271f, slope), disc),
                     (ControllerMesh.Decal(0, 0.018f, 0.0345f, 0.2718f, slope), face),
                 })
        {
            var e = new MeshGeometryModel3D { Geometry = mesh, Material = material, CullMode = SharpDX.Direct3D11.CullMode.None, Transform = ps.Move };
            AddSolid(Ds4Control.PS, mesh);
            _root.Children.Add(e);
        }

        void Mark(Ds4Control c, float x, float from, float sweep)
        {
            var part = PartOf(c);
            part.OverlayMaterial = Pbr(new Color4(0, 0, 0, 0), 0, 0.5);
            part.OverlayMaterial.RenderEnvironmentMap = false;
            part.Overlay = new MeshGeometryModel3D
            {
                Geometry = ControllerMesh.Ring(x, 0, 0.140f, 0.172f, from, sweep, 0.31f, 0.341f, 0), Material = part.OverlayMaterial,
                CullMode = SharpDX.Direct3D11.CullMode.None, IsTransparent = true,
            };
            double mid = (from + sweep / 2) * Math.PI / 180;
            if (sweep >= 360) mid = 0;
            double ax = x + Math.Cos(mid) * 0.156, ay = Math.Sin(mid) * 0.156;
            part.Anchor = new(ax, ay, 0.341);
            AddSolid(c, (Mesh)part.Overlay.Geometry!);
            _root.Children.Add(part.Overlay);
        }
        Mark(Ds4Control.LeftStickRight, -0.318f, -41, 82);
        Mark(Ds4Control.LeftStickUp, -0.318f, 49, 82);
        Mark(Ds4Control.LeftStickLeft, -0.318f, 139, 82);
        Mark(Ds4Control.LeftStickDown, -0.318f, 229, 82);
        Mark(Ds4Control.RightStickMouse, 0.318f, 0, 360);
    }

    private static TextureModel Label(string text) => Picture(256, d =>
    {
        d.DrawRectangle(new WM.SolidColorBrush(WM.Color.FromRgb(46, 46, 50)), null, new(0, 0, 256, 256));
        var t = new WM.FormattedText(text, System.Globalization.CultureInfo.InvariantCulture, W.FlowDirection.LeftToRight,
            new WM.Typeface(new WM.FontFamily("Segoe UI"), W.FontStyles.Normal, W.FontWeights.SemiBold, W.FontStretches.Normal), 170, WM.Brushes.White, 1);
        d.DrawText(t, new((256 - t.Width) / 2, (256 - t.Height) / 2));
    });

    private static TextureModel Picture(int size, Action<WM.DrawingContext> draw)
    {
        var visual = new WM.DrawingVisual();
        using (var d = visual.RenderOpen()) draw(d);
        var bitmap = new WM.Imaging.RenderTargetBitmap(size, size, 96, 96, WM.PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var png = new WM.Imaging.PngBitmapEncoder { Frames = { WM.Imaging.BitmapFrame.Create(bitmap) } };
        var ms = new MemoryStream();
        png.Save(ms);
        ms.Position = 0;
        return TextureModel.Create(ms)!;
    }

    // ------------------------------------------------------------------ view

    public double Yaw => _yaw.Angle;
    public double Pitch => _pitch.Angle;
    public double Zoom => _zoom;

    /// <param name="canvasScale">Screen units per canvas unit, so the model keeps its place between the cards.</param>
    public void SetView(double yaw, double pitch, double zoom, double canvasScale)
    {
        _yaw.Angle = yaw;
        _pitch.Angle = Math.Clamp(pitch, -85, 85);
        _zoom = Math.Clamp(zoom, 0.6, 2.5);
        _canvasScale = canvasScale;
        if (Viewport.ActualHeight > 1)
            _camera.FieldOfView = 2 * Math.Atan(Viewport.ActualHeight / 2 / (Scale * _zoom * canvasScale * Distance)) * 180 / Math.PI;
    }

    /// <summary>Position of a control on the viewport.</summary>
    public W.Point Project(Ds4Control c)
    {
        var p = _root.Transform.Transform(_parts[c].Anchor);
        double k = Scale * _zoom * _canvasScale * Distance / (Distance - p.Z);
        return new(Viewport.ActualWidth / 2 + p.X * k, Viewport.ActualHeight / 2 - p.Y * k);
    }

    private void AddSolid(Ds4Control c, Mesh m)
    {
        var p = m.Positions!.ToArray();
        _solids.Add((c, p, m.Indices!.ToArray(), p.Aggregate(Vector3.Min), p.Aggregate(Vector3.Max)));
    }

    /// <summary>Control under a point of the viewport. Computed from the shapes, so it does not depend on the last drawn frame.</summary>
    public Ds4Control HitTest(W.Point point)
    {
        var inverse = _root.Transform.Value;
        inverse.Invert();
        double k = Scale * _zoom * _canvasScale;
        var eye = inverse.Transform(new M3.Point3D(0, 0, Distance));
        var to = inverse.Transform(new M3.Point3D((point.X - Viewport.ActualWidth / 2) / k, (Viewport.ActualHeight / 2 - point.Y) / k, 0));
        var o = new Vector3((float)eye.X, (float)eye.Y, (float)eye.Z);
        var d = Vector3.Normalize(new Vector3((float)(to.X - eye.X), (float)(to.Y - eye.Y), (float)(to.Z - eye.Z)));
        var (best, found) = (float.MaxValue, Ds4Control.None);
        foreach (var (control, p, index, min, max) in _solids)
        {
            var (a, b) = ((min - o) / d, (max - o) / d);
            var (near, far) = (Vector3.Min(a, b), Vector3.Max(a, b));
            float enter = Math.Max(near.X, Math.Max(near.Y, near.Z));
            if (enter > Math.Min(far.X, Math.Min(far.Y, far.Z)) || enter > best) continue;
            for (int i = 0; i < index.Length; i += 3)
            {
                var v = p[index[i]];
                var (e1, e2) = (p[index[i + 1]] - v, p[index[i + 2]] - v);
                var h = Vector3.Cross(d, e2);
                float det = Vector3.Dot(e1, h);
                if (Math.Abs(det) < 1e-12f) continue;
                var s = o - v;
                float u = Vector3.Dot(s, h) / det;
                if (u is < -1e-3f or > 1.001f) continue;
                var q = Vector3.Cross(s, e1);
                float w = Vector3.Dot(d, q) / det, t = Vector3.Dot(e2, q) / det;
                if (w < -1e-3f || u + w > 1.001f || t <= 0 || t >= best) continue;
                (best, found) = (t, control);
            }
        }
        return found;
    }

    // ------------------------------------------------------------------ live state

    private static Color4 ToColor4(WM.Color c, double k = 1) => new((float)(c.R / 255.0 * k), (float)(c.G / 255.0 * k), (float)(c.B / 255.0 * k), 1);

    public void SetLed(WM.Color c)
    {
        foreach (var m in _led) m.EmissiveColor = ToColor4(c, 1.05);
    }

    /// <param name="strength">0 = normal look, 1 = fully lit in the given color.</param>
    public void Highlight(Ds4Control c, WM.Color color, double strength, bool pressed)
    {
        var part = _parts[c];
        var tint = ToColor4(color);
        foreach (var (m, b) in part.Materials)
        {
            float k = (float)strength;
            m.AlbedoColor = new Color4(b.Red + (tint.Red - b.Red) * k, b.Green + (tint.Green - b.Green) * k, b.Blue + (tint.Blue - b.Blue) * k, b.Alpha);
            m.EmissiveColor = ToColor4(color, strength * 0.55);
        }
        if (part.OverlayMaterial != null)
        {
            part.OverlayMaterial.AlbedoColor = new Color4(tint.Red, tint.Green, tint.Blue, (float)Math.Min(1, strength * 1.1));
            part.OverlayMaterial.EmissiveColor = ToColor4(color, strength * 0.7);
        }
        (part.Move.OffsetX, part.Move.OffsetY, part.Move.OffsetZ) = pressed ? (part.Press.X, part.Press.Y, part.Press.Z) : (0, 0, 0);
    }

    public void Tilt(bool left, byte ax, byte ay)
    {
        var r = left ? _leftTilt : _rightTilt;
        double x = (ax - 128) / 127.0, y = (128 - ay) / 127.0, len = Math.Min(1, Math.Sqrt(x * x + y * y));
        if (len > 0.01) r.Axis = new(-y, x, 0);
        r.Angle = len > 0.01 ? len * 20 : 0;
    }

    public void Dispose()
    {
        Viewport.Items.Clear();
        Viewport.Dispose();
        _effects.Dispose();
    }

    /// <summary>Procedural photo studio (soft boxes on a dark room) used for reflections and soft light.</summary>
    private static class Studio
    {
        private static byte[]? _environment, _irradiance;

        public static TextureModel Environment() => TextureModel.Create(new MemoryStream(_environment ??= Cube(64, 7)))!;

        public static TextureModel Irradiance() => TextureModel.Create(new MemoryStream(_irradiance ??= Cube(8, 1, 1)))!;

        private static float Box(float v, float half, float soft) => Math.Clamp((half - Math.Abs(v)) / soft + 0.5f, 0, 1);

        private static Vector3 Light(Vector3 d)
        {
            var c = new Vector3(0.085f, 0.088f, 0.096f) + new Vector3(0.05f, 0.05f, 0.055f) * Math.Max(0, d.Y);
            // key light above, narrow window on the left, cool rim light behind on the right, weak fill in front
            if (d.Y > 0.05f) c += new Vector3(2.7f, 2.64f, 2.55f) * Box(d.X / d.Y + 0.25f, 0.85f, 0.12f) * Box(d.Z / d.Y - 0.8f, 0.42f, 0.1f);
            if (d.X < -0.05f) c += new Vector3(2.2f, 2.2f, 2.2f) * Box(d.Y / -d.X - 0.1f, 0.9f, 0.12f) * Box(d.Z / -d.X - 0.35f, 0.18f, 0.08f);
            if (d.X > 0.05f) c += new Vector3(0.95f, 1.2f, 1.75f) * Box(d.Y / d.X - 0.1f, 1.0f, 0.15f) * Box(d.Z / d.X + 0.25f, 0.3f, 0.1f);
            if (d.Z > 0.05f) c += new Vector3(0.62f, 0.62f, 0.62f) * Box(d.X / d.Z, 1.0f, 0.8f) * Box(d.Y / d.Z, 0.7f, 0.6f);
            return c;
        }

        private static Vector3 Direction(int face, float u, float v) => Vector3.Normalize(face switch
        {
            0 => new(1, -v, -u), 1 => new(-1, -v, u), 2 => new(u, 1, v), 3 => new(u, -1, -v), 4 => new(u, -v, 1), _ => new(-u, -v, -1),
        });

        /// <summary>DDS cube map with half-float pixels; every smaller mip is blurred more, for rougher surfaces.</summary>
        private static byte[] Cube(int size, int mips, float roughness = 0)
        {
            const int grid = 20;
            var samples = new (Vector3 D, Vector3 L, float W)[6 * grid * grid];
            for (int i = 0; i < samples.Length; i++)
            {
                float u = (i % grid + 0.5f) / grid * 2 - 1, v = (i / grid % grid + 0.5f) / grid * 2 - 1;
                var d = Direction(i / (grid * grid), u, v);
                samples[i] = (d, Light(d), 1 / MathF.Pow(1 + u * u + v * v, 1.5f));
            }
            var ms = new MemoryStream();
            using var w = new BinaryWriter(ms);
            w.Write(0x20534444);
            foreach (int x in new[] { 124, 0x2100F, size, size, size * 8, 0, mips }) w.Write(x);
            for (int i = 0; i < 11; i++) w.Write(0);
            foreach (int x in new[] { 32, 4, 113, 0, 0, 0, 0, 0, 0x401008, 0xFE00, 0, 0, 0 }) w.Write(x);
            for (int face = 0; face < 6; face++)
                for (int mip = 0; mip < mips; mip++)
                {
                    int n = Math.Max(1, size >> mip);
                    float rough = roughness > 0 ? roughness : mip / (float)Math.Max(1, mips - 1), power = rough >= 1 ? 1 : 2 / MathF.Pow(rough, 4) - 1;
                    var line = new Vector3[n * n];
                    int f = face;
                    Parallel.For(0, n * n, i =>
                    {
                        var d = Direction(f, (i % n + 0.5f) / n * 2 - 1, (i / n + 0.5f) / n * 2 - 1);
                        if (rough < 0.3f) { line[i] = Light(d); return; }
                        var (sum, total) = (Vector3.Zero, 0f);
                        foreach (var s in samples)
                        {
                            float k = Vector3.Dot(s.D, d);
                            if (k <= 0) continue;
                            k = MathF.Pow(k, power) * s.W;
                            sum += s.L * k;
                            total += k;
                        }
                        line[i] = total > 1e-6f ? sum / total : Light(d);
                    });
                    foreach (var c in line)
                    {
                        w.Write((System.Half)c.X); w.Write((System.Half)c.Y); w.Write((System.Half)c.Z); w.Write((System.Half)1f);
                    }
                }
            w.Flush();
            return ms.ToArray();
        }
    }
}
