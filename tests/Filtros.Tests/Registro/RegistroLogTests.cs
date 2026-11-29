using Filtros.Core.Registro;

namespace Filtros.Tests.Registro;

public class RegistroLogTests
{
    [Fact]
    public void Drena_na_ordem_de_registro()
    {
        var log = new RegistroLog();
        log.Info("a");
        log.Aviso("b");
        log.Erro("c");

        var entradas = log.Drena();

        Assert.Equal(["a", "b", "c"], entradas.Select(e => e.Mensagem));
        Assert.Equal([NivelLog.Info, NivelLog.Aviso, NivelLog.Erro], entradas.Select(e => e.Nivel));
        Assert.Empty(log.Drena());
    }

    [Fact]
    public void Excesso_descarta_as_mais_antigas_e_conta()
    {
        var log = new RegistroLog(capacidade: 3);
        for (var i = 1; i <= 5; i++)
        {
            log.Info(i.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        Assert.Equal(["3", "4", "5"], log.Drena().Select(e => e.Mensagem));
        Assert.Equal(2, log.Perdidas);
    }

    [Fact]
    public void Varias_threads_registram_sem_perder_quando_cabe()
    {
        var log = new RegistroLog(capacidade: 100_000);
        Parallel.For(0, 22, t =>
        {
            for (var i = 0; i < 1000; i++)
            {
                log.Aviso("linha inválida");
            }
        });

        Assert.Equal(22_000, log.Drena().Count);
        Assert.Equal(0, log.Perdidas);
    }

    [Fact]
    public void Drena_respeita_o_maximo()
    {
        var log = new RegistroLog();
        for (var i = 0; i < 10; i++)
        {
            log.Info("x");
        }

        Assert.Equal(4, log.Drena(4).Count);
        Assert.Equal(6, log.Drena().Count);
    }
}
