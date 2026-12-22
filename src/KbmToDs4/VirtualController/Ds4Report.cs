using KbmToDs4.Core;

namespace KbmToDs4.Virtual;

/// <summary>Relatório lógico do DS4. Eixos 0–255 (128 = centro; Y: 0 = cima, 255 = baixo).</summary>
public struct Ds4Report : IEquatable<Ds4Report>
{
    public byte LX, LY, RX, RY, L2, R2;

    /// <summary>Bitmask de <see cref="Ds4Control"/> (inclui direções do analógico, úteis no diagnóstico).</summary>
    public int Buttons;

    public static Ds4Report Neutral => new() { LX = 128, LY = 128, RX = 128, RY = 128 };

    public readonly bool IsPressed(Ds4Control c) => Ds4ControlInfo.IsSet(Buttons, c);

    public static byte AxisToByte(double v)
    {
        v = Math.Clamp(v, -1.0, 1.0);
        int b = v >= 0 ? 128 + (int)Math.Round(v * 127.0) : 128 + (int)Math.Round(v * 128.0);
        return (byte)Math.Clamp(b, 0, 255);
    }

    public readonly bool Equals(Ds4Report o) =>
        LX == o.LX && LY == o.LY && RX == o.RX && RY == o.RY && L2 == o.L2 && R2 == o.R2 && Buttons == o.Buttons;

    public override readonly bool Equals(object? obj) => obj is Ds4Report r && Equals(r);

    public override readonly int GetHashCode() => HashCode.Combine(LX, LY, RX, RY, L2, R2, Buttons);
}
