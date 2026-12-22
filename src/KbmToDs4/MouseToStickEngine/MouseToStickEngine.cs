using KbmToDs4.Virtual;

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
/// <param name="AntiDeadzone">0–1: deflexão mínima aplicada assim que há movimento (vence a deadzone do jogo).</param>
/// <param name="Smoothing">0–0.98: suavização exponencial (0 = sem suavização). Conserva o deslocamento total.</param>
/// <param name="Curve">Curva de resposta aplicada à magnitude.</param>
/// <param name="Exponent">Expoente da curva exponencial (&lt; 1 compensa a curva exponencial do jogo).</param>
/// <param name="FullScaleSpeed">Contagens/s do mouse que geram deflexão total com sensibilidade 1.0.</param>
/// <param name="InvertY">Inverte o eixo vertical.</param>
/// <param name="DirectionWindowMs">Janela (ms) do filtro de média móvel. ≈ 1000 / FPS do jogo dá o movimento mais fiel.</param>
/// <param name="OverflowCarryMs">Quanto movimento acima de 100% (em ms de deflexão total) é guardado e entregue logo depois, em vez de ser perdido.</param>
/// <param name="SubLsbPrecision">Precisão abaixo de 1 passo do analógico (error feedback / sigma-delta).</param>
public sealed record AimSettings(
    double SensX,
    double SensY,
    double AntiDeadzone,
    double Smoothing,
    ResponseCurve Curve,
    double Exponent,
    double FullScaleSpeed,
    bool InvertY,
    double DirectionWindowMs = 4,
    double OverflowCarryMs = 0,
    bool SubLsbPrecision = true)
{
    public static readonly AimSettings Default = new(1.0, 1.0, 0.0, 0.0, ResponseCurve.Linear, 1.0, 3000, false, 4, 0, true);
}

/// <summary>
/// v2 — Converte deltas do mouse (dx, dy) em bytes do analógico direito com conservação de deslocamento.
///
/// Objetivo: o total que o jogo gira ser proporcional ao total que o mouse andou (como um mouse de verdade),
/// sem perder movimentos pequenos, sem "acelerar" no começo do movimento e sem cortar movimentos rápidos.
///
/// Pipeline por tick:
///   1. Média móvel de largura FIXA W sobre amostras com carimbo de tempo:
///      velocidade = Σcontagens(últimos W s) / W. Cada contagem contribui contagem/W durante W segundos →
///      a integral da saída é exatamente a entrada (a v1 dividia pelo tempo já acumulado, o que dava um pico
///      no início de cada movimento e cortava a cauda no retorno ao centro).
///      W nunca fica menor que 2× o intervalo de polling medido do mouse (mouse de 125 Hz não "pulsa").
///   2. Normalização por FullScaleSpeed × sensibilidade X/Y; suavização opcional (EMA, também conservativa).
///   3. Resíduo acumulado (error feedback): o que não pôde ser entregue no tick — fração de um passo do
///      analógico (o DS4 tem só 127 passos por lado) ou excesso acima de 100% — é somado no próximo tick.
///      Resultado: movimentos lentíssimos deixam de virar zero e movimentos rápidos não são perdidos.
///      O erro é medido no "espaço do jogo" (desfazendo anti-deadzone e curva), então continua exato
///      mesmo com compensação de deadzone/curva.
///   4. Dither de ±½ passo evita padrões periódicos que poderiam "bater" com o FPS do jogo.
///   5. Fim do movimento: quando a janela esvazia e o resíduo é desprezível → centro exato (128,128).
/// </summary>
public sealed class MouseToStickEngine
{
    private const int Capacity = 8192;
    private readonly long[] _qt = new long[Capacity]; // número do tick da amostra
    private readonly long[] _qdx = new long[Capacity];
    private readonly long[] _qdy = new long[Capacity];
    private int _head, _count;
    private long _sumDx, _sumDy;

    private double _time;              // relógio interno (s)
    private long _tick;                // contador de ticks
    private double _dtAvg = 0.001;     // período médio do loop (s)
    private double _lastMoveTime;
    private bool _hasPrevMove;
    private double _idle;              // tempo desde o último tick com movimento (s)
    private double _interval = 0.001;  // intervalo de polling do mouse estimado (s); começa otimista (1000 Hz)
    private double _vx, _vy;           // velocidade normalizada (deflexão linear desejada)
    private double _ex, _ey;           // resíduo ainda não entregue (deflexão·s)
    private uint _rng = 0x9E3779B9u;

