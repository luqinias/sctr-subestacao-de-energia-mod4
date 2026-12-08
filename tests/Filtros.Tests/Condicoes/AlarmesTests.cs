using System.Diagnostics;
using Filtros.Core.Concorrencia;
using Filtros.Core.Condicoes;
using Filtros.Core.Estatistica;
using Filtros.Core.Pacotes;
using Filtros.Core.Registro;
using Filtros.Core.Saida;
using Filtros.Net.Condicoes;
using Filtros.Net.Monitoramento;
using Filtros.Net.Persistencia;
using Filtros.Net.Recepcao;
using Filtros.Tests.Recepcao;

namespace Filtros.Tests.Condicoes;

/// <summary>Gestão de alarmes no estilo ISA-18.2 (adicional A15): prioridade, silêncio e reconhecimento.</summary>
public sealed class AlarmesTests : IDisposable
{
    private readonly FilaLimitada<Notificacao104> _saida = new(1024);
    private readonly List<EventoRegra> _eventos = [];
    private readonly GerenciaCondicoes _gerencia;

    public AlarmesTests()
    {
        _gerencia = new GerenciaCondicoes(new AmbienteCondicoes(new Contadores(), new RegistroLog(), _saida, new HistogramaLatencia(),
            e => { lock (_eventos) { _eventos.Add(e); } }));
    }

    public void Dispose()
    {
        _gerencia.Dispose();
        _saida.Dispose();
    }

    [Fact]
    public void Prioridade_vai_no_evento_e_pode_mudar_em_execucao()
    {
        var c = _gerencia.Cadastra("ia > 300", prioridade: 1).Condicao!;
        Publica(310);
        Espera(() => Eventos().Count == 1);
        Assert.Equal(1, Eventos()[0].Prioridade);

        Assert.True(_gerencia.DefinePrioridade(c.Id, 3));
        Assert.Equal(3, c.Prioridade);
        Assert.False(_gerencia.DefinePrioridade(c.Id, 4));
    }

    [Fact]
    public void Silenciada_continua_avaliando_e_enviando_o_104_1()
    {
        var c = _gerencia.Cadastra("ia > 300", intervaloMinimoMs: 0).Condicao!;
        _gerencia.Silencia(c.Id, TimeSpan.FromMinutes(5));
        Assert.NotNull(c.SilenciadaAte);

        Publica(310);
        Espera(() => Eventos().Count == 1);
        Assert.True(Eventos()[0].Silenciada);
        Assert.Equal(1, _saida.Quantidade); // o Módulo 3 continua recebendo

        _gerencia.Silencia(c.Id, TimeSpan.Zero);
        Assert.Null(c.SilenciadaAte);
    }

    [Fact]
    public void Reconhecimento_no_monitor()
    {
        var monitor = new MonitorModulos(DestinoVazio.Instancia);
        EventoRegra Disparo(bool silenciada = false) =>
            new(1, "ia > 300 por 200ms", TipoTransicao.Disparo, "1#1", "1", 0, true, DateTimeOffset.Now, 2, silenciada);
        monitor.RegistraEvento(Disparo());
        monitor.RegistraEvento(Disparo());
        monitor.RegistraEvento(Disparo(silenciada: true)); // silenciada não pede reconhecimento
        monitor.RegistraEvento(new EventoRegra(1, "x", TipoTransicao.Normalizacao, "1#1", "1", 10, true, DateTimeOffset.Now));

        var antes = monitor.Instantaneo().EventosRegras;
        Assert.Equal(2, antes.Count(e => e.PendenteDeReconhecimento));

        Assert.Equal(1, monitor.Reconhece(antes.Last(e => e.PendenteDeReconhecimento).Id));
        Assert.Equal(1, monitor.Reconhece());
        Assert.DoesNotContain(monitor.Instantaneo().EventosRegras, e => e.PendenteDeReconhecimento);
    }

    [Fact]
    public void So_temporais_e_P1_pedem_reconhecimento()
    {
        var monitor = new MonitorModulos(DestinoVazio.Instancia);
        EventoRegra Disparo(bool temporal, int prioridade) =>
            new(1, "r", TipoTransicao.Disparo, "1#1", "1", 0, temporal, DateTimeOffset.Now, prioridade);
        monitor.RegistraEvento(Disparo(temporal: false, prioridade: 2)); // simples P2: informativo
        monitor.RegistraEvento(Disparo(temporal: false, prioridade: 3)); // simples P3: informativo
        monitor.RegistraEvento(Disparo(temporal: false, prioridade: 1)); // simples P1: pede
        monitor.RegistraEvento(Disparo(temporal: true, prioridade: 3));  // temporal: pede

        var eventos = monitor.Instantaneo().EventosRegras;

        Assert.Equal(2, eventos.Count(e => !e.ExigeReconhecimento));
        Assert.Equal(2, eventos.Count(e => e.PendenteDeReconhecimento));
        Assert.Equal(0, monitor.Reconhece(eventos.First(e => !e.ExigeReconhecimento).Id)); // informativo não "reconhece"
    }

    [Fact]
    public void Reconhecer_a_regra_reconhece_todos_os_pendentes_dela()
    {
        var monitor = new MonitorModulos(DestinoVazio.Instancia);
        EventoRegra Disparo(int idCondicao) =>
            new(idCondicao, "r", TipoTransicao.Disparo, "1#1", "1", 0, true, DateTimeOffset.Now);
        monitor.RegistraEvento(Disparo(3));
        monitor.RegistraEvento(Disparo(3));
        monitor.RegistraEvento(Disparo(3));
        monitor.RegistraEvento(Disparo(5));

        var umDaRegra3 = monitor.Instantaneo().EventosRegras.First(e => e.Evento.IdCondicao == 3).Id;

        Assert.Equal((3, 3), monitor.ReconheceRegraDoEvento(umDaRegra3));
        var pendentes = monitor.Instantaneo().EventosRegras.Where(e => e.PendenteDeReconhecimento).ToArray();
        Assert.Equal(5, Assert.Single(pendentes).Evento.IdCondicao); // a regra 5 continua pendente
        Assert.Equal((0, 0), monitor.ReconheceRegraDoEvento(999_999));
    }

    [Fact]
    public void Prioridade_fica_gravada_e_volta_na_recarga()
    {
        var caminho = Path.Combine(Path.GetTempPath(), $"m4-prioridade-{Guid.NewGuid():N}.json");
        try
        {
            var arquivo = new ArquivoCondicoes(caminho, new RegistroLog());
            _gerencia.Cadastra("ia > 300", prioridade: 1);
            arquivo.Grava(_gerencia, _gerencia.UltimoId);

            Assert.Equal(1, arquivo.Le()!.Condicoes.Single().Prioridade);
        }
        finally
        {
            File.Delete(caminho);
        }
    }

    private List<EventoRegra> Eventos()
    {
        lock (_eventos)
        {
            return [.. _eventos];
        }
    }

    private void Publica(double ia) =>
        _gerencia.Publica(DecodificadorPacote.Decodifica(LinhasContrato.P991(1, 1, ia: ia)).Pacote!, Stopwatch.GetTimestamp());

    private static void Espera(Func<bool> condicao)
    {
        var relogio = Stopwatch.StartNew();
        while (!condicao())
        {
            Assert.True(relogio.ElapsedMilliseconds < 3000, "Condição não atendida em 3 s.");
            Thread.Sleep(5);
        }
    }
}
