using System.Runtime.InteropServices;

namespace KbmToDs4.Core;

/// <summary>
/// Finds which virtual-key types the apostrophe (') on the user's keyboard layout.
/// It is VK_OEM_7 on US keyboards but VK_OEM_3 on Brazilian ABNT2, so it cannot be hard-coded.
/// </summary>
public static class KeyboardLayout
{
    private const int VkOem7 = 0xDE;
    private const uint MapVkToChar = 2;

    public static int ApostropheVk { get; } = FindApostrophe();

    /// <summary>True for the punctuation keys whose character depends on the layout.</summary>
    public static bool IsOemKey(int vk) => vk is >= 0xBA and <= 0xE2;

    /// <summary>Character printed on an OEM key, or null if the layout has none.</summary>
    public static string? OemChar(int vk)
    {
        if (!IsOemKey(vk)) return null;
        // The high bit only flags dead keys (e.g. ~ and ´).
        char c = (char)(MapVirtualKeyW((uint)vk, MapVkToChar) & 0xFFFF);
        return c > ' ' ? c.ToString() : null;
    }

    private static int FindApostrophe()
    {
        short r = VkKeyScanW('\'');
        int vk = r & 0xFF;
        // Layouts that type ' from a number key (e.g. French) fall back to VK_OEM_7.
        return r != -1 && IsOemKey(vk) ? vk : VkOem7;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern short VkKeyScanW(char ch);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKeyW(uint uCode, uint uMapType);
}
