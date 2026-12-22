using KbmToDs4.Aim;
using KbmToDs4.Core;
using KbmToDs4.Mapping;

namespace KbmToDs4.Config;

/// <summary>Perfil serializado em JSON (pasta "profiles" ao lado do executável).</summary>
public sealed class Profile
{
    public int Version { get; set; } = 2;
    public string Name { get; set; } = "Default 1:1";

    /// <summary>Virtual-key do atalho de toggle. Padrão: a tecla que digita ' no teclado do usuário.</summary>
    public int ToggleVk { get; set; } = KeyboardLayout.ApostropheVk;

    /// <summary>Virtual-key da emergência (desliga o modo e libera o cursor). Padrão: VK_PAUSE = 0x13.</summary>
    public int EmergencyVk { get; set; } = 0x13;

    // Mira
    public double SensX { get; set; } = 1.0;
    public double SensY { get; set; } = 1.0;
    public double AntiDeadzone { get; set; } = 0.15;
    public double Smoothing { get; set; } = 0.35;
    public ResponseCurve Curve { get; set; } = ResponseCurve.Linear;
    public double CurveExponent { get; set; } = 1.6;
    public double FullScaleSpeed { get; set; } = 3000;
    public int StopTimeoutMs { get; set; } = 20;
    public bool InvertY { get; set; }

    /// <summary>Janela (ms) usada para calcular a direção do mouse. Maior = ângulo mais fino, um pouco mais de atraso.</summary>
    public int DirectionWindowMs { get; set; } = 12;

    // Loop / comportamento
    public int PollHz { get; set; } = 250;
    public int WheelPulseMs { get; set; } = 60;
    public bool NormalizeDiagonal { get; set; } = true;
    public bool LockCursor { get; set; } = true;
    public bool HideCursor { get; set; } = true;

    /// <summary>Oculta os controles físicos via HidHide enquanto o app está aberto (jogos veem só o DS4 virtual).</summary>
    public bool HideRealControllers { get; set; }

    /// <summary>Comando DS4 → entrada física (ex.: "Cross": "Key:Space").</summary>
    public Dictionary<string, string> Mapping { get; set; } = new();

    public AimSettings ToAimSettings() =>
        new(SensX, SensY, AntiDeadzone, Smoothing, Curve, CurveExponent, FullScaleSpeed, StopTimeoutMs, InvertY, DirectionWindowMs);

    public static Profile CreateDefault() => new()
    {
        Mapping = MappingValidator.CreateDefault().ToDictionary(),
    };
}
