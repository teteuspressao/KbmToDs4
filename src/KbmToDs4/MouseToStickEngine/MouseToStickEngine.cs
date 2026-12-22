namespace KbmToDs4.Aim;

public enum ResponseCurve
{
    Linear,
    Exponential,
    SCurve,
}

/// <summary>Parâmetros imutáveis da mira (trocados atomicamente pela GUI).</summary>
/// <param name="SensX">Multiplicador horizontal.</param>
/// <param name="SensY">Multiplicador vertical.</param>
/// <param name="AntiDeadzone">0–0.95: deflexão mínima aplicada assim que há movimento (vence a deadzone do jogo).</param>
/// <param name="Smoothing">0–0.98: suavização exponencial (0 = sem suavização), independente do polling rate.</param>
/// <param name="Curve">Curva de resposta aplicada à magnitude.</param>
/// <param name="Exponent">Expoente da curva exponencial.</param>
/// <param name="FullScaleSpeed">Contagens/s do mouse que geram deflexão total com sensibilidade 1.0.</param>
/// <param name="StopTimeoutMs">Tempo sem movimento até o analógico voltar ao centro.</param>
/// <param name="InvertY">Inverte o eixo vertical.</param>
public sealed record AimSettings(
    double SensX,
    double SensY,
    double AntiDeadzone,
    double Smoothing,
    ResponseCurve Curve,
    double Exponent,
    double FullScaleSpeed,
    double StopTimeoutMs,
    bool InvertY,
    double DirectionWindowMs = 12)
{
    public static readonly AimSettings Default = new(1.0, 1.0, 0.15, 0.35, ResponseCurve.Linear, 1.6, 3000, 20, false, 12);
}

/// <summary>
/// Converte deltas do mouse (dx, dy) em deflexão do analógico direito (-1..1).
///
/// Pipeline por tick:
///   1. velocidade = contagens / tempo decorrido desde a última amostra com movimento
///      (robusto quando o polling do mouse é menor que o do loop: ticks sem dados "seguram" o valor);
///   2. normalização pela FullScaleSpeed × sensibilidade X/Y;
///   3. suavização exponencial com alfa corrigido por dt (mesmo comportamento a 120 Hz ou 1000 Hz);
///   4. curva de resposta radial + anti-deadzone radial (preserva a direção);
///   5. sem movimento por StopTimeoutMs → estado zerado: volta exata ao centro, sem drift residual.
/// </summary>
public sealed class MouseToStickEngine
{
    // Janela deslizante de amostras (dt, dx, dy). Com loop de 1000 Hz cada tick traz só 1–2 contagens,
    // e a direção calculada tick a tick fica presa em múltiplos de 45°. Somando as contagens da janela
    // a direção ganha resolução angular contínua (360°).
    private const int Capacity = 4096;
    private readonly double[] _qdt = new double[Capacity];
    private readonly long[] _qdx = new long[Capacity];
    private readonly long[] _qdy = new long[Capacity];
    private int _head, _count;
    private double _sumDt;
    private long _sumDx, _sumDy;

    private double _sx, _sy, _idle;

    public void Reset()
    {
        _sx = 0;
        _sy = 0;
        _idle = 0;
        _head = 0;
        _count = 0;
        _sumDt = 0;
        _sumDx = 0;
        _sumDy = 0;
    }

    public (double X, double Y) Update(long dx, long dy, double dt, AimSettings s)
    {
        if (!(dt > 0) || dt > 0.25) dt = 0.004;
        double timeout = Math.Max(s.StopTimeoutMs, 1.0) / 1000.0;
        double window = Math.Clamp(s.DirectionWindowMs, 1.0, 100.0) / 1000.0;

        bool moved = dx != 0 || dy != 0;
        _idle = moved ? 0 : _idle + dt;
        if (!moved && _idle >= timeout)
        {
            Reset();
            return (0, 0);
        }

        Push(dt, dx, dy);
        while (_count > 1 && _sumDt - _qdt[Oldest] >= window) Pop();

        if (_sumDx == 0 && _sumDy == 0) return Shape(_sx, _sy, s);

        double span = Math.Max(_sumDt, 0.0005);
        double full = Math.Max(s.FullScaleSpeed, 1.0);
        double tx = _sumDx / span * s.SensX / full;
        double ty = _sumDy / span * s.SensY / full;
        if (s.InvertY) ty = -ty;

        double sm = Math.Clamp(s.Smoothing, 0.0, 0.98);
        double alpha = sm <= 0 ? 1.0 : 1.0 - Math.Pow(sm, dt * 125.0);
        _sx += alpha * (tx - _sx);
        _sy += alpha * (ty - _sy);

        return Shape(_sx, _sy, s);
    }

    private int Oldest => (_head - _count + Capacity) % Capacity;

    private void Push(double dt, long dx, long dy)
    {
        if (_count == Capacity) Pop();
        _qdt[_head] = dt;
        _qdx[_head] = dx;
        _qdy[_head] = dy;
        _head = (_head + 1) % Capacity;
        _count++;
        _sumDt += dt;
        _sumDx += dx;
        _sumDy += dy;
    }

    private void Pop()
    {
        int i = Oldest;
        _sumDt -= _qdt[i];
        _sumDx -= _qdx[i];
        _sumDy -= _qdy[i];
        _count--;
    }

    public static (double X, double Y) Shape(double x, double y, AimSettings s)
    {
        double mag = Math.Sqrt(x * x + y * y);
        if (mag < 1e-6) return (0, 0);

        double r = Math.Min(mag, 1.0);
        double curved = s.Curve switch
        {
            ResponseCurve.Exponential => Math.Pow(r, Math.Clamp(s.Exponent, 0.2, 5.0)),
            ResponseCurve.SCurve => r * r * (3.0 - 2.0 * r),
            _ => r,
        };

        // 1.0 = "sempre no máximo": qualquer movimento leva o analógico à deflexão total na direção do mouse.
        double ad = Math.Clamp(s.AntiDeadzone, 0.0, 1.0);
        double outMag = ad + (1.0 - ad) * curved;
        double k = outMag / mag;
        return (Math.Clamp(x * k, -1.0, 1.0), Math.Clamp(y * k, -1.0, 1.0));
    }
}
