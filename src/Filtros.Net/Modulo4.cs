using Filtros.Core;
using Filtros.Core.Concorrencia;
using Filtros.Core.Condicoes;
using Filtros.Core.Estatistica;
using Filtros.Core.Registro;
using Filtros.Core.Saida;
using Filtros.Net.Condicoes;
using Filtros.Net.Persistencia;
using Filtros.Net.Recepcao;
using Filtros.Net.Saida;
using Filtros.Net.Tempo;

namespace Filtros.Net;

/// <summary>Configuração do módulo inteiro.</summary>
public sealed record ConfiguracaoModulo4
{
    public ConfiguracaoRecepcao Recepcao { get; init; } = new();

    public ConfiguracaoEmissorM3 EmissorM3 { get; init; } = new();

    /// <summary>Servidor NTP para o aviso de relógio (req. 3.6); null desliga a verificação.</summary>
    public string? ServidorNtp { get; init; }

    /// <summary>Arquivo das condições (req. 2.15, P3); null desliga a persistência.</summary>
    public string? ArquivoCondicoes { get; init; }

    /// <summary>Escuta também datagramas UDP na porta de recepção (contingência, req. 2.16, P3).</summary>
    public bool Udp { get; init; }
}

/// <summary>
/// Módulo 4 montado (TR-04 v1.2, Figura 3.1.1): recepção na porta 5400 → distribuidor → uma thread por condição →
/// fila de saída → Emissor M3 na porta 5300; contadores, log e latências compartilhados. A interface só lê cópias.
/// </summary>
public sealed class Modulo4 : IDisposable
{
    private readonly ConteudoArquivoCondicoes? _gravado;
    private bool _persistindo;

    public Modulo4(ConfiguracaoModulo4? config = null, GeradorIdCondicao? ids = null)
    {
        config ??= new ConfiguracaoModulo4();
        Contadores = new Contadores();
        Log = new RegistroLog();
        if (config.ArquivoCondicoes is { } caminho)
        {
            // E1: carrega as condições gravadas; os ids novos começam depois do maior já usado (US6).
            Arquivo = new ArquivoCondicoes(caminho, Log);
            _gravado = Arquivo.Le();
            ids ??= new GeradorIdCondicao(_gravado?.UltimoId ?? 0);
        }

        Emissores = new RegistroEmissores();
        FilaSaida = new FilaLimitada<Notificacao104>(Contrato.CapacidadeFilaSaida);
        LatenciaAvaliacao = new HistogramaLatencia();
        LatenciaEnvio = new HistogramaLatencia();

        Gerencia = new GerenciaCondicoes(new AmbienteCondicoes(Contadores, Log, FilaSaida, LatenciaAvaliacao), ids);
        var processador = new ProcessadorRecepcao(Contadores, Emissores, Log, Gerencia);
        Servidor = new ServidorRecepcao(config.Recepcao, processador, Emissores, Log);
        EmissorM3 = new EmissorModulo3(config.EmissorM3, FilaSaida, Contadores, Log, LatenciaEnvio, DadosRelatorio);
        Ntp = new VerificadorNtp(config.ServidorNtp, Log);
        if (config.Udp)
        {
            Udp = new ReceptorUdp(config.Recepcao.Porta, processador, Log, config.Recepcao.TamanhoMaximoLinhaBytes);
        }
    }

    /// <summary>Persistência das condições, ou null se desligada.</summary>
    public ArquivoCondicoes? Arquivo { get; }

    /// <summary>Contingência UDP, ou null se desligada.</summary>
    public ReceptorUdp? Udp { get; }

    public Contadores Contadores { get; }

    public RegistroLog Log { get; }

    public RegistroEmissores Emissores { get; }

    public FilaLimitada<Notificacao104> FilaSaida { get; }

    /// <summary>Chegada do pacote até o fim da avaliação (req. 3.1, meta p99 ≤ 5 ms).</summary>
    public HistogramaLatencia LatenciaAvaliacao { get; }

    /// <summary>Chegada do pacote até o envio do 104/1 (req. 3.2, meta p99 ≤ 20 ms).</summary>
    public HistogramaLatencia LatenciaEnvio { get; }

    public GerenciaCondicoes Gerencia { get; }

    public ServidorRecepcao Servidor { get; }

    public EmissorModulo3 EmissorM3 { get; }

    public VerificadorNtp Ntp { get; }

    /// <summary>TR Tabela 2.4.2.1, E3: inicia a aceitadora, o watchdog e a thread de saída.</summary>
    public void Inicia()
    {
        Servidor.Inicia();
        EmissorM3.Inicia();
        Ntp.Inicia();
        Udp?.Inicia();
        RecarregaCondicoes();
        Log.Info("Módulo 4 iniciado");
    }

