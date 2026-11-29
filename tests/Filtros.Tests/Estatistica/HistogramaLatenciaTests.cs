using Filtros.Core.Estatistica;

namespace Filtros.Tests.Estatistica;

public class HistogramaLatenciaTests
{
    [Fact]
    public void Sem_medicoes_nao_ha_percentil()
    {
        Assert.Null(new HistogramaLatencia().PercentilMs(99));
    }

    [Fact]
    public void P99_com_resolucao_de_10_microssegundos()
    {
        var h = new HistogramaLatencia();
        for (var i = 0; i < 990; i++)
        {
            h.RegistraMicros(1_000); // 1 ms
        }

        for (var i = 0; i < 10; i++)
        {
            h.RegistraMicros(7_000); // 7 ms
        }

        Assert.Equal(1.01, h.PercentilMs(99)!.Value, 3);
        Assert.Equal(7.01, h.PercentilMs(99.9)!.Value, 3);
        Assert.Equal(7.0, h.MaximoMs, 3);
        Assert.Equal(1000, h.Total);
    }

    [Fact]
    public void Acima_de_100_ms_usa_o_maximo()
    {
        var h = new HistogramaLatencia();
        h.RegistraMicros(250_000);

        Assert.Equal(250.0, h.PercentilMs(99)!.Value, 3);
    }

    [Fact]
    public void Registros_em_paralelo()
    {
        var h = new HistogramaLatencia();
        Parallel.For(0, 100_000, i => h.RegistraMicros(i % 5000));

        Assert.Equal(100_000, h.Total);
        Assert.Equal(4.999, h.MaximoMs, 3);
    }
}
