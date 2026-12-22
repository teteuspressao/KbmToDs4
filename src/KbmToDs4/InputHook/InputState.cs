using KbmToDs4.Core;

namespace KbmToDs4.Input;

/// <summary>
/// Estado compartilhado, lock-free, entre a thread dos hooks (produtora) e a thread do DS4 (consumidora).
/// Os callbacks dos hooks só fazem operações Interlocked: nada de alocação nem lock.
/// </summary>
public sealed class InputState
{
    private int _buttons;
    private long _dx, _dy;
    private readonly long[] _pulseUntil = new long[32];

    public void Press(Ds4Control c) => Interlocked.Or(ref _buttons, Ds4ControlInfo.Bit(c));

    public void Release(Ds4Control c) => Interlocked.And(ref _buttons, ~Ds4ControlInfo.Bit(c));

    /// <summary>Mantém o comando pressionado até o timestamp (Stopwatch) informado. Usado pelo scroll.</summary>
    public void Pulse(Ds4Control c, long untilTimestamp) => Volatile.Write(ref _pulseUntil[(int)c], untilTimestamp);

    public void AddMouse(int dx, int dy)
    {
        if (dx != 0) Interlocked.Add(ref _dx, dx);
        if (dy != 0) Interlocked.Add(ref _dy, dy);
    }

    /// <summary>Lê e zera os deltas acumulados desde o último tick.</summary>
    public (long Dx, long Dy) TakeMouse() => (Interlocked.Exchange(ref _dx, 0), Interlocked.Exchange(ref _dy, 0));

    /// <summary>Bitmask atual incluindo pulsos de scroll ainda válidos.</summary>
    public int Snapshot(long nowTimestamp)
    {
        int b = Volatile.Read(ref _buttons);
        for (int i = 1; i < _pulseUntil.Length; i++)
        {
            if (Volatile.Read(ref _pulseUntil[i]) > nowTimestamp) b |= 1 << i;
        }
        return b;
    }

    public void ReleaseAll()
    {
        Interlocked.Exchange(ref _buttons, 0);
        for (int i = 0; i < _pulseUntil.Length; i++) Volatile.Write(ref _pulseUntil[i], 0);
        TakeMouse();
    }
}
