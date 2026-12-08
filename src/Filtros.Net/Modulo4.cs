using Filtros.Core;
using Filtros.Core.Concorrencia;
using Filtros.Core.Condicoes;
using Filtros.Core.Estatistica;
using Filtros.Core.Registro;
using Filtros.Core.Saida;
using Filtros.Net.Condicoes;
using Filtros.Net.Monitoramento;
using Filtros.Net.Notificacao;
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

    /// <summary>Log em disco (melhoria fora do enunciado); null desliga.</summary>
    public ConfiguracaoGravadorLog? Logs { get; init; }

    /// <summary>Avisos ao operador por WhatsApp/Telegram (adicional A14); null desliga.</summary>
    public ConfiguracaoNotificacao? Notificacao { get; init; }
}

/// <summary>
/// Módulo 4 montado (TR-04 v1.2, Figura 3.1.1): recepção na porta 5400 → distribuidor → uma thread por condição →
/// fila de saída → Emissor M3 na porta 5300; contadores, log e latências compartilhados. A interface só lê cópias.
/// </summary>
public sealed class Modulo4 : IDisposable
{
    private readonly ConteudoArquivoCondicoes? _gravado;
    private bool _persistindo;
    private bool _encerrado;
    private int _fase = (int)EstadoAplicacao.Inicializacao; // FSM Aplicação: (início) → E1

    public Modulo4(ConfiguracaoModulo4? config = null, GeradorIdCondicao? ids = null)
    {
        config ??= new ConfiguracaoModulo4();
        Contadores = new Contadores();
        Log = new RegistroLog();
        if (config.Logs is { } logs)
        {
            Gravador = new GravadorLog(logs, Log, Resumo);
        }

        if (config.Notificacao is { } notificacao)
        {
            Notificador = new Notificador(notificacao, Log);
        }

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

        Gerencia = new GerenciaCondicoes(new AmbienteCondicoes(Contadores, Log, FilaSaida, LatenciaAvaliacao, AoEventoRegra), ids);
        if (config.Logs is { } pastaLogs)
        {
            Registrador = new RegistradorPerturbacoes(new ConfiguracaoRegistrador { Pasta = pastaLogs.Pasta }, Log);
        }

        Monitor = new MonitorModulos(Gerencia) { Registrador = Registrador };
        var processador = new ProcessadorRecepcao(Contadores, Emissores, Log, Monitor);
        Servidor = new ServidorRecepcao(config.Recepcao, processador, Emissores, Log);
        EmissorM3 = new EmissorModulo3(config.EmissorM3, FilaSaida, Contadores, Log, LatenciaEnvio, DadosRelatorio);
        if (Gravador is { } g && config.Logs!.RegistrarSaida)
        {
            EmissorM3.AoEnviar = g.RegistraEnviado;
        }

        Ntp = new VerificadorNtp(config.ServidorNtp, Log);
        if (config.Udp)
        {
            Udp = new ReceptorUdp(config.Recepcao.Porta, processador, Log, config.Recepcao.TamanhoMaximoLinhaBytes);
        }
    }

    /// <summary>Persistência das condições, ou null se desligada.</summary>
    public ArquivoCondicoes? Arquivo { get; }

    /// <summary>Log em disco, ou null se desligado.</summary>
    public GravadorLog? Gravador { get; }

    /// <summary>Registrador de perturbações (na pasta dos logs), ou null se o log em disco está desligado.</summary>
    public RegistradorPerturbacoes? Registrador { get; }

    /// <summary>Avisos ao operador fora da tela, ou null se desligados.</summary>
    public Notificador? Notificador { get; }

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

    /// <summary>Visão por módulo do que chega (abas da interface; adicional A13).</summary>
    public MonitorModulos Monitor { get; }

    public ServidorRecepcao Servidor { get; }

    public EmissorModulo3 EmissorM3 { get; }

    public VerificadorNtp Ntp { get; }

    /// <summary>
    /// Estado atual da máquina da aplicação (TR Tabela 2.4.2.1). E4 e E5 vêm do enlace com o Módulo 3; E2, do servidor
    /// sem conseguir abrir a porta.
    /// </summary>
    public EstadoAplicacao Estado
    {
        get
        {
            var fase = (EstadoAplicacao)Volatile.Read(ref _fase);
            if (fase != EstadoAplicacao.OperacaoNormal)
            {
                return fase;
            }

            if (Servidor.Estado == EstadoServidor.Erro)
            {
                return EstadoAplicacao.ErroInicializacao; // FSM Aplicação: E4 → E2 (porta ocupada) e volta sozinha
            }

            // FSM Aplicação: E4 → E5 (enlace com o M3 caiu) | E5 → E4 (enlace restabelecido)
            return EmissorM3.Estado == EstadoEnlace.Conectado ? EstadoAplicacao.OperacaoNormal : EstadoAplicacao.OperacaoDegradada;
        }
    }

