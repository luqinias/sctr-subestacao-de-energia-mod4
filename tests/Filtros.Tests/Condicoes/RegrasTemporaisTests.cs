using System.Diagnostics;
using Filtros.Core.Concorrencia;
using Filtros.Core.Condicoes;
using Filtros.Core.Estatistica;
using Filtros.Core.Pacotes;
using Filtros.Core.Registro;
using Filtros.Core.Saida;
using Filtros.Net.Condicoes;
using Filtros.Tests.Recepcao;

namespace Filtros.Tests.Condicoes;

/// <summary>Regras temporais (adicional A12): persistência, histerese, contagem, agregados, ausência e sequência.</summary>
public class RegrasTemporaisTests
{
    // ------------------------------------------------------------------ linguagem

    [Theory]
    [InlineData("ia>300 por 200 ms", "ia > 300 por 200ms")]
    [InlineData("IA > 300 por 1s", "ia > 300 por 1s")]
    [InlineData("ia > 300 normaliza ia < 280", "ia > 300 normaliza ia < 280")]
    [InlineData("ia > 300 && idMU == 3 por 1.5s normaliza ia < 280", "ia > 300 && idMU == 3 por 1.5s normaliza ia < 280")]
    [InlineData("conta( ia > 300 ) >= 5 em 1s", "conta(ia > 300) >= 5 em 1s")]
    [InlineData("média(IA) > 250 em 500ms", "media(ia) > 250 em 500ms")]
    [InlineData("max(ia) >= 400 em 2s", "max(ia) >= 400 em 2s")]
    [InlineData("após 102/10 sem 102/11 em 100ms por idComando", "apos 102/10 sem 102/11 em 100ms por idComando")]
    [InlineData("apos 99/2 onde ia > 300 com 101/1 em 50ms por IDMU", "apos 99/2 onde ia > 300 com 101/1 em 50ms por idMU")]
    public void Forma_canonica_e_releitura(string texto, string canonica)
    {
        var r = ValidadorCondicao.Valida(texto);

        Assert.True(r.Valida, string.Join("; ", r.Erros));
        Assert.Equal(canonica, r.Expressao!.TextoCanonico);
        Assert.NotNull(r.Expressao.Temporal);
        // A forma canônica é o que fica gravado: precisa voltar à mesma regra.
        Assert.Equal(canonica, ValidadorCondicao.Valida(canonica).Expressao!.TextoCanonico);
    }

    [Fact]
    public void Regra_simples_continua_sem_parte_temporal()
    {
        Assert.Null(ValidadorCondicao.Valida("ia > 300").Expressao!.Temporal);
    }

    [Fact]
    public void Apos_recebe_os_dois_tipos()
    {
        var e = ValidadorCondicao.Valida("apos 102/10 sem 102/11 em 100ms por idComando").Expressao!;

        Assert.Equal(["102/10", "102/11"], e.TiposAplicaveis);
        Assert.Equal(FormaTemporal.Ausencia, e.Temporal!.Forma);
    }

    [Theory]
    [InlineData("ia > 300 por 200", CodigoErro.Sintaxe)]                                 // sem unidade
    [InlineData("ia > 300 por 2min", CodigoErro.Sintaxe)]                                // unidade inválida
    [InlineData("ia > 300 por 61s", CodigoErro.Sintaxe)]                                 // passa de 60 s
    [InlineData("ia > 300 normaliza estado == \"ABERTA\"", CodigoErro.CondicaoInatingivel)]
    [InlineData("conta(ia > 300) >= 2.5 em 1s", CodigoErro.Sintaxe)]
    [InlineData("conta(ia > 300) >= 5", CodigoErro.Sintaxe)]                             // falta a janela
    [InlineData("media(estado) > 1 em 1s", CodigoErro.TipoIncompativel)]
    [InlineData("media(xyz) > 1 em 1s", CodigoErro.CampoDesconhecido)]
    [InlineData("apos 999/9 sem 102/11 em 100ms por idComando", CodigoErro.Sintaxe)]
    [InlineData("apos 102/10 sem 102/10 em 100ms por idComando", CodigoErro.Sintaxe)]
    [InlineData("apos 102/10 sem 102/11 em 100ms por idMU", CodigoErro.CampoDesconhecido)]
    [InlineData("apos 102/10 onde ia > 3 sem 102/11 em 100ms por idComando", CodigoErro.CondicaoInatingivel)]
    [InlineData("apos 102/10 102/11 em 100ms por idComando", CodigoErro.Sintaxe)]
    public void Erros_das_formas_temporais(string texto, CodigoErro codigo)
    {
        var r = ValidadorCondicao.Valida(texto);

        Assert.False(r.Valida);
        Assert.Equal(codigo, r.Erros[0].Codigo);
    }

    // ------------------------------------------------------------------ avaliador (1 tick = 1 ms)

