using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using KbmToDs4.Core;
using static KbmToDs4.Core.Native;

namespace KbmToDs4.Input;

/// <summary>
/// Hooks globais WH_KEYBOARD_LL / WH_MOUSE_LL + Raw Input (deltas reais do sensor, sem aceleração do Windows),
/// todos numa thread dedicada com message loop próprio. A GUI nunca bloqueia esta thread.
///
/// Regras dos callbacks (precisam retornar em microssegundos, senão o Windows remove o hook):
///   - sem alocação, sem lock, sem I/O; só leituras volatile e Interlocked no InputState.
/// </summary>
public sealed unsafe class LowLevelInputHook : IDisposable
{
    private readonly InputState _state;
    private readonly ManualResetEventSlim _ready = new(false);
    private Thread? _thread;
    private uint _threadId;
    private nint _kbHook, _msHook, _rawHwnd;
    private HookProc? _kbProc, _msProc; // referências mantidas vivas contra o GC
    private Exception? _startError;

    private volatile bool _active;
    private volatile bool _lockCursor = true;
    private volatile MappingTable _table = MappingTable.Empty;
    private volatile int _toggleVk = 0xDE;     // VK_OEM_7 (')
    private volatile int _emergencyVk = 0x13;  // VK_PAUSE
    private volatile int _wheelPulseMs = 60;
    private volatile int _centerX, _centerY;
    private volatile Func<PhysicalInput, bool>? _capture;

    private long _lastRawTimestamp;
    private int _lastPtX, _lastPtY;
    private bool _toggleHeld;
    private readonly bool[] _swallowKeyUp = new bool[256];
    private readonly bool[] _swallowMouseUp = new bool[5];

    public LowLevelInputHook(InputState state) => _state = state;

    /// <summary>Disparado na thread do hook quando o atalho de toggle é pressionado.</summary>
    public event Action? ToggleRequested;

    /// <summary>Disparado na thread do hook quando a tecla de emergência é pressionada.</summary>
    public event Action? EmergencyRequested;

    /// <summary>Disparado quando uma captura pendente é cancelada pela tecla de emergência.</summary>
    public event Action? CaptureCancelled;

    public bool Active { get => _active; set => _active = value; }
    public bool LockCursor { get => _lockCursor; set => _lockCursor = value; }
    public MappingTable Table { get => _table; set => _table = value ?? MappingTable.Empty; }
    public int ToggleVk { get => _toggleVk; set => _toggleVk = value & 0xFF; }
    public int EmergencyVk { get => _emergencyVk; set => _emergencyVk = value & 0xFF; }
    public int WheelPulseMs { get => _wheelPulseMs; set => _wheelPulseMs = Math.Clamp(value, 10, 500); }

    /// <summary>
    /// Quando definido, a próxima tecla/botão/scroll pressionado é entregue a este callback (na thread do hook)
    /// em vez de seguir o fluxo normal. Retornar true consome o evento e encerra a captura.
    /// </summary>
    public Func<PhysicalInput, bool>? Capture { get => _capture; set => _capture = value; }

    public void SetCenter(int x, int y)
    {
        _centerX = x;
        _centerY = y;
        _lastPtX = x;
        _lastPtY = y;
    }

    public void Start()
    {
        if (_thread != null) return;
        _thread = new Thread(ThreadMain)
        {
            IsBackground = true,
            Name = "KbmToDs4.InputHook",
            Priority = ThreadPriority.Highest,
        };
        _thread.Start();
        _ready.Wait();
        if (_startError != null)
            throw new InvalidOperationException("Failed to install the input hooks: " + _startError.Message, _startError);
    }

