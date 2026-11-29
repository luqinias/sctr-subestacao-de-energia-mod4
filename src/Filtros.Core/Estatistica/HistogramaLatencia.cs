using System.Diagnostics;

namespace Filtros.Core.Estatistica;

/// <summary>
/// Histograma de latências para o p99 da barra de status ❽ e do teste T15 (TR-04 v1.2, req. 3.1 e 3.2).
/// Faixas de 10 µs até 100 ms (mais uma faixa de excesso); cada registro é um <see cref="Interlocked"/> em uma
/// faixa, então várias threads registram sem lock. O percentil tem resolução de 10 µs, suficiente para as
/// metas de 5 ms e 20 ms.
/// </summary>
public sealed class HistogramaLatencia
{
    private const int MicrossegundosPorFaixa = 10;
    private const int Faixas = 10_000; // 10 µs × 10 000 = 100 ms
    private readonly long[] _contagem = new long[Faixas + 1];
    private long _total;
    private long _maximoMicros;

    /// <summary>Registra uma latência medida em ticks do <see cref="Stopwatch"/>.</summary>
    public void RegistraTicks(long ticks) => RegistraMicros(ticks * 1_000_000 / Stopwatch.Frequency);

    public void RegistraMicros(long micros)
    {
        if (micros < 0)
        {
            micros = 0;
        }

        var faixa = (int)Math.Min(micros / MicrossegundosPorFaixa, Faixas);
        Interlocked.Increment(ref _contagem[faixa]);
        Interlocked.Increment(ref _total);
        long atual;
        while (micros > (atual = Interlocked.Read(ref _maximoMicros))
               && Interlocked.CompareExchange(ref _maximoMicros, micros, atual) != atual)
        {
        }
    }

    public long Total => Interlocked.Read(ref _total);

    public double MaximoMs => Interlocked.Read(ref _maximoMicros) / 1000.0;

    /// <summary>
    /// Percentil em milissegundos (limite superior da faixa), ou null sem medições. Acima de 100 ms devolve o máximo.
    /// </summary>
    public double? PercentilMs(double percentil)
    {
        var total = Total;
        if (total == 0)
        {
            return null;
        }

        var alvo = (long)Math.Ceiling(total * percentil / 100.0);
        long acumulado = 0;
        for (var i = 0; i <= Faixas; i++)
        {
            acumulado += Interlocked.Read(ref _contagem[i]);
            if (acumulado >= alvo)
            {
                return i == Faixas ? MaximoMs : (i + 1) * MicrossegundosPorFaixa / 1000.0;
            }
        }

        return MaximoMs;
    }

    public void Zera()
    {
        for (var i = 0; i <= Faixas; i++)
        {
            Interlocked.Exchange(ref _contagem[i], 0);
        }

        Interlocked.Exchange(ref _total, 0);
        Interlocked.Exchange(ref _maximoMicros, 0);
    }
}
