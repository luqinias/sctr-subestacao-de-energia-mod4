using Filtros.Core.Estatistica;

namespace Filtros.Tests.Estatistica;

/// <summary>Contadores sob concorrência (TR-04 v1.2, req. 2.11 e teste T12).</summary>
public class ContadoresTests
{
    [Fact]
    public void Nenhuma_contagem_se_perde_com_22_threads()
    {
        const int threads = 22;
        const int porThread = 20_000;
        var c = new Contadores();

        Parallel.For(0, threads, new ParallelOptions { MaxDegreeOfParallelism = threads }, t =>
        {
            for (var i = 0; i < porThread; i++)
            {
                c.RegistraRecebido(i % 2 == 0 ? "99/1" : "99/2", $"1#{t}", t.ToString(System.Globalization.CultureInfo.InvariantCulture));
                c.RegistraOcorrencia(1 + (i % 3), $"ied{t % 5}", suprimida: i % 4 == 0);
                c.RegistraDescartadoInvalido();
            }
        });

        var s = c.Instantaneo();
        const long total = threads * porThread;
        Assert.Equal(total, s.RecebidosTotal);
        Assert.Equal(total, s.RecebidosPorTipo.Values.Sum());
        Assert.Equal(total, s.RecebidosPorOrigem.Values.Sum());
        Assert.Equal(total, s.RecebidosPorIED.Values.Sum());
        Assert.Equal(total, s.DescartadosInvalidos);
        Assert.Equal(total, s.OcorrenciasTotal);
        Assert.Equal(total, s.OcorrenciasPorCondicao.Values.Sum());
        Assert.Equal(total, s.OcorrenciasPorCondicaoIED.Values.Sum());
        Assert.Equal(total / 4, s.Suprimidos104);
        Assert.Equal(s.Suprimidos104, s.SuprimidosPorCondicao.Values.Sum());
    }

    [Fact]
    public async Task Instantaneo_durante_a_escrita_mantem_soma_por_IED_igual_ao_total()
    {
        // Invariante (i) do TR (Tabela 3.4.5.1): soma de ocorrenciasPorIED = ocorrenciasTotal,
        // inclusive em cópias tiradas enquanto as threads escrevem (é o que o 104/2 envia).
        var c = new Contadores();
        using var parar = new CancellationTokenSource();
        var escritoras = Enumerable.Range(0, 8).Select(t => Task.Run(() =>
        {
            var i = 0;
            while (!parar.IsCancellationRequested)
            {
                c.RegistraOcorrencia(1 + (t % 3), $"ied{i++ % 7}", suprimida: false);
            }
        })).ToArray();

        for (var k = 0; k < 2000; k++)
        {
            var s = c.Instantaneo();
            Assert.Equal(s.OcorrenciasTotal, s.OcorrenciasPorIED.Values.Sum());
            Assert.Equal(s.OcorrenciasTotal, s.OcorrenciasPorCondicao.Values.Sum());
        }

        parar.Cancel();
        await Task.WhenAll(escritoras);
    }

    [Fact]
    public void Instantaneo_e_uma_copia()
    {
        var c = new Contadores();
        c.RegistraOcorrencia(1, "3", suprimida: false);
        var antes = c.Instantaneo();

        c.RegistraOcorrencia(1, "3", suprimida: false);

        Assert.Equal(1, antes.OcorrenciasPorIED["3"]);
        Assert.Equal(2, c.Instantaneo().OcorrenciasPorIED["3"]);
    }
}
