namespace KbmToDs4.Core;

public enum PhysicalKind : byte
{
    None = 0,
    Key,
    MouseButton,
    Wheel,
    MouseMove,
}

/// <summary>
/// Uma entrada física (tecla, botão do mouse, scroll ou movimento do mouse).
/// Serializada como "Key:W", "Mouse:Left", "Wheel:Up", "Mouse:Move".
/// </summary>
public readonly record struct PhysicalInput(PhysicalKind Kind, int Code)
{
    public const int MouseLeft = 0, MouseRight = 1, MouseMiddle = 2, MouseX1 = 3, MouseX2 = 4;
    public const int WheelUp = 0, WheelDown = 1;

    private static readonly string[] ButtonIds = { "Left", "Right", "Middle", "X1", "X2" };
    private static readonly string[] ButtonNames =
    {
        "Left Click (LMB)", "Right Click (RMB)", "Middle Click (MMB)", "Side 1 (M4)", "Side 2 (M5)",
    };

    public static readonly PhysicalInput MouseMove = new(PhysicalKind.MouseMove, 0);

    public static PhysicalInput FromKey(int vk) => new(PhysicalKind.Key, vk & 0xFF);
    public static PhysicalInput FromMouseButton(int button) => new(PhysicalKind.MouseButton, button);
    public static PhysicalInput FromWheel(int direction) => new(PhysicalKind.Wheel, direction);

    public bool IsNone => Kind == PhysicalKind.None;

    public string ToId() => Kind switch
    {
        PhysicalKind.Key => "Key:" + ((Keys)Code).ToString(),
        PhysicalKind.MouseButton => "Mouse:" + ButtonIds[Code],
        PhysicalKind.Wheel => Code == WheelUp ? "Wheel:Up" : "Wheel:Down",
        PhysicalKind.MouseMove => "Mouse:Move",
        _ => string.Empty,
    };

    public string DisplayName => Kind switch
    {
        PhysicalKind.Key => KeyDisplayName(Code),
        PhysicalKind.MouseButton => ButtonNames[Code],
        PhysicalKind.Wheel => Code == WheelUp ? "Wheel Up" : "Wheel Down",
        PhysicalKind.MouseMove => "Mouse Movement",
        _ => "—",
    };

    public override string ToString() => DisplayName;

    public static bool TryParse(string? id, out PhysicalInput input)
    {
        input = default;
        if (string.IsNullOrWhiteSpace(id)) return false;
        int sep = id.IndexOf(':');
        if (sep <= 0) return false;

        string kind = id[..sep].Trim();
        string value = id[(sep + 1)..].Trim();

        switch (kind.ToLowerInvariant())
        {
            case "key":
                if (Enum.TryParse<Keys>(value, true, out var k) && (int)k is > 0 and < 256)
                {
                    input = FromKey((int)k);
                    return true;
                }
                return false;

            case "mouse":
                if (value.Equals("Move", StringComparison.OrdinalIgnoreCase))
                {
                    input = MouseMove;
                    return true;
                }
                int b = Array.FindIndex(ButtonIds, n => n.Equals(value, StringComparison.OrdinalIgnoreCase));
                if (b < 0) return false;
                input = FromMouseButton(b);
                return true;

            case "wheel":
                if (value.Equals("Up", StringComparison.OrdinalIgnoreCase)) { input = FromWheel(WheelUp); return true; }
                if (value.Equals("Down", StringComparison.OrdinalIgnoreCase)) { input = FromWheel(WheelDown); return true; }
                return false;
        }
        return false;
    }

    public static string KeyDisplayName(int vk) => vk switch
    {
        _ when vk == KeyboardLayout.ApostropheVk => "' (apostrophe)",
        0x13 => "Pause/Break",
        0x20 => "Space",
        0x09 => "Tab",
        0x1B => "Esc",
        0x0D => "Enter",
        0x08 => "Backspace",
        0x14 => "Caps Lock",
        0xA0 => "Left Shift",
        0xA1 => "Right Shift",
        0xA2 => "Left Ctrl",
        0xA3 => "Right Ctrl",
        0xA4 => "Left Alt",
        0xA5 => "Right Alt",
        0x91 => "Scroll Lock",
        >= 0x30 and <= 0x39 => ((char)vk).ToString(),
        >= 0x41 and <= 0x5A => ((char)vk).ToString(),
        _ => KeyboardLayout.OemChar(vk) ?? ((Keys)vk).ToString(),
    };
}