    /// <summary>Janela efetivamente usada no último tick (diagnóstico).</summary>
    public double EffectiveWindowMs { get; private set; }

    /// <summary>Intervalo de polling do mouse estimado (diagnóstico).</summary>
    public double MouseIntervalMs => _interval * 1000.0;

    public void Reset()
    {
        _head = 0;
        _count = 0;
        _sumDx = 0;
        _sumDy = 0;
        _idle = 0;
        _vx = _vy = 0;
        _ex = _ey = 0;
        // _interval é característica do mouse: mantido entre resets.
    }

    public (byte X, byte Y) Update(long dx, long dy, double dt, AimSettings s)
    {
        if (!(dt > 0) || dt > 0.25) dt = 0.001;
        _time += dt;
        _tick++;

        bool moved = dx != 0 || dy != 0;
        if (moved)
        {
            if (_hasPrevMove)
            {
                double gap = _time - _lastMoveTime;
                // Mínimo rápido / subida lenta: converge para o intervalo real de polling do mouse.
                if (gap < 0.05) _interval = gap < _interval ? gap : _interval + 0.01 * (gap - _interval);
            }
            _hasPrevMove = true;
            _lastMoveTime = _time;
            _idle = 0;
            Push(_tick, dx, dy);
        }
        else
        {
            _idle += dt;
        }

        _dtAvg += 0.05 * (dt - _dtAvg);
        double window = Math.Clamp(s.DirectionWindowMs, 0.0, 1000.0) / 1000.0;
        // Se o usuário pediu janela > 0, garante ao menos 1.25× o intervalo do mouse para não pulsar; 0 = resposta imediata.
        if (window > 0) window = Math.Max(window, 1.25 * _interval);
        // Janela = número inteiro de ticks: cada contagem fica exatamente N ticks e contribui c/(N·dt) → soma exata.
        int nTicks = Math.Max(1, (int)Math.Round(window / _dtAvg));
        window = nTicks * _dtAvg;
        EffectiveWindowMs = window * 1000.0;

        // Mantém as N amostras de tick mais recentes (por contagem de ticks, imune a jitter do timer).
        long cutoffTick = _tick - nTicks;
        while (_count > 0 && _qt[Oldest] <= cutoffTick) Pop();

        double full = Math.Max(s.FullScaleSpeed, 200.0);
        double tx = _sumDx / window * s.SensX / full;
        double ty = _sumDy / window * s.SensY / full;
        if (s.InvertY) ty = -ty;

        double sm = Math.Clamp(s.Smoothing, 0.0, 0.98);
        if (sm <= 0)
        {
            _vx = tx;
            _vy = ty;
        }
        else
        {
            double alpha = 1.0 - Math.Pow(sm, dt * 125.0);
            _vx += alpha * (tx - _vx);
            _vy += alpha * (ty - _vy);
        }

        double ad = Math.Clamp(s.AntiDeadzone, 0.0, 1.0);
        bool sub = s.SubLsbPrecision && ad < 0.995 && (s.Curve != ResponseCurve.Exponential || s.Exponent >= 0.05);
        // Se o mouse inverteu de direção em algum eixo, descarta o resíduo antigo nesse eixo (parada e reversão instantâneas).
        if ((_vx > 0 && _ex < 0) || (_vx < 0 && _ex > 0)) _ex = 0;
        if ((_vy > 0 && _ey < 0) || (_vy < 0 && _ey > 0)) _ey = 0;
        // Sem OverflowCarry, guarda no máximo 1 passo de resíduo (apenas precisão sub-passo, sem "cauda" ao parar).
        double carryCap = s.OverflowCarryMs > 0
            ? Math.Clamp(s.OverflowCarryMs, 0.0, 1000.0) / 1000.0
            : (1.0 / 127.0) * dt;

        // Sem movimento na janela e velocidade ~0: entrega o resíduo restante ou volta exatamente ao centro.
        bool velocityZero = Math.Abs(_vx) + Math.Abs(_vy) < 1e-5;
        if (_count == 0 && velocityZero)
        {
            double residual = Math.Sqrt(_ex * _ex + _ey * _ey) / dt; // em deflexão
            if (!sub || residual < 1.0 / 127.0 || _idle > window + carryCap + 0.005)
            {
                Reset();
                return (128, 128);
            }
        }

        // Deslocamento desejado neste tick (+ resíduo) → deflexão linear desejada.
        double wantX = _vx * dt + (sub ? _ex : 0.0);
        double wantY = _vy * dt + (sub ? _ey : 0.0);
        double rx = wantX / dt, ry = wantY / dt;

        double mag = Math.Sqrt(rx * rx + ry * ry);
        if (mag > 1.0)
        {
            rx /= mag; // satura preservando a direção; o excesso vira resíduo
            ry /= mag;
        }

        var (ox, oy) = Shape(rx, ry, s);

        double dX = 0, dY = 0;
        if (sub)
        {
            dX = NextDither();
            dY = NextDither();
        }
        byte bx = Quantize(ox, dX);
        byte by = Quantize(oy, dY);

        if (sub)
        {
            var (gx, gy) = Perceived(bx, by, s);
            _ex = wantX - gx * dt;
            _ey = wantY - gy * dt;
            double em = Math.Sqrt(_ex * _ex + _ey * _ey);
            if (em > carryCap)
            {
                double k = carryCap / em;
                _ex *= k;
                _ey *= k;
            }
        }
        else
        {
            _ex = _ey = 0;
        }

        return (bx, by);
    }