    /// <summary>TR Tabela 2.4.2.1, E6: para a aceitação, encerra as condições e a saída e faz Join (req. 1.8).</summary>
    public bool Para(TimeSpan prazo)
    {
        var inicio = DateTime.UtcNow;
        TimeSpan Resta() => prazo - (DateTime.UtcNow - inicio) is var r && r > TimeSpan.Zero ? r : TimeSpan.Zero;
        // E6: grava as condições antes de encerrar as threads (depois o vetor fica vazio).
        if (_persistindo)
        {
            _persistindo = false;
            Gerencia.Alterada -= GravaCondicoes;
            GravaCondicoes();
        }

        Udp?.Para();
        var ok = Servidor.Para(Resta());
        ok &= Gerencia.EncerraTodas(Resta());
        ok &= EmissorM3.Para(Resta());
        Ntp.Para();
        return ok;
    }

    private void RecarregaCondicoes()
    {
        if (Arquivo is null || _persistindo)
        {
            return;
        }

        var recarregadas = 0;
        foreach (var c in _gravado?.Condicoes ?? [])
        {
            var r = Gerencia.Cadastra(c.Texto, c.TiposDeclarados, c.IntervaloMinimoMs);
            if (r.Sucesso)
            {
                recarregadas++;
            }
            else
            {
                Log.Erro($"Condição gravada recusada na recarga: {c.Texto} ({string.Join("; ", r.Erros)})");
            }
        }

        if (_gravado is not null)
        {
            Log.Info($"{recarregadas} condição(ões) recarregada(s) de {Arquivo.Caminho}");
        }

        _persistindo = true;
        Gerencia.Alterada += GravaCondicoes;
        GravaCondicoes();
    }

    private void GravaCondicoes() => Arquivo?.Grava(Gerencia, Gerencia.UltimoId);

    /// <summary>Cópia do estado para a interface (TR Evento 6, passo 1).</summary>
    public InstantaneoModulo Instantaneo()
    {
        var contadores = Contadores.Instantaneo();
        var agora = System.Diagnostics.Stopwatch.GetTimestamp();
        var freq = (double)System.Diagnostics.Stopwatch.Frequency;
        var condicoes = Gerencia.Condicoes.Select(c => new InstantaneoCondicao(
            c.Id, c.Descricao, c.Expressao.TiposAplicaveis, c.Estado, c.IdThread, c.Avaliados,
            contadores.OcorrenciasPorCondicao.GetValueOrDefault(c.Id), contadores.SuprimidosPorCondicao.GetValueOrDefault(c.Id),
            c.IntervaloMinimoMs, c.Fila.Quantidade, c.Fila.Descartados)).ToArray();
        var emissores = Emissores.Todos
            .Select(e => new InstantaneoEmissor(e.Chave, e.Modulo, e.IdOrigem, e.Estado, (agora - e.UltimoVistoTicks) / freq, e.PacotesPerdidos, e.IdConexao))
            .OrderBy(e => e.Modulo, StringComparer.Ordinal).ThenBy(e => e.IdOrigem)
            .ToArray();
        var conexoes = Servidor.Conexoes;
        return new InstantaneoModulo(
            DateTimeOffset.Now,
            Servidor.Estado,
            Servidor.PortaEfetiva,
            Servidor.UltimoErro,
            EmissorM3.Estado,
            EmissorM3.Destino,
            EmissorM3.SeqSaida,
            conexoes.Count(c => c.Estado is EstadoConexao.Ativa or EstadoConexao.Atrasada or EstadoConexao.Identificada),
            conexoes.Count(c => c.Estado != EstadoConexao.Encerrada),
            contadores,
            condicoes,
            emissores,
            LatenciaAvaliacao.PercentilMs(99),
            LatenciaEnvio.PercentilMs(99),
            FilaSaida.Quantidade,
            FilaSaida.Capacidade,
            Log.Perdidas,
            Ntp.Estado,
            Ntp.DesvioMs,
            Ntp.Servidor);
    }

    /// <summary>Dados do 104/2 a partir de uma cópia consistente (TR Evento 7, passo 2.b).</summary>
    public DadosRelatorio DadosRelatorio()
    {
        var contadores = Contadores.Instantaneo();
        var condicoes = Gerencia.Condicoes
            .Where(c => c.Estado is EstadoCondicao.Ativa or EstadoCondicao.Pausada or EstadoCondicao.Falha)
            .Select(c => new CondicaoRelatorio(c.Id, c.Descricao, c.Estado switch
            {
                EstadoCondicao.Ativa => "ATIVA",
                EstadoCondicao.Pausada => "PAUSADA",
                _ => "FALHA",
            }))
            .ToArray();
        var emissores = Emissores.Todos;
        var perdidos = emissores.Count(e => e.Estado == EstadoEmissor.Perdido);
        return new DadosRelatorio(contadores, condicoes, emissores.Count - perdidos, perdidos);
    }

    public void Dispose()
    {
        Para(TimeSpan.FromSeconds(3));
        Servidor.Dispose();
        EmissorM3.Dispose();
        Gerencia.Dispose();
        Ntp.Dispose();
        Udp?.Dispose();
        FilaSaida.Dispose();
    }
}
