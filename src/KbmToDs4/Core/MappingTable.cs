namespace KbmToDs4.Core;

/// <summary>
/// Tabela imutável de consulta O(1) usada dentro dos callbacks dos hooks.
/// É gerada pelo MappingValidator e trocada atomicamente (referência volatile).
/// </summary>
public sealed class MappingTable
{
    public readonly Ds4Control[] KeyMap = new Ds4Control[256];
    public readonly Ds4Control[] MouseButtonMap = new Ds4Control[5];
    public readonly Ds4Control[] WheelMap = new Ds4Control[2];
    public bool MouseMoveToRightStick;

    public static readonly MappingTable Empty = new();
}
