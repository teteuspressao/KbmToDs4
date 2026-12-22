using System.Diagnostics;
using KbmToDs4.Aim;
using KbmToDs4.Config;
using KbmToDs4.Core;
using KbmToDs4.Input;
using KbmToDs4.Virtual;
using static KbmToDs4.Core.Native;

namespace KbmToDs4.Engine;

public readonly record struct EngineSnapshot(Ds4Report Report, bool Active, double LoopHz, bool PadConnected);

/// <summary>
/// Orquestra hook → estado → motor de mira → DS4 virtual.
/// O relatório do DS4 é montado e enviado numa thread dedicada (prioridade alta) com timer
/// de alta resolução, em frequência estável e independente da GUI.
/// </summary>
public sealed class ControllerEngine : IDisposable
{
    private readonly InputState _state = new();
    private readonly MouseToStickEngine _aim = new();
    private readonly object _modeLock = new();
    private readonly object _snapLock = new();

    private volatile AimSettings _aimSettings = AimSettings.Default;
    private volatile MappingTable _table = MappingTable.Empty;
    private volatile int _pollHz = 1000;
    private volatile bool _normalizeDiagonal = true;
    private volatile bool _lockCursor = true;
    private volatile bool _hideCursor = true;
    private volatile bool _active;
    private volatile bool _running;
    private volatile bool _aimResetRequested;

    private Thread? _loop;
    private EngineSnapshot _snapshot = new(Ds4Report.Neutral, false, 0, false);

    public ControllerEngine()
    {
        Hook = new LowLevelInputHook(_state);
        Hook.ToggleRequested += () => SetActive(!_active);
        Hook.EmergencyRequested += () => SetActive(false);
        Pad = CreatePad();
    }

    public LowLevelInputHook Hook { get; }
    public IVirtualDs4 Pad { get; }
    public bool IsActive => _active;

    /// <summary>Disparado na thread que mudou o modo (hook ou GUI). Use BeginInvoke na GUI.</summary>
    public event Action<bool>? ActiveChanged;

    private static IVirtualDs4 CreatePad()
    {
        try
        {
            return new ViGEmDs4();
        }
        catch (Exception ex)
        {
            return new NullDs4("ViGEmBus unavailable (" + ex.GetType().Name + "): install the driver and restart the app.");
        }
    }

    public void Start()
    {
        if (_running) return;
        Hook.Start();
        _running = true;
        _loop = new Thread(LoopMain)
        {
            IsBackground = true,
            Name = "KbmToDs4.ReportLoop",
            Priority = ThreadPriority.Highest,
        };
        _loop.Start();
    }

    public void ApplyProfile(Profile p)
    {
        _aimSettings = p.ToAimSettings();
        _pollHz = Math.Clamp(p.PollHz, 60, 1000);
        _normalizeDiagonal = p.NormalizeDiagonal;
        _lockCursor = p.LockCursor;
        _hideCursor = p.HideCursor;
        Hook.ToggleVk = p.ToggleVk;
        Hook.EmergencyVk = p.EmergencyVk;
        Hook.WheelPulseMs = p.WheelPulseMs;
        Hook.LockCursor = _active && p.LockCursor;
    }

    public void SetMapping(MappingTable table)
    {
        _table = table;
        Hook.Table = table;
    }

    public void SetActive(bool on)
    {
        lock (_modeLock)
        {
            if (on == _active) return;
            if (on)
            {
                _state.ReleaseAll();
                _aimResetRequested = true;
                var (cx, cy) = CursorLock.Engage(_lockCursor, _hideCursor);
                Hook.SetCenter(cx, cy);
                Hook.LockCursor = _lockCursor;
                _active = true;
                Hook.Active = true;
            }
            else
            {
                Hook.Active = false;
                _active = false;
                _state.ReleaseAll();
                _aimResetRequested = true;
                CursorLock.Release();
            }
        }
        ActiveChanged?.Invoke(on);
    }

    public EngineSnapshot GetSnapshot()
    {
        lock (_snapLock) return _snapshot;
    }

    // ------------------------------------------------------------------ loop de saída