    [Fact]
    public void Persistencia_so_dispara_depois_do_tempo_e_normaliza_quando_a_condicao_cai()
    {
        var (a, saida) = Avaliador("ia > 300 por 200ms");

        a.Processa(P(1, 310), 0, saida, out _);
        a.Processa(P(1, 320), 100, saida, out _);
        Assert.Empty(saida);
        a.Processa(P(1, 330), 200, saida, out _);
        Assert.Equal(TipoTransicao.Disparo, Assert.Single(saida).Tipo);
        a.Processa(P(1, 340), 300, saida, out _); // continua disparada: não repete
        Assert.Single(saida);

        a.Processa(P(1, 100), 450, saida, out _);
        Assert.Equal(TipoTransicao.Normalizacao, saida[1].Tipo);
        Assert.Equal(250, saida[1].DuracaoMs);
        Assert.Equal(0, a.Disparadas);
    }

    [Fact]
    public void Persistencia_zera_se_a_condicao_cair_antes_do_tempo()
    {
        var (a, saida) = Avaliador("ia > 300 por 200ms");

        a.Processa(P(1, 310), 0, saida, out _);
        a.Processa(P(1, 100), 150, saida, out _); // pico isolado
        a.Processa(P(1, 310), 200, saida, out _);
        a.Processa(P(1, 310), 350, saida, out _);

        Assert.Empty(saida);
    }

    [Fact]
    public void Histerese_dispara_uma_vez_por_episodio()
    {
        var (a, saida) = Avaliador("ia > 300 normaliza ia < 280");
        double[] correntes = [310, 290, 305, 299, 301, 270, 310];

        for (var i = 0; i < correntes.Length; i++)
        {
            a.Processa(P(1, correntes[i]), i * 100, saida, out _);
        }

        // Oscilando entre 290 e 305 não repete; só depois de cair abaixo de 280 pode disparar de novo.
        Assert.Equal([TipoTransicao.Disparo, TipoTransicao.Normalizacao, TipoTransicao.Disparo], saida.Select(t => t.Tipo));
    }

    [Fact]
    public void Cada_emissor_tem_o_seu_episodio()
    {
        var (a, saida) = Avaliador("ia > 300 normaliza ia < 280");

        a.Processa(P(1, 310), 0, saida, out _);
        a.Processa(P(2, 310), 0, saida, out _);
        a.Processa(P(1, 270), 10, saida, out _);

        Assert.Equal(["1#1", "1#2", "1#1"], saida.Select(t => t.Origem));
        Assert.Equal(1, a.Disparadas);
    }

    [Fact]
    public void Contagem_em_janela_deslizante()
    {
        var (a, saida) = Avaliador("conta(ia > 300) >= 3 em 1s");

        a.Processa(P(1, 310), 0, saida, out _);
        a.Processa(P(1, 100), 100, saida, out _);
        a.Processa(P(1, 310), 200, saida, out _);
        Assert.Empty(saida);
        a.Processa(P(1, 310), 900, saida, out _);
        Assert.Equal(TipoTransicao.Disparo, Assert.Single(saida).Tipo);

        a.Processa(P(1, 100), 1100, saida, out _); // o de t=0 saiu da janela: 2 na janela
        Assert.Equal(TipoTransicao.Normalizacao, saida[1].Tipo);
    }

    [Fact]
    public void Media_e_maximo_em_janela()
    {
        var (media, s1) = Avaliador("media(ia) > 250 em 1s");
        media.Processa(P(1, 200), 0, s1, out _);
        media.Processa(P(1, 290), 100, s1, out _);
        Assert.Empty(s1); // média 245
        media.Processa(P(1, 280), 200, s1, out _);
        Assert.Single(s1); // média 256,7

        var (max, s2) = Avaliador("max(ia) >= 400 em 500ms");
        max.Processa(P(1, 410), 0, s2, out _);
        max.Processa(P(1, 100), 300, s2, out _);
        Assert.Single(s2);
        max.Processa(P(1, 100), 600, s2, out _); // o 410 saiu da janela
        Assert.Equal(TipoTransicao.Normalizacao, s2[1].Tipo);
    }

    [Fact]
    public void Ausencia_dispara_no_prazo_sem_resposta()
    {
        var (a, saida) = Avaliador("apos 102/10 sem 102/11 em 100ms por idComando");

        a.Processa(Decodifica(LinhasContrato.P10210(1, "2-1")), 0, saida, out _);
        a.Processa(Decodifica(LinhasContrato.P10210(2, "2-2")), 10, saida, out _);
        a.Processa(Decodifica(LinhasContrato.P10210(3, "2-1")), 50, saida, out _); // reenvio: não estica o prazo
        a.Processa(Decodifica(LinhasContrato.P10211(4, "2-2")), 60, saida, out _); // 2-2 respondido
        Assert.Equal(100, a.ProximoPrazo);

        a.Expira(99, saida);
        Assert.Empty(saida);
        a.Expira(110, saida);

        var t = Assert.Single(saida);
        Assert.Equal("2-1", t.Origem);
        Assert.Equal("102/10", t.Pacote.Tipo);
        Assert.Equal(0, a.Pendentes);
    }

