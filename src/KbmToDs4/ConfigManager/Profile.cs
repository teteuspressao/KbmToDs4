using KbmToDs4.Aim;
using KbmToDs4.Core;
using KbmToDs4.Mapping;

namespace KbmToDs4.Config;

/// <summary>Perfil serializado em JSON (pasta "profiles" ao lado do executável).</summary>
public sealed class Profile
{
    public int Version { get; set; } = 3;
    public string Name { get; set; } = "Perfect Profile (Default)";

    /// <summary>Virtual-key do atalho de toggle. Padrão: a tecla que digita ' no teclado do usuário.</summary>
    public int ToggleVk { get; set; } = KeyboardLayout.ApostropheVk;

    /// <summary>Virtual-key da emergência (desliga o modo e libera o cursor). Padrão: VK_PAUSE = 0x13.</summary>
    public int EmergencyVk { get; set; } = 0x13;

    // Mira — valores do Perfil Perfeito calibrado
    public double SensX { get; set; } = 0.52;
    public double SensY { get; set; } = 0.52;
    public double AntiDeadzone { get; set; } = 0.06;
    public double Smoothing { get; set; } = 0.05;
    public ResponseCurve Curve { get; set; } = ResponseCurve.Linear;
    public double CurveExponent { get; set; } = 4.8;
    public double FullScaleSpeed { get; set; } = 3643;

    /// <summary>Obsoleto na v2+ (o retorno ao centro é automático e sem perda). Mantido só para ler perfis antigos.</summary>
    public int StopTimeoutMs { get; set; } = 20;

    /// <summary>v2+: movimento acima de 100% guardado e entregue logo em seguida (ms de deflexão total).</summary>
    public int OverflowCarryMs { get; set; } = 22;

    /// <summary>v2+: precisão abaixo de 1 passo do analógico (movimentos lentos não viram zero).</summary>
    public bool SubLsbPrecision { get; set; } = true;

    public bool InvertY { get; set; }

    /// <summary>Janela (ms) usada para calcular a direção do mouse.</summary>
    public int DirectionWindowMs { get; set; } = 6;

    // Loop / comportamento
    public int PollHz { get; set; } = 1000;
    public int WheelPulseMs { get; set; } = 60;
    public bool NormalizeDiagonal { get; set; } = true;
    public bool LockCursor { get; set; } = true;
    public bool HideCursor { get; set; } = true;

    /// <summary>Oculta os controles físicos via HidHide enquanto o app está aberto (jogos veem só o DS4 virtual).</summary>
    public bool HideRealControllers { get; set; }

    /// <summary>Comando DS4 → entrada física (ex.: "Cross": "Key:Space").</summary>
    public Dictionary<string, string> Mapping { get; set; } = new();

    public AimSettings ToAimSettings() =>
        new(SensX, SensY, AntiDeadzone, Smoothing, Curve, CurveExponent, FullScaleSpeed, InvertY,
            DirectionWindowMs, OverflowCarryMs, SubLsbPrecision);

    public string AimSummary() =>
        $"Sens {SensX:0.00}x/{SensY:0.00}x · Speed {FullScaleSpeed:0} c/s · AD {AntiDeadzone * 100:0}% · Smooth {Smoothing * 100:0}% · Window {DirectionWindowMs} ms · Carry {OverflowCarryMs} ms · {PollHz} Hz";

    public static Profile CreateDefault() => new()
    {
        Version = 3,
        Name = "Perfect Profile (Default)",
        ToggleVk = KeyboardLayout.ApostropheVk,
        EmergencyVk = 0x13,
        SensX = 0.52,
        SensY = 0.52,
        AntiDeadzone = 0.06,
        Smoothing = 0.05,
        Curve = ResponseCurve.Linear,
        CurveExponent = 4.8,
        FullScaleSpeed = 3643,
        StopTimeoutMs = 20,
        OverflowCarryMs = 22,
        SubLsbPrecision = true,
        InvertY = false,
        DirectionWindowMs = 6,
        PollHz = 1000,
        WheelPulseMs = 60,
        NormalizeDiagonal = true,
        LockCursor = true,
        HideCursor = true,
        HideRealControllers = false,
        Mapping = new Dictionary<string, string>
        {
            ["LeftStickUp"] = "Key:W",
            ["LeftStickDown"] = "Key:S",
            ["LeftStickLeft"] = "Key:A",
            ["LeftStickRight"] = "Key:D",
            ["RightStickMouse"] = "Mouse:Move",
            ["R3"] = "Key:C",
            ["L2"] = "Mouse:Right",
            ["R2"] = "Mouse:Left",
            ["Cross"] = "Key:Space",
            ["Circle"] = "Mouse:X2",
            ["DpadUp"] = "Key:Up",
            ["DpadDown"] = "Key:B",
            ["DpadLeft"] = "Key:Left",
            ["DpadRight"] = "Key:Right",
            ["TouchpadClick"] = "Key:Tab",
        },
    };
}
