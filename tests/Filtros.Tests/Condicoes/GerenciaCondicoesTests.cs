using System.Diagnostics;
using Filtros.Core.Concorrencia;
using Filtros.Core.Estatistica;
using Filtros.Core.Pacotes;
using Filtros.Core.Registro;
using Filtros.Core.Saida;
using Filtros.Net.Condicoes;
using Filtros.Tests.Recepcao;

namespace Filtros.Tests.Condicoes;

/// <summary>Threads de condição e distribuidor (TR-04 v1.2, req. 1.4, 1.7, 2.7, 2.8, 2.12; testes T6, T7, T10, T11).</summary>
public sealed class GerenciaCondicoesTests : IDisposable
{
    private readonly Contadores _contadores = new();
    private readonly RegistroLog _log = new(capacidade: 100_000);
    private readonly FilaLimitada<Notificacao104> _saida = new(1024);
    private readonly GerenciaCondicoes _gerencia;

    public GerenciaCondicoesTests()
    {
        _gerencia = new GerenciaCondicoes(new AmbienteCondicoes(_contadores, _log, _saida, new HistogramaLatencia()));
    }

    public void Dispose()
    {
        _gerencia.Dispose();
        _saida.Dispose();
    }

    [Fact]
    public void Cadastro_invalido_nao_ganha_id()
    {
        var r = _gerencia.Cadastra("xyz > 1");

        Assert.False(r.Sucesso);
        Assert.Empty(_gerencia.Condicoes);
        Assert.Equal(1, _gerencia.Cadastra("ia > 1").Condicao!.Id);
    }

    [Fact]
    public void T11_ocorrencia_gera_104_1_com_os_dados_do_pacote()
    {
        var c = Cadastra("ia > 15 && idMU == 3");

        Publica(LinhasContrato.P991(3, 4530, ia: 18));
        Publica(LinhasContrato.P991(3, 4531, ia: 12)); // não atende
        Publica(LinhasContrato.P991(4, 10, ia: 18));   // outro MU

        Assert.True(_saida.TentaRetirar(out var n, TimeSpan.FromSeconds(2)));
        Assert.Equal(new Notificacao104(c.Id, "ia > 15 && idMU == 3", "99/1", "1", 3, 4530, n.ChegadaTicks), n);
        EsperaAvaliados(c, 3);
        Assert.Equal(1, _contadores.Instantaneo().OcorrenciasTotal);
        Assert.Equal(1, _contadores.Instantaneo().OcorrenciasPorIED["3"]);
    }

    [Fact]
    public void Distribuidor_so_publica_os_tipos_aplicaveis()
    {
        var c = Cadastra("estado == \"ABERTA\"");

        Publica(LinhasContrato.P991(3, 1));
        Publica(LinhasContrato.P10211(1, "2-1"));

        EsperaAvaliados(c, 1);
        Thread.Sleep(100);
        Assert.Equal(1, c.Avaliados);
        Assert.Equal(1, _contadores.Instantaneo().OcorrenciasTotal);
    }

    [Fact]
    public void Antirrajada_um_104_1_por_intervalo_por_origem()
    {
        // 200 pacotes que atendem, de 2 origens, em menos de 100 ms: 1 envio por origem, o resto suprimido.
        var c = Cadastra("ia > 15", intervaloMs: 100);
        for (var seq = 1; seq <= 100; seq++)
        {
            Publica(LinhasContrato.P991(1, seq, ia: 20));
            Publica(LinhasContrato.P991(2, seq, ia: 20));
        }

        EsperaAvaliados(c, 200);
        var s = _contadores.Instantaneo();
        Assert.Equal(200, s.OcorrenciasTotal);
        Assert.Equal(2, _saida.Quantidade);
        Assert.Equal(198, s.Suprimidos104);
        Assert.Equal(198, s.SuprimidosPorCondicao[c.Id]);

        // Passado o intervalo, a mesma origem volta a gerar 104/1.
        Thread.Sleep(120);
        Publica(LinhasContrato.P991(1, 101, ia: 20));
        EsperaAvaliados(c, 201);
        Assert.Equal(3, _saida.Quantidade);
    }

    [Fact]
    public void Intervalo_zero_envia_todas()
    {
        var c = Cadastra("ia > 15", intervaloMs: 0);
        for (var seq = 1; seq <= 50; seq++)
        {
            Publica(LinhasContrato.P991(1, seq, ia: 20));
        }

        EsperaAvaliados(c, 50);
        Assert.Equal(50, _saida.Quantidade);
    }

    [Fact]
    public void Cada_condicao_tem_a_sua_thread()
    {
        var condicoes = Enumerable.Range(0, 10).Select(i => Cadastra($"ia > {i}")).ToArray();
        Publica(LinhasContrato.P991(1, 1, ia: 50));

        foreach (var c in condicoes)
        {
            EsperaAvaliados(c, 1);
        }

        Assert.Equal(10, condicoes.Select(c => c.IdThread).Distinct().Count());
        Assert.DoesNotContain(Environment.CurrentManagedThreadId, condicoes.Select(c => c.IdThread));
    }