    [Fact]
    public void Sequencia_dispara_so_dentro_do_prazo()
    {
        var (a, saida) = Avaliador("apos 102/10 com 102/11 em 100ms por idComando");

        a.Processa(Decodifica(LinhasContrato.P10210(1, "2-1")), 0, saida, out _);
        a.Processa(Decodifica(LinhasContrato.P10211(2, "2-1")), 30, saida, out _);
        a.Processa(Decodifica(LinhasContrato.P10210(3, "2-2")), 40, saida, out _);
        a.Expira(200, saida);
        a.Processa(Decodifica(LinhasContrato.P10211(4, "2-2")), 210, saida, out _); // tarde demais

        var t = Assert.Single(saida);
        Assert.Equal("102/11", t.Pacote.Tipo);
        Assert.Equal(30, t.DuracaoMs);
    }

    [Fact]
    public void Janela_deslizante_com_valores_repetidos()
    {
        var j = new JanelaDeslizante(100);
        j.Adiciona(0, 5);
        j.Adiciona(0, 5);
        j.Adiciona(1, 3);

        j.RemoveAntesDe(0); // nada sai
        Assert.Equal(5, j.Maximo);
        j.Adiciona(2, 1);
        Assert.Equal(1, j.Minimo);
        Assert.Equal(3.5, j.Media);
        j.RemoveAntesDe(1); // saem os dois 5
        Assert.Equal(3, j.Maximo);
        Assert.Equal(2, j.Quantidade);
    }

    // ------------------------------------------------------------------ na thread da condição

    [Fact]
    public void Ausencia_dispara_pelo_prazo_sem_nenhum_pacote_chegando()
    {
        using var saida = new FilaLimitada<Notificacao104>(1024);
        var contadores = new Contadores();
        var eventos = new List<EventoRegra>();
        using var g = new GerenciaCondicoes(new AmbienteCondicoes(contadores, new RegistroLog(), saida, new HistogramaLatencia(),
            e => { lock (eventos) { eventos.Add(e); } }));
        var c = g.Cadastra("apos 102/10 sem 102/11 em 50ms por idComando").Condicao!;

        g.Publica(Decodifica(LinhasContrato.P10210(1, "2-1")), Stopwatch.GetTimestamp());

        Assert.True(saida.TentaRetirar(out var n, TimeSpan.FromSeconds(2)));
        Assert.Equal(c.Id, n.IdCondicao);
        Assert.Equal("102/10", n.TipoDisparo);
        Assert.Equal(1, n.SeqDisparo);
        Assert.Equal(1, contadores.Instantaneo().OcorrenciasTotal);
        Assert.Equal(1, c.Episodios);
        var relogio = Stopwatch.StartNew();
        while (relogio.ElapsedMilliseconds < 2000)
        {
            lock (eventos)
            {
                if (eventos.Count > 0)
                {
                    break;
                }
            }

            Thread.Sleep(5);
        }

        lock (eventos)
        {
            Assert.True(Assert.Single(eventos).Temporal);
        }
    }

    [Fact]
    public void Normalizacao_nao_gera_104_1()
    {
        using var saida = new FilaLimitada<Notificacao104>(1024);
        using var g = new GerenciaCondicoes(new AmbienteCondicoes(new Contadores(), new RegistroLog(), saida, new HistogramaLatencia()));
        var c = g.Cadastra("ia > 300 normaliza ia < 280").Condicao!;

        foreach (var ia in new[] { 310.0, 320, 270, 260 })
        {
            g.Publica(Decodifica(LinhasContrato.P991(1, (long)ia, ia: ia)), Stopwatch.GetTimestamp());
        }

        var relogio = Stopwatch.StartNew();
        while (c.Avaliados < 4 && relogio.ElapsedMilliseconds < 2000)
        {
            Thread.Sleep(5);
        }

        Assert.Equal(1, saida.Quantidade);
        Assert.Equal(0, c.Disparadas);
    }

    private static (AvaliadorTemporal Avaliador, List<Transicao> Saida) Avaliador(string regra)
    {
        var e = ValidadorCondicao.Valida(regra).Expressao!;
        return (new AvaliadorTemporal(e, ticksPorSegundo: 1000), []);
    }

    private static Pacote P(int idMU, double ia) =>
        Decodifica(LinhasContrato.P991(idMU, 1, ia: ia));

    private static Pacote Decodifica(string linha) => DecodificadorPacote.Decodifica(linha).Pacote!;
}