    // ------------------------------------------------------------------ fila

    private int Oldest => (_head - _count + Capacity) % Capacity;

    private void Push(long t, long dx, long dy)
    {
        if (_count == Capacity) Pop();
        _qt[_head] = t;
        _qdx[_head] = dx;
        _qdy[_head] = dy;
        _head = (_head + 1) % Capacity;
        _count++;
        _sumDx += dx;
        _sumDy += dy;
    }

    private void Pop()
    {
        int i = Oldest;
        _sumDx -= _qdx[i];
        _sumDy -= _qdy[i];
        _count--;
    }

    // ------------------------------------------------------------------ quantização

    /// <summary>Dither uniforme em [-0.5, 0.5) passo (xorshift32, sem alocação).</summary>
    private double NextDither()
    {
        uint x = _rng;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        _rng = x;
        return (x / 4294967296.0) - 0.5;
    }

    /// <summary>Mesma escala de <see cref="Ds4Report.AxisToByte"/>, com dither opcional (em passos).</summary>
    private static byte Quantize(double v, double dither)
    {
        v = Math.Clamp(v, -1.0, 1.0);
        double scale = v >= 0 ? 127.0 : 128.0;
        int b = 128 + (int)Math.Round(v * scale + dither, MidpointRounding.AwayFromZero);
        return (byte)Math.Clamp(b, 0, 255);
    }

    /// <summary>
    /// O que o jogo "enxerga" (deflexão linear) para os bytes enviados, supondo que anti-deadzone e curva
    /// configuradas cancelam a deadzone/curva do jogo. É a inversa exata de <see cref="Shape"/>.
    /// </summary>
    private static (double X, double Y) Perceived(byte bx, byte by, AimSettings s)
    {
        double sx = Ds4Report.ByteToAxis(bx);
        double sy = Ds4Report.ByteToAxis(by);
        double m = Math.Sqrt(sx * sx + sy * sy);
        if (m < 1e-9) return (0, 0);

        double ad = Math.Clamp(s.AntiDeadzone, 0.0, 1.0);
        double mm = Math.Min(m, 1.0);
        if (mm <= ad) return (0, 0);
        double u = Math.Clamp((mm - ad) / (1.0 - ad), 0.0, 1.0);
        double r = InverseCurve(u, s);
        return (sx / m * r, sy / m * r);
    }

    private static double InverseCurve(double u, AimSettings s) => s.Curve switch
    {
        ResponseCurve.Exponential => Math.Pow(u, 1.0 / Math.Clamp(s.Exponent, 0.05, 10.0)),
        ResponseCurve.SCurve => 0.5 - Math.Sin(Math.Asin(Math.Clamp(1.0 - 2.0 * u, -1.0, 1.0)) / 3.0),
        _ => u,
    };

    public static (double X, double Y) Shape(double x, double y, AimSettings s)
    {
        double mag = Math.Sqrt(x * x + y * y);
        if (mag < 1e-9) return (0, 0);

        double r = Math.Min(mag, 1.0);
        double curved = s.Curve switch
        {
            ResponseCurve.Exponential => Math.Pow(r, Math.Clamp(s.Exponent, 0.0, 10.0)),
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