    [Fact]
    public void T10_falha_em_uma_condicao_nao_afeta_as_demais()
    {
        var c1 = Cadastra("ia > 15", intervaloMs: 0);
        var c2 = Cadastra("ia > 15", intervaloMs: 0);
        var c3 = Cadastra("ia > 15", intervaloMs: 0);

        c3.InjetaFalha();
        for (var seq = 1; seq <= 20; seq++)
        {
            Publica(LinhasContrato.P991(1, seq, ia: 20));
        }

        EsperaAvaliados(c1, 20);
        EsperaAvaliados(c2, 20);
        Espera(() => c3.Estado == EstadoCondicao.Falha);
        Assert.Equal(40, _contadores.Instantaneo().OcorrenciasTotal);
        Assert.Contains(_log.Drena(), e => e.Nivel == NivelLog.Erro && e.Mensagem.Contains("Condição 3", StringComparison.Ordinal));
        Assert.False(c3.Aceita("99/1")); // a condição em falha não recebe mais pacotes
    }

    [Fact]
    public void T7_pausar_retomar_e_remover_em_operacao()
    {
        var c1 = Cadastra("ia > 15", intervaloMs: 0);
        var c2 = Cadastra("ia > 15", intervaloMs: 0);

        Assert.True(_gerencia.Pausa(c1.Id));
        Publica(LinhasContrato.P991(1, 1, ia: 20));
        EsperaAvaliados(c2, 1);
        Assert.Equal(0, c1.Avaliados);

        Assert.True(_gerencia.Retoma(c1.Id));
        Publica(LinhasContrato.P991(1, 2, ia: 20));
        EsperaAvaliados(c1, 1);

        Assert.True(_gerencia.Remove(c2.Id));
        Assert.Equal(EstadoCondicao.Encerrada, c2.Estado);
        Assert.False(c2.Thread.IsAlive);
        Assert.Equal([c1.Id], _gerencia.Condicoes.Select(c => c.Id));

        // O id removido não volta.
        Assert.Equal(3, Cadastra("ib > 1").Id);
        Assert.False(_gerencia.Remove(c2.Id));
    }

    [Fact]
    public void T6_fila_cheia_descarta_o_mais_antigo_sem_bloquear_a_recepcao()
    {
        var lenta = Cadastra("ia > 15", intervaloMs: 0);
        var rapida = Cadastra("ia > 15", intervaloMs: 0);
        lenta.InjetaAtraso(50);
        var pacotes = Enumerable.Range(1, 5000).Select(seq => Decodifica(LinhasContrato.P991(1, seq, ia: 20))).ToArray();

        var relogio = Stopwatch.StartNew();
        foreach (var p in pacotes)
        {
            _gerencia.Publica(p, Stopwatch.GetTimestamp());
        }

        // 5000 publicações com uma condição travada: a recepção não espera (bem menos de 1 ms por pacote).
        Assert.True(relogio.ElapsedMilliseconds < 1000, $"{relogio.ElapsedMilliseconds} ms");
        // Nada se perde sem ser contado: avaliados + descartados da fila = publicados, em cada condição.
        Espera(() => rapida.Avaliados + rapida.Fila.Descartados == 5000);
        Assert.True(lenta.Fila.Descartados > 0);
        Assert.Equal(lenta.Fila.Descartados + rapida.Fila.Descartados, _contadores.Instantaneo().DescartadosFilaCondicao);
        Assert.True(lenta.Fila.Quantidade <= lenta.Fila.Capacidade);
        lenta.InjetaAtraso(0);
    }

    [Fact]
    public async Task Cadastro_durante_a_rajada_nao_perde_pacotes_das_demais()
    {
        var fixa = Cadastra("ia > 15", intervaloMs: 0);
        using var parar = new CancellationTokenSource();
        var cadastros = Task.Run(() =>
        {
            var i = 0;
            while (!parar.IsCancellationRequested)
            {
                var c = _gerencia.Cadastra($"ib > {i++}");
                _gerencia.Remove(c.Condicao!.Id);
            }
        });

        const int total = 3000;
        Parallel.For(1, total + 1, seq => Publica(LinhasContrato.P991(1 + (seq % 10), seq, ia: 20)));
        await parar.CancelAsync();
        await cadastros;

        EsperaAvaliados(fixa, total);
        Assert.Equal(0, _contadores.Instantaneo().DescartadosFilaCondicao);
    }

    private CondicaoAtiva Cadastra(string texto, int intervaloMs = 100)
    {
        var r = _gerencia.Cadastra(texto, intervaloMinimoMs: intervaloMs);
        Assert.True(r.Sucesso, string.Join("; ", r.Erros));
        return r.Condicao!;
    }

    private void Publica(string linha) => _gerencia.Publica(Decodifica(linha), Stopwatch.GetTimestamp());

    private static Pacote Decodifica(string linha) => DecodificadorPacote.Decodifica(linha).Pacote!;

    private static void EsperaAvaliados(CondicaoAtiva c, long n) => Espera(() => c.Avaliados >= n);

    private static void Espera(Func<bool> condicao, int limiteMs = 5000)
    {
        var relogio = Stopwatch.StartNew();
        while (!condicao())
        {
            Assert.True(relogio.ElapsedMilliseconds < limiteMs, $"Condição não atendida em {limiteMs} ms.");
            Thread.Sleep(5);
        }
    }
}