    /// <summary>TR Tabela 2.4.2.1, E3: inicia a aceitadora, o watchdog e a thread de saída.</summary>
    public void Inicia()
    {
        Volatile.Write(ref _fase, (int)EstadoAplicacao.IniciandoServicos); // FSM Aplicação: E1 → E3
        Gravador?.Inicia(); // primeiro: o cabeçalho do arquivo vem antes de tudo
        Notificador?.Inicia();
        Registrador?.Inicia();
        Servidor.Inicia();
        EmissorM3.Inicia();
        Ntp.Inicia();
        Udp?.Inicia();
        RecarregaCondicoes();
        Log.Info("Módulo 4 iniciado");
        Volatile.Write(ref _fase, (int)EstadoAplicacao.OperacaoNormal); // FSM Aplicação: E3 → E4 (automática)
    }

    /// <summary>TR Tabela 2.4.2.1, E6: para a aceitação, encerra as condições e a saída e faz Join (req. 1.8).</summary>
    public bool Para(TimeSpan prazo)
    {
        var inicio = DateTime.UtcNow;
        Volatile.Write(ref _fase, (int)EstadoAplicacao.Encerramento); // FSM Aplicação: E4 | E5 → E6 (operador fechou)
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
        if (!_encerrado)
        {
            _encerrado = true;
            Registrador?.Para();
            Log.Info("Módulo 4 encerrado");
            Notificador?.Para(TimeSpan.FromSeconds(2)); // deixa sair o aviso de encerramento
            if (Gravador is not null)
            {
                ok &= Gravador.Para(Resta() > TimeSpan.FromSeconds(1) ? Resta() : TimeSpan.FromSeconds(1));
            }
        }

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
            var r = Gerencia.Cadastra(c.Texto, c.TiposDeclarados, c.IntervaloMinimoMs, c.Prioridade is >= 1 and <= 3 ? c.Prioridade : 2);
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

    /// <summary>Disparo ou normalização de uma regra (thread da condição): só repassa a quem enfileira.</summary>
    private void AoEventoRegra(EventoRegra e)
    {
        Monitor?.RegistraEvento(e);
        Registrador?.AoEvento(e);
        Notificador?.Enfileira(e);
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
            c.IntervaloMinimoMs, c.Fila.Quantidade, c.Fila.Descartados, c.Temporal, c.Disparadas, c.Episodios, c.Prioridade, c.SilenciadaAte)).ToArray();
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

    /// <summary>
    /// Linha de resumo do log em disco (a cada 60 s): os mesmos números do 104/2 e do painel, para conferir depois
    /// o que o Módulo 3 recebeu (seq e pacotesRecebidos só crescem durante a execução).
    /// </summary>
    public string Resumo()
    {
        var c = Contadores.Instantaneo();
        var emissores = Emissores.Todos;
        var perdidos = emissores.Count(e => e.Estado == EstadoEmissor.Perdido);
        static string I(FormattableString f) => f.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return I(
            $"recebidos={c.RecebidosTotal}; descartados={c.DescartadosInvalidos}; ignorados={c.IgnoradosTipoDesconhecido}; ") +
            I($"duplicados={c.Duplicados}; ocorrências={c.OcorrenciasTotal}; enviados 104/1={c.Enviados104}, 104/2={c.Enviados104_2}, ") +
            I($"1/1={c.EnviadosHeartbeat}; relatórios descartados={c.RelatoriosDescartados}; seq de saída={EmissorM3.SeqSaida}; ") +
            I($"enlace M3={EmissorM3.Estado} ({EmissorM3.Destino}, {EmissorM3.Conexoes} conexão(ões)); ") +
            I($"emissores ativos={emissores.Count - perdidos}, perdidos={perdidos}; condições={Gerencia.Condicoes.Count}; ") +
            I($"fila de saída={FilaSaida.Quantidade}/{FilaSaida.Capacidade}; NTP={Ntp.Estado} ({Ntp.DesvioMs:0.#} ms)");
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
        Notificador?.Dispose();
        Registrador?.Dispose();
        Gravador?.Dispose();
        FilaSaida.Dispose();
    }
}
