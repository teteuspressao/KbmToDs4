namespace KbmToDs4.Core;

/// <summary>
/// Comandos lógicos do DualShock 4. Cada valor ocupa um bit (1 &lt;&lt; valor) no bitmask de estado,
/// por isso o enum precisa ficar abaixo de 31 entradas.
/// </summary>
public enum Ds4Control
{
    None = 0,

    // Analógico esquerdo (digital → eixo)
    LeftStickUp,
    LeftStickDown,
    LeftStickLeft,
    LeftStickRight,

    // Analógico direito (movimento do mouse)
    RightStickMouse,

    L3,
    R3,
    L1,
    R1,
    L2,
    R2,

    Cross,
    Square,
    Triangle,
    Circle,

    DpadUp,
    DpadDown,
    DpadLeft,
    DpadRight,

    Share,
    Options,
    PS,
    TouchpadClick,
}

public static class Ds4ControlInfo
{
    public static readonly Ds4Control[] All =
        Enum.GetValues<Ds4Control>().Where(c => c != Ds4Control.None).ToArray();

    /// <summary>Botões digitais reais do DS4 (exclui direções do analógico e o eixo do mouse).</summary>
    public static readonly Ds4Control[] DigitalButtons =
    {
        Ds4Control.L1, Ds4Control.R1, Ds4Control.L2, Ds4Control.R2, Ds4Control.L3, Ds4Control.R3,
        Ds4Control.Cross, Ds4Control.Square, Ds4Control.Triangle, Ds4Control.Circle,
        Ds4Control.DpadUp, Ds4Control.DpadDown, Ds4Control.DpadLeft, Ds4Control.DpadRight,
        Ds4Control.Share, Ds4Control.Options, Ds4Control.PS, Ds4Control.TouchpadClick,
    };

    public static readonly (string Group, Ds4Control[] Controls)[] Groups =
    {
        ("Sticks", new[]
        {
            Ds4Control.LeftStickUp, Ds4Control.LeftStickDown, Ds4Control.LeftStickLeft, Ds4Control.LeftStickRight,
            Ds4Control.RightStickMouse, Ds4Control.L3, Ds4Control.R3,
        }),
        ("Triggers & Bumpers", new[] { Ds4Control.R2, Ds4Control.L2, Ds4Control.R1, Ds4Control.L1 }),
        ("Face Buttons", new[] { Ds4Control.Cross, Ds4Control.Square, Ds4Control.Triangle, Ds4Control.Circle }),
        ("D-Pad", new[] { Ds4Control.DpadUp, Ds4Control.DpadDown, Ds4Control.DpadLeft, Ds4Control.DpadRight }),
        ("System", new[] { Ds4Control.Share, Ds4Control.Options, Ds4Control.PS, Ds4Control.TouchpadClick }),
    };

    public static int Bit(Ds4Control c) => 1 << (int)c;

    public static bool IsSet(int mask, Ds4Control c) => (mask & Bit(c)) != 0;

    public static string DisplayName(Ds4Control c) => c switch
    {
        Ds4Control.LeftStickUp => "Left Stick ↑ (LY)",
        Ds4Control.LeftStickDown => "Left Stick ↓ (LY)",
        Ds4Control.LeftStickLeft => "Left Stick ← (LX)",
        Ds4Control.LeftStickRight => "Left Stick → (LX)",
        Ds4Control.RightStickMouse => "Right Stick (RX/RY)",
        Ds4Control.Cross => "Cross (X)",
        Ds4Control.Square => "Square (□)",
        Ds4Control.Triangle => "Triangle (△)",
        Ds4Control.Circle => "Circle (O)",
        Ds4Control.DpadUp => "D-Pad Up",
        Ds4Control.DpadDown => "D-Pad Down",
        Ds4Control.DpadLeft => "D-Pad Left",
        Ds4Control.DpadRight => "D-Pad Right",
        Ds4Control.TouchpadClick => "Touchpad Click",
        _ => c.ToString(),
    };

    public static string ShortName(Ds4Control c) => c switch
    {
        Ds4Control.Cross => "X",
        Ds4Control.Square => "□",
        Ds4Control.Triangle => "△",
        Ds4Control.Circle => "O",
        Ds4Control.DpadUp => "↑",
        Ds4Control.DpadDown => "↓",
        Ds4Control.DpadLeft => "←",
        Ds4Control.DpadRight => "→",
        Ds4Control.TouchpadClick => "TPad",
        _ => c.ToString(),
    };
}