    private void LoopMain()
    {
        timeBeginPeriod(1);
        nint timer = CreateWaitableTimerExW(0, null, CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, TIMER_ALL_ACCESS);
        try
        {
            long freq = Stopwatch.Frequency;
            long last = Stopwatch.GetTimestamp();
            long next = last;
            long lastSubmit = 0, lastClip = 0, lastSnap = 0;
            double hzAvg = _pollHz;
            var prev = Ds4Report.Neutral;
            bool first = true;

            while (_running)
            {
                long period = freq / _pollHz;
                next += period;
                long now = Stopwatch.GetTimestamp();
                if (next < now - period * 4) next = now + period; // atrasou demais: realinha sem "rajada"

                WaitUntil(next, timer, freq);

                now = Stopwatch.GetTimestamp();
                double dt = (now - last) / (double)freq;
                last = now;
                if (dt > 0) hzAvg += (1.0 / dt - hzAvg) * 0.02;

                var report = BuildReport(now, dt);

                if (first || !report.Equals(prev) || now - lastSubmit > freq / 10)
                {
                    try { Pad.Submit(report); } catch { /* driver removido em tempo de execução */ }
                    prev = report;
                    lastSubmit = now;
                    first = false;
                }

                if (_active && _lockCursor && now - lastClip > freq / 4)
                {
                    CursorLock.Reapply();
                    lastClip = now;
                }

                if (now - lastSnap > freq / 120)
                {
                    lock (_snapLock) _snapshot = new EngineSnapshot(report, _active, hzAvg, Pad.IsConnected);
                    lastSnap = now;
                }
            }
        }
        finally
        {
            if (timer != 0) CloseHandle(timer);
            timeEndPeriod(1);
        }
    }

    /// <summary>Espera híbrida: timer de alta resolução até ~0,25 ms do alvo e spin curto no final.</summary>
    private static void WaitUntil(long target, nint timer, long freq)
    {
        while (true)
        {
            long remaining = target - Stopwatch.GetTimestamp();
            if (remaining <= 0) return;
            double ms = remaining * 1000.0 / freq;
            if (ms > 0.35)
            {
                if (timer != 0)
                {
                    long due = -(long)((ms - 0.25) * 10_000); // relativo, em unidades de 100 ns
                    if (due < 0 && SetWaitableTimer(timer, ref due, 0, 0, 0, false))
                    {
                        WaitForSingleObject(timer, INFINITE);
                        continue;
                    }
                }
                Thread.Sleep(ms > 1.5 ? 1 : 0);
            }
            else
            {
                Thread.SpinWait(20);
            }
        }
    }

    private Ds4Report BuildReport(long now, double dt)
    {
        var r = Ds4Report.Neutral;
        var table = _table;
        bool active = _active;

        if (_aimResetRequested)
        {
            _aimResetRequested = false;
            _aim.Reset();
        }

        if (!active)
        {
            _state.TakeMouse();
            return r;
        }

        int b = _state.Snapshot(now);
        r.Buttons = b;

        // Analógico esquerdo (WASD). Direções opostas se anulam.
        int x = (Ds4ControlInfo.IsSet(b, Ds4Control.LeftStickRight) ? 1 : 0) - (Ds4ControlInfo.IsSet(b, Ds4Control.LeftStickLeft) ? 1 : 0);
        int y = (Ds4ControlInfo.IsSet(b, Ds4Control.LeftStickDown) ? 1 : 0) - (Ds4ControlInfo.IsSet(b, Ds4Control.LeftStickUp) ? 1 : 0);
        double lx = x, ly = y;
        if (_normalizeDiagonal && x != 0 && y != 0)
        {
            lx *= 0.70710678;
            ly *= 0.70710678;
        }
        r.LX = Ds4Report.AxisToByte(lx);
        r.LY = Ds4Report.AxisToByte(ly);

        // Analógico direito (mouse).
        var (dx, dy) = _state.TakeMouse();
        if (table.MouseMoveToRightStick)
        {
            // v2: o motor já devolve os bytes finais (quantização com error feedback, sem arredondamento cego).
            var (bx, by) = _aim.Update(dx, dy, dt, _aimSettings);
            r.RX = bx;
            r.RY = by;
        }
        else
        {
            _aim.Reset();
        }

        // Gatilhos: digital + analógico em 255 (como um DS4 real com gatilho no fim do curso).
        r.L2 = Ds4ControlInfo.IsSet(b, Ds4Control.L2) ? (byte)255 : (byte)0;
        r.R2 = Ds4ControlInfo.IsSet(b, Ds4Control.R2) ? (byte)255 : (byte)0;
        return r;
    }

    public void Dispose()
    {
        try { SetActive(false); } catch { }
        _running = false;
        _loop?.Join(500);
        Hook.Dispose();
        Pad.Dispose();
        CursorLock.ForceRestore();
    }
}
