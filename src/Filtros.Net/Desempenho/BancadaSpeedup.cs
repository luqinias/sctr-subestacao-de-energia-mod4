using System.Diagnostics;
using System.Globalization;
using Filtros.Core.Condicoes;
using Filtros.Core.Pacotes;

namespace Filtros.Net.Desempenho;

/// <summary>Resultado da medição de speedup (TR-04 v1.2, teste T15).</summary>
public sealed record ResultadoSpeedup(int Condicoes, int Pacotes, TimeSpan UmaThread, TimeSpan NThreads, int Nucleos)
{
    /// <summary>Speedup = tempo com 1 thread / tempo com N threads (como na Prática 1).</summary>
    public double Speedup => UmaThread.TotalMilliseconds / Math.Max(NThreads.TotalMilliseconds, 1e-6);

    public override string ToString() => string.Format(CultureInfo.CurrentCulture,
        "{0} condições × {1:N0} pacotes: 1 thread {2:0.0} ms; {0} threads {3:0.0} ms; speedup {4:0.00} ({5} núcleos)",
        Condicoes, Pacotes, UmaThread.TotalMilliseconds, NThreads.TotalMilliseconds, Speedup, Nucleos);
}

/// <summary>
/// Compara o tempo para avaliar as mesmas condições sobre os mesmos pacotes com uma thread (todas as condições
/// em série) e com uma thread por condição, como no exercício de speedup da Prática 1 (TR teste T15).
/// Roda fora do fluxo de rede, sobre pacotes sintéticos, para que só a avaliação seja medida.
/// </summary>
public static class BancadaSpeedup
{
    /// <summary>Condições usadas quando não há nenhuma cadastrada.</summary>
    public static IReadOnlyList<string> CondicoesPadrao { get; } =
    [
        "ia > 15 && idMU == 3", "ia > 100", "ib > 50 && ic < 200", "va < 7900", "freq < 59.95",
        "idAtivo == \"ALIM-03\" && ia > 20", "modo == \"EVENTO\"", "nPontos == 32 && janelaMs < 20",
        "ia > 10 && ib > 10 && ic > 10", "tipo == \"99/2\" && seq > 100",
    ];

    public static ResultadoSpeedup Mede(IReadOnlyList<ExpressaoValidada> expressoes, int quantidadePacotes = 200_000)
    {
        ArgumentOutOfRangeException.ThrowIfZero(expressoes.Count);
        var pacotes = PacotesSinteticos(quantidadePacotes);

        // Aquecimento: uma rodada completa de cada modo, descartada (o JIT em camadas só otimiza o código depois
        // de muitas chamadas; sem isso a primeira medição com 1 thread sai inflada).
        UmaThread(expressoes, pacotes);
        NThreads(expressoes, pacotes);

        // Três rodadas alternadas; vale o melhor tempo de cada modo (menos ruído do sistema operacional).
        var t1 = TimeSpan.MaxValue;
        var tn = TimeSpan.MaxValue;
        for (var i = 0; i < Rodadas; i++)
        {
            t1 = Min(t1, UmaThread(expressoes, pacotes));
            tn = Min(tn, NThreads(expressoes, pacotes));
        }

        return new ResultadoSpeedup(expressoes.Count, pacotes.Length, t1, tn, Environment.ProcessorCount);
    }

    private const int Rodadas = 3;

    private static TimeSpan Min(TimeSpan a, TimeSpan b) => a < b ? a : b;

    private static TimeSpan UmaThread(IReadOnlyList<ExpressaoValidada> expressoes, Pacote[] pacotes)
    {
        long atendidas = 0;
        var relogio = Stopwatch.StartNew();
        foreach (var p in pacotes)
        {
            foreach (var e in expressoes)
            {
                if (e.Avalia(p, out _))
                {
                    atendidas++;
                }
            }
        }

        relogio.Stop();
        GC.KeepAlive(atendidas);
        return relogio.Elapsed;
    }

    private static TimeSpan NThreads(IReadOnlyList<ExpressaoValidada> expressoes, Pacote[] pacotes)
    {
        using var largada = new Barrier(expressoes.Count + 1);
        var threads = expressoes.Select(e => new Thread(() =>
        {
            long atendidas = 0;
            largada.SignalAndWait();
            foreach (var p in pacotes)
            {
                if (e.Avalia(p, out _))
                {
                    atendidas++;
                }
            }

            GC.KeepAlive(atendidas);
        }) { IsBackground = true }).ToArray();

        foreach (var t in threads)
        {
            t.Start();
        }

        largada.SignalAndWait();
        var relogio = Stopwatch.StartNew();
        foreach (var t in threads)
        {
            t.Join();
        }

        relogio.Stop();
        return relogio.Elapsed;
    }

    private static Pacote[] PacotesSinteticos(int quantidade)
    {
        var aleatorio = new Random(42);
        var pacotes = new Pacote[quantidade];
        for (var i = 0; i < quantidade; i++)
        {
            var mu = 1 + (i % 10);
            var linha = string.Create(CultureInfo.InvariantCulture,
                $$"""{"tipo":"99/2","versao":1,"modulo":"1","idOrigem":{{mu}},"seq":{{i}},"ts":0,"idMU":{{mu}},"idAtivo":"ALIM-{{mu:00}}","modo":"EVENTO","janelaMs":17,"nPontos":32,"ia":{{aleatorio.NextDouble() * 200:0.00}},"ib":{{aleatorio.NextDouble() * 200:0.00}},"ic":{{aleatorio.NextDouble() * 200:0.00}},"va":{{7900 + aleatorio.NextDouble() * 100:0.0}},"vb":7967,"vc":7967,"freq":{{59.9 + aleatorio.NextDouble() * 0.2:0.000}},"fasesDiscrepantes":["A"],"tsDeteccao":0}""");
            pacotes[i] = DecodificadorPacote.Decodifica(linha).Pacote!;
        }

        return pacotes;
    }
}