    private void ThreadMain()
    {
        try
        {
            _threadId = GetCurrentThreadId();
            nint hMod = GetModuleHandle(null);
            _kbProc = KeyboardProc;
            _msProc = MouseProc;
            _kbHook = SetWindowsHookEx(WH_KEYBOARD_LL, _kbProc, hMod, 0);
            if (_kbHook == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
            _msHook = SetWindowsHookEx(WH_MOUSE_LL, _msProc, hMod, 0);
            if (_msHook == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
            RegisterRawMouse();
        }
        catch (Exception ex)
        {
            _startError = ex;
            Cleanup();
            _ready.Set();
            return;
        }

        _ready.Set();

        while (GetMessage(out MSG msg, 0, 0, 0) > 0)
        {
            if (msg.message == WM_INPUT) HandleRawInput(msg.lParam);
            TranslateMessage(in msg);
            DispatchMessage(in msg);
        }

        Cleanup();
    }

    private void RegisterRawMouse()
    {
        // Janela message-only da classe de sistema "Message": WM_INPUT chega pela fila desta thread.
        _rawHwnd = CreateWindowEx(0, "Message", null, 0, 0, 0, 0, 0, HWND_MESSAGE, 0, 0, 0);
        if (_rawHwnd == 0) return; // sem Raw Input: cai no fallback via hook

        var dev = new[]
        {
            new RAWINPUTDEVICE { usUsagePage = 0x01, usUsage = 0x02, dwFlags = RIDEV_INPUTSINK, hwndTarget = _rawHwnd },
        };
        RegisterRawInputDevices(dev, 1, (uint)Marshal.SizeOf<RAWINPUTDEVICE>());
    }

    private void HandleRawInput(nint hRawInput)
    {
        const int bufSize = 64;
        byte* buf = stackalloc byte[bufSize];
        uint size = bufSize;
        uint headerSize = (uint)(8 + 2 * IntPtr.Size);
        uint read = GetRawInputData(hRawInput, RID_INPUT, buf, ref size, headerSize);
        if (read == uint.MaxValue || read < headerSize + 20) return;
        if (*(uint*)buf != RIM_TYPEMOUSE) return;

        byte* mouse = buf + headerSize;
        ushort flags = *(ushort*)mouse;
        if ((flags & MOUSE_MOVE_ABSOLUTE) != 0) return; // tablets / RDP: ignorado

        int dx = *(int*)(mouse + 12);
        int dy = *(int*)(mouse + 16);
        if (dx == 0 && dy == 0) return;

        Volatile.Write(ref _lastRawTimestamp, Stopwatch.GetTimestamp());
        if (_active) _state.AddMouse(dx, dy);
    }

    // ------------------------------------------------------------------ teclado

    private nint KeyboardProc(int nCode, nint wParam, nint lParam)
    {
        if (nCode >= 0)
        {
            var k = (KBDLLHOOKSTRUCT*)lParam;
            if ((k->flags & LLKHF_INJECTED) == 0)
            {
                int msg = (int)wParam;
                bool down = msg is WM_KEYDOWN or WM_SYSKEYDOWN;
                bool up = msg is WM_KEYUP or WM_SYSKEYUP;
                if (HandleKey((int)(k->vkCode & 0xFF), down, up)) return 1;
            }
        }
        return CallNextHookEx(_kbHook, nCode, wParam, lParam);
    }

    private bool HandleKey(int vk, bool down, bool up)
    {
        // 1) Emergência: sempre funciona, em qualquer modo, e cancela captura pendente.
        if (vk == _emergencyVk)
        {
            if (down)
            {
                if (_capture != null)
                {
                    _capture = null;
                    CaptureCancelled?.Invoke();
                }
                EmergencyRequested?.Invoke();
            }
            return true;
        }

        // 2) Captura de entrada para a GUI.
        var cap = _capture;
        if (cap != null && down && cap(PhysicalInput.FromKey(vk)))
        {
            _capture = null;
            _swallowKeyUp[vk] = true;
            return true;
        }
        if (up && _swallowKeyUp[vk])
        {
            _swallowKeyUp[vk] = false;
            return true;
        }

        // 3) Atalho de toggle (nunca vaza para o sistema; ignora auto-repeat).
        if (vk == _toggleVk)
        {
            if (down && !_toggleHeld)
            {
                _toggleHeld = true;
                ToggleRequested?.Invoke();
            }
            else if (up)
            {
                _toggleHeld = false;
            }
            return true;
        }

        // 4) Modo Controle: teclas mapeadas viram estado do DS4 e são bloqueadas.
        if (_active)
        {
            var c = _table.KeyMap[vk];
            if (c != Ds4Control.None)
            {
                if (down) _state.Press(c);
                else if (up) _state.Release(c);
                return true;
            }
        }
        return false;
    }

    // ------------------------------------------------------------------ mouse

    private nint MouseProc(int nCode, nint wParam, nint lParam)
    {
        if (nCode >= 0)
        {
            var m = (MSLLHOOKSTRUCT*)lParam;
            if ((m->flags & LLMHF_INJECTED) == 0 && HandleMouse((int)wParam, m)) return 1;
        }
        return CallNextHookEx(_msHook, nCode, wParam, lParam);
    }

    private bool HandleMouse(int msg, MSLLHOOKSTRUCT* m)
    {
        if (msg == WM_MOUSEMOVE)
        {
            if (!_active) return false;

            bool locked = _lockCursor;
            // Fallback: se o Raw Input não entregou nada nos últimos 250 ms, usa a posição do hook.
            long last = Volatile.Read(ref _lastRawTimestamp);
            if (Stopwatch.GetTimestamp() - last > Stopwatch.Frequency / 4)
            {
                int refX = locked ? _centerX : _lastPtX;
                int refY = locked ? _centerY : _lastPtY;
                _state.AddMouse(m->pt.X - refX, m->pt.Y - refY);
            }
            _lastPtX = m->pt.X;
            _lastPtY = m->pt.Y;
            return locked; // bloqueia o movimento do cursor no Modo Controle
        }

        int button;
        bool down;
        switch (msg)
        {
            case WM_LBUTTONDOWN: button = PhysicalInput.MouseLeft; down = true; break;
            case WM_LBUTTONUP: button = PhysicalInput.MouseLeft; down = false; break;
            case WM_RBUTTONDOWN: button = PhysicalInput.MouseRight; down = true; break;
            case WM_RBUTTONUP: button = PhysicalInput.MouseRight; down = false; break;
            case WM_MBUTTONDOWN: button = PhysicalInput.MouseMiddle; down = true; break;
            case WM_MBUTTONUP: button = PhysicalInput.MouseMiddle; down = false; break;
            case WM_XBUTTONDOWN:
                button = (m->mouseData >> 16) == 1 ? PhysicalInput.MouseX1 : PhysicalInput.MouseX2;
                down = true;
                break;
            case WM_XBUTTONUP:
                button = (m->mouseData >> 16) == 1 ? PhysicalInput.MouseX1 : PhysicalInput.MouseX2;
                down = false;
                break;
            case WM_MOUSEWHEEL:
                short delta = (short)(m->mouseData >> 16);
                return delta != 0 && HandleWheel(delta > 0 ? PhysicalInput.WheelUp : PhysicalInput.WheelDown);
            default:
                return false;
        }

        var cap = _capture;
        if (cap != null && down && cap(PhysicalInput.FromMouseButton(button)))
        {
            _capture = null;
            _swallowMouseUp[button] = true;
            return true;
        }
        if (!down && _swallowMouseUp[button])
        {
            _swallowMouseUp[button] = false;
            return true;
        }

        if (_active)
        {
            var c = _table.MouseButtonMap[button];
            if (c != Ds4Control.None)
            {
                if (down) _state.Press(c);
                else _state.Release(c);
                return true;
            }
        }
        return false;
    }

    private bool HandleWheel(int direction)
    {
        var cap = _capture;
        if (cap != null && cap(PhysicalInput.FromWheel(direction)))
        {
            _capture = null;
            return true;
        }

        if (_active)
        {
            var c = _table.WheelMap[direction];
            if (c != Ds4Control.None)
            {
                long until = Stopwatch.GetTimestamp() + _wheelPulseMs * Stopwatch.Frequency / 1000;
                _state.Pulse(c, until);
                return true;
            }
        }
        return false;
    }

    // ------------------------------------------------------------------ ciclo de vida

    private void Cleanup()
    {
        if (_kbHook != 0) { UnhookWindowsHookEx(_kbHook); _kbHook = 0; }
        if (_msHook != 0) { UnhookWindowsHookEx(_msHook); _msHook = 0; }
        if (_rawHwnd != 0) { DestroyWindow(_rawHwnd); _rawHwnd = 0; }
    }

    public void Dispose()
    {
        _active = false;
        _capture = null;
        if (_thread != null && _threadId != 0)
        {
            PostThreadMessage(_threadId, WM_QUIT, 0, 0);
            _thread.Join(1000);
        }
        _thread = null;
        _ready.Dispose();
    }
}
