using System.Numerics;
using HelixToolkit;
using HelixToolkit.SharpDX;

namespace KbmToDs4.Gui;

/// <summary>Small shapes added to the controller model. "slope" tilts them so they follow the surface (z changes with y).</summary>
internal static class ControllerMesh
{
    /// <summary>Ring, part of one, or a disc (r0 = 0), raised from z0 to z1. Angles in degrees, counterclockwise from the right.</summary>
    public static MeshGeometry3D Ring(float cx, float cy, float r0, float r1, float from, float sweep, float z0, float z1, float slope)
    {
        var m = New();
        int n = Math.Max(8, (int)(sweep / 5));
        var up = Vector3.Normalize(new Vector3(0, -slope, 1));
        Vector3 Dir(int i)
        {
            var (s, c) = MathF.SinCos((from + sweep * i / n) * MathF.PI / 180);
            return new(c, s, 0);
        }
        Vector3 P(Vector3 d, float r, float z) => new(cx + d.X * r, cy + d.Y * r, z + slope * d.Y * r);
        float edge = Math.Min(0.006f, (r1 - r0) / 3);
        for (int i = 0; i < n; i++)
        {
            var (a, b) = (Dir(i), Dir(i + 1));
            var (ua, ub) = (Vector3.Normalize(a + up), Vector3.Normalize(b + up));
            Quad(m, P(a, r0, z1), up, P(a, r1 - edge, z1), up, P(b, r1 - edge, z1), up, P(b, r0, z1), up);
            Quad(m, P(a, r1 - edge, z1), up, P(a, r1, z1 - edge), ua, P(b, r1, z1 - edge), ub, P(b, r1 - edge, z1), up);
            Quad(m, P(a, r1, z1 - edge), a, P(a, r1, z0), a, P(b, r1, z0), b, P(b, r1, z1 - edge), b);
            if (r0 > 0) Quad(m, P(a, r0, z0), -a, P(a, r0, z1), -a, P(b, r0, z1), -b, P(b, r0, z0), -b);
        }
        return m;
    }

    /// <summary>Textured square facing the viewer.</summary>
    public static MeshGeometry3D Decal(float cx, float cy, float half, float z, float slope)
    {
        var m = New();
        var up = Vector3.Normalize(new Vector3(0, -slope, 1));
        Vector3 P(float x, float y) => new(cx + x, cy + y, z + slope * y);
        Quad(m, P(-half, -half), up, P(half, -half), up, P(half, half), up, P(-half, half), up);
        m.TextureCoordinates = new Vector2Collection { new(0, 1), new(1, 1), new(1, 0), new(0, 0) };
        return m;
    }

    private static MeshGeometry3D New() => new() { Positions = new(), Normals = new(), Indices = new(), TextureCoordinates = new() };

    private static void Quad(MeshGeometry3D m, Vector3 a, Vector3 na, Vector3 b, Vector3 nb, Vector3 c, Vector3 nc, Vector3 d, Vector3 nd)
    {
        int k = m.Positions!.Count;
        foreach (var (p, n) in new[] { (a, na), (b, nb), (c, nc), (d, nd) })
        {
            m.Positions.Add(p);
            m.Normals!.Add(n);
            m.TextureCoordinates!.Add(Vector2.Zero);
        }
        foreach (int i in new[] { 0, 1, 2, 0, 2, 3 }) m.Indices!.Add(k + i);
    }
}
