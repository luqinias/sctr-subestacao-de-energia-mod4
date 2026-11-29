using System.Diagnostics;
using Filtros.Core.Concorrencia;

namespace Filtros.Tests.Concorrencia;

/// <summary>Fila limitada com descarte do mais antigo (TR-04 v1.2, req. 1.7).</summary>
public class FilaLimitadaTests
{
    private static readonly TimeSpan Curto = TimeSpan.FromMilliseconds(50);

    [Fact]
    public void Cheia_descarta_o_mais_antigo_sem_bloquear()
    {
        using var fila = new FilaLimitada<int>(3);
        for (var i = 1; i <= 3; i++)
        {
            Assert.Equal(ResultadoPublicacao.Inserido, fila.Publica(i));
        }

        Assert.Equal(ResultadoPublicacao.DescartouAntigo, fila.Publica(4));
        Assert.Equal(ResultadoPublicacao.DescartouAntigo, fila.Publica(5));

        Assert.Equal(3, fila.Quantidade);
        Assert.Equal(2, fila.Descartados);
        Assert.Equal([3, 4, 5], RetiraTudo(fila));
    }

    [Fact]
    public void TentaRetirar_respeita_o_tempo_limite()
    {
        using var fila = new FilaLimitada<int>(4);
        var relogio = Stopwatch.StartNew();

        Assert.False(fila.TentaRetirar(out _, Curto));
        Assert.True(relogio.Elapsed >= TimeSpan.FromMilliseconds(40));
    }

    [Fact]
    public async Task Retira_espera_o_produtor()
    {
        using var fila = new FilaLimitada<string>(4);
        var consumidor = Task.Run(() => fila.Retira(out var item) ? item : null);

        Thread.Sleep(50);
        fila.Publica("pacote");

        Assert.Equal("pacote", await consumidor.WaitAsync(TimeSpan.FromSeconds(2)));
    }

    [Fact]
    public async Task Cancelamento_destrava_o_consumidor()
    {
        using var fila = new FilaLimitada<int>(4);
        using var cts = new CancellationTokenSource();
        var consumidor = Task.Run(() => fila.Retira(out _, cts.Token));

        cts.CancelAfter(50);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => consumidor.WaitAsync(TimeSpan.FromSeconds(2)));
    }

    [Fact]
    public void Completar_drena_o_restante_e_depois_encerra()
    {
        // TR Evento 3, passo 3: remover a condição fecha a fila; a thread drena e termina.
        using var fila = new FilaLimitada<int>(8);
        fila.Publica(1);
        fila.Publica(2);

        fila.CompletaAdicao();

        Assert.Equal(ResultadoPublicacao.Recusado, fila.Publica(3));
        Assert.Equal([1, 2], RetiraTudo(fila));
        Assert.False(fila.Retira(out _));
        Assert.False(fila.Retira(out _)); // continua sinalizada
    }

    [Fact]
    public async Task Completar_destrava_consumidor_parado()
    {
        using var fila = new FilaLimitada<int>(8);
        var consumidor = Task.Run(() => fila.Retira(out _));

        Thread.Sleep(50);
        fila.CompletaAdicao();

        Assert.False(await consumidor.WaitAsync(TimeSpan.FromSeconds(2)));
    }

    [Fact]
    public async Task Varios_produtores_sem_perda_quando_cabe()
    {
        const int produtores = 22;
        const int porProdutor = 5_000;
        using var fila = new FilaLimitada<int>(produtores * porProdutor);
        var soma = 0L;
        var recebidos = 0;
        var consumidor = Task.Run(() =>
        {
            while (fila.Retira(out var item))
            {
                soma += item;
                recebidos++;
            }
        });

        Parallel.For(0, produtores, p =>
        {
            for (var i = 1; i <= porProdutor; i++)
            {
                fila.Publica(i);
            }
        });
        fila.CompletaAdicao();

        await consumidor.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(produtores * porProdutor, recebidos);
        Assert.Equal(produtores * (long)porProdutor * (porProdutor + 1) / 2, soma);
        Assert.Equal(0, fila.Descartados);
    }

    [Fact]
    public async Task Com_descarte_recebidos_mais_descartados_igual_publicados()
    {
        // Mesma conta da invariante (ii) do TR para a fila de saída.
        const int publicados = 100_000;
        using var fila = new FilaLimitada<int>(64);
        var recebidos = 0;
        var consumidor = Task.Run(() =>
        {
            while (fila.Retira(out _))
            {
                recebidos++;
            }
        });

        Parallel.For(0, 4, _ =>
        {
            for (var i = 0; i < publicados / 4; i++)
            {
                fila.Publica(i);
            }
        });
        fila.CompletaAdicao();

        await consumidor.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(publicados, recebidos + fila.Descartados);
    }

    private static List<int> RetiraTudo(FilaLimitada<int> fila)
    {
        var itens = new List<int>();
        while (fila.TentaRetirar(out var item, TimeSpan.Zero))
        {
            itens.Add(item);
        }

        return itens;
    }
}
