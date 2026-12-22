using KbmToDs4.Core;
using static KbmToDs4.Core.Native;

namespace KbmToDs4.Engine;

/// <summary>
/// Trava (ClipCursor 1×1 no centro da janela em foco) e oculta o cursor do sistema no Modo Controle.
/// A ocultação troca os cursores do sistema por um cursor transparente e é desfeita com SPI_SETCURSORS.
/// </summary>
internal static unsafe class CursorLock
{
    private static readonly object Gate = new();
    private static RECT _clip;
    private static bool _clipped, _hidden;

    private static readonly uint[] SystemCursorIds =
    {
        32512, 32513, 32514, 32515, 32516, 32640, 32641, 32642, 32643, 32644, 32645, 32646, 32648, 32649, 32650,
    };

    public static (int X, int Y) Engage(bool lockCursor, bool hideCursor)
    {
        lock (Gate)
        {
            var (cx, cy) = ForegroundCenter();
            if (lockCursor)
            {
                SetCursorPos(cx, cy);
                _clip = new RECT { Left = cx, Top = cy, Right = cx + 1, Bottom = cy + 1 };
                fixed (RECT* r = &_clip) ClipCursor(r);
                _clipped = true;
            }
            if (hideCursor) HideSystemCursors();
            return (cx, cy);
        }
    }

    /// <summary>Reaplica o clip (Alt+Tab, Ctrl+Alt+Del e UAC removem o clip silenciosamente).</summary>
    public static void Reapply()
    {
        lock (Gate)
        {
            if (!_clipped) return;
            fixed (RECT* r = &_clip) ClipCursor(r);
        }
    }

    public static void Release()
    {
        lock (Gate)
        {
            ClipCursor(null);
            _clipped = false;
            if (_hidden)
            {
                SystemParametersInfo(SPI_SETCURSORS, 0, 0, 0);
                _hidden = false;
            }
        }
    }

    /// <summary>Restauração incondicional (botão de emergência da GUI / saída do processo).</summary>
    public static void ForceRestore()
    {
        lock (Gate)
        {
            ClipCursor(null);
            _clipped = false;
            SystemParametersInfo(SPI_SETCURSORS, 0, 0, 0);
            _hidden = false;
        }
    }

    private static void HideSystemCursors()
    {
        if (_hidden) return;
        var andMask = new byte[32 * 4];
        Array.Fill(andMask, (byte)0xFF);
        var xorMask = new byte[32 * 4];
        nint hInst = GetModuleHandle(null);
        foreach (uint id in SystemCursorIds)
        {
            nint blank = CreateCursor(hInst, 0, 0, 32, 32, andMask, xorMask);
            if (blank != 0) SetSystemCursor(blank, id); // SetSystemCursor assume a posse do handle
        }
        _hidden = true;
    }

    private static (int X, int Y) ForegroundCenter()
    {
        nint hwnd = GetForegroundWindow();
        if (hwnd != 0 && GetClientRect(hwnd, out RECT rc) && rc.Right - rc.Left > 1 && rc.Bottom - rc.Top > 1)
        {
            var p = new POINT { X = (rc.Right - rc.Left) / 2, Y = (rc.Bottom - rc.Top) / 2 };
            if (ClientToScreen(hwnd, ref p)) return (p.X, p.Y);
        }
        return (GetSystemMetrics(SM_CXSCREEN) / 2, GetSystemMetrics(SM_CYSCREEN) / 2);
    }
}
