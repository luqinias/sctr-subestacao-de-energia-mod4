using System.Diagnostics;
using Filtros.Core;
using Filtros.Core.Concorrencia;
using Filtros.Core.Condicoes;
using Filtros.Core.Estatistica;
using Filtros.Core.Pacotes;
using Filtros.Core.Registro;
using Filtros.Core.Saida;

namespace Filtros.Net.Condicoes;

/// <summary>Estado de uma condição (TR-04 v1.2, Tabela 2.4.2.2).</summary>
public enum EstadoCondicao
{
    Ativa,
    Pausada,
    Falha,
    Encerrando,
    Encerrada,
}

/// <summary>Pacote na fila de uma condição, com o instante de chegada (t0 do Evento 1).</summary>
public readonly record struct ItemCondicao(Pacote Pacote, long ChegadaTicks);

/// <summary>
/// Disparo ou normalização de uma regra, para a interface e as notificações. Nas regras simples, só os disparos que
/// geraram 104/1 (os suprimidos pela antirrajada não viram evento).
/// </summary>
public sealed record EventoRegra(
    int IdCondicao,
    string Descricao,
    TipoTransicao Tipo,
    string Origem,
    string ChaveIED,
    double DuracaoMs,
    bool Temporal,
    DateTimeOffset Instante,
    int Prioridade = CondicaoAtiva.PrioridadePadrao,
    bool Silenciada = false);

/// <summary>Recursos compartilhados que as threads de condição usam.</summary>
/// <param name="AoEvento">Opcional; chamado na thread da condição: deve só enfileirar.</param>
public sealed record AmbienteCondicoes(
    Contadores Contadores,
    RegistroLog Log,
    FilaLimitada<Notificacao104> FilaSaida,
    HistogramaLatencia LatenciaAvaliacao,
    Action<EventoRegra>? AoEvento = null);

/// <summary>
/// Uma condição cadastrada, com a sua thread e a sua fila (TR-04 v1.2, req. 2.7, Evento 2 e Tabela 3.1.1).
/// A expressão é imutável: editar equivale a criar outra condição.
/// </summary>
public sealed class CondicaoAtiva : IDisposable
{
    private readonly AmbienteCondicoes _amb;
    private readonly HashSet<string> _tipos;
    private readonly ManualResetEventSlim _liberada = new(initialState: true);
    private readonly CancellationTokenSource _cancelamento = new();
    private readonly Dictionary<string, long> _ultimoEnvioPorOrigem = new(StringComparer.Ordinal); // só a thread da condição usa
    private readonly long _intervaloMinimoTicks;
    private readonly AvaliadorTemporal? _temporal;
    private readonly List<Transicao> _transicoes = [];
    private int _estado;
    private int _disparadas;
    private long _episodios;
    private int _falhaInjetada;
    private int _atrasoInjetadoMs;
    private long _avaliados;

    internal CondicaoAtiva(int id, ExpressaoValidada expressao, int intervaloMinimoMs, AmbienteCondicoes ambiente)
    {
        Id = id;
        Expressao = expressao;
        IntervaloMinimoMs = intervaloMinimoMs;
        _intervaloMinimoTicks = Stopwatch.Frequency * intervaloMinimoMs / 1000;
        _amb = ambiente;
        _tipos = new HashSet<string>(expressao.TiposAplicaveis, StringComparer.Ordinal);
        Fila = new FilaLimitada<ItemCondicao>(Contrato.CapacidadeFilaCondicao);
        _temporal = expressao.Temporal is null ? null : new AvaliadorTemporal(expressao, Stopwatch.Frequency);
        CriadaEm = DateTimeOffset.UtcNow;
        Thread = new Thread(Laco) { IsBackground = true, Name = $"Condição {id}" };
    }

    public const int PrioridadePadrao = 2;

    private int _prioridade = PrioridadePadrao;
    private long _silenciadaAteTicks;

    public int Id { get; }

    /// <summary>Prioridade do alarme (ISA-18.2): 1 = alta, 2 = média, 3 = baixa. Pode mudar em execução.</summary>
    public int Prioridade
    {
        get => Volatile.Read(ref _prioridade);
        set => Volatile.Write(ref _prioridade, value);
    }

    /// <summary>Fim do silêncio (shelving) dos avisos desta condição; null = não silenciada.</summary>
    public DateTimeOffset? SilenciadaAte
    {
        get => Interlocked.Read(ref _silenciadaAteTicks) is var t && t > DateTimeOffset.Now.UtcTicks ? new DateTimeOffset(t, TimeSpan.Zero).ToLocalTime() : null;
        set => Interlocked.Exchange(ref _silenciadaAteTicks, value?.UtcTicks ?? 0);
    }

    public ExpressaoValidada Expressao { get; }

    public string Descricao => Expressao.TextoCanonico;

    public int IntervaloMinimoMs { get; }

    public DateTimeOffset CriadaEm { get; }

    public FilaLimitada<ItemCondicao> Fila { get; }

    internal Thread Thread { get; }

    /// <summary>ManagedThreadId da thread da condição (coluna "thread" do painel ❷; teste T6/T15).</summary>
    public int IdThread { get; private set; }

    public EstadoCondicao Estado => (EstadoCondicao)Volatile.Read(ref _estado);

    /// <summary>Pacotes avaliados por esta condição.</summary>
    public long Avaliados => Interlocked.Read(ref _avaliados);

    /// <summary>Regra temporal (adicional A12)?</summary>
    public bool Temporal => _temporal is not null;

    /// <summary>Emissores com episódio aberto agora (persistência, contagem e agregado); prazos abertos nas formas apos.</summary>
    public int Disparadas => Volatile.Read(ref _disparadas);

    /// <summary>Disparos de uma regra temporal desde o cadastro.</summary>
    public long Episodios => Interlocked.Read(ref _episodios);

    /// <summary>Verdadeiro se o pacote deve ir para a fila desta condição (TR Evento 1, passo j).</summary>
    public bool Aceita(string tipo) => Estado == EstadoCondicao.Ativa && _tipos.Contains(tipo);

    internal void Inicia() => Thread.Start();

    /// <summary>Pausa: o distribuidor deixa de publicar e a thread fica bloqueada (TR Tabela 2.4.2.2).</summary>
    internal bool Pausa()
    {
        // FSM Condição: ATIVA → PAUSADA (operador pausou)
        if (Interlocked.CompareExchange(ref _estado, (int)EstadoCondicao.Pausada, (int)EstadoCondicao.Ativa) != (int)EstadoCondicao.Ativa)
        {
            return false;
        }

        _liberada.Reset();
        return true;
    }

    internal bool Retoma()
    {
        // FSM Condição: PAUSADA → ATIVA (operador retomou)
        if (Interlocked.CompareExchange(ref _estado, (int)EstadoCondicao.Ativa, (int)EstadoCondicao.Pausada) != (int)EstadoCondicao.Pausada)
        {
            return false;
        }

        _liberada.Set();
        return true;
    }

    /// <summary>Remoção: fecha a fila; a thread descarta o que restou e termina (TR Evento 3, passo 3).</summary>
    internal void Encerra()
    {
        var atual = Estado;
        if (atual is EstadoCondicao.Encerrando or EstadoCondicao.Encerrada)
        {
            return;
        }

        if (atual != EstadoCondicao.Falha)
        {
            // FSM Condição: ATIVA | PAUSADA → ENCERRANDO (operador removeu; FALHA continua FALHA até a thread sair)
            Volatile.Write(ref _estado, (int)EstadoCondicao.Encerrando);
        }

        Fila.CompletaAdicao();
        _liberada.Set();
    }

    /// <summary>Cancela a espera da thread (encerramento do programa).</summary>
    internal void Cancela()
    {
        Encerra();
        _cancelamento.Cancel();
    }

    /// <summary>Ponto de injeção de falha do teste T10: a próxima avaliação lança uma exceção.</summary>
    public void InjetaFalha() => Volatile.Write(ref _falhaInjetada, 1);

    /// <summary>
    /// Atraso artificial por pacote, para encher a fila no teste T6 (a pausa não serve: com a condição pausada o
    /// distribuidor deixa de publicar). 0 desliga.
    /// </summary>
    public void InjetaAtraso(int milissegundos) => Volatile.Write(ref _atrasoInjetadoMs, Math.Max(0, milissegundos));

    public void Dispose()
    {
        Fila.Dispose();
        _liberada.Dispose();
        _cancelamento.Dispose();
    }

    // ------------------------------------------------------------------ thread da condição (Evento 2)

    private void Laco()
    {
        IdThread = Environment.CurrentManagedThreadId;
        var token = _cancelamento.Token;
        try
        {
            while (true)
            {
                // Regra com prazo (ausência/sequência): acorda no prazo mais próximo, mesmo sem pacote chegando.
                var espera = Timeout.InfiniteTimeSpan;
                if (_temporal?.ProximoPrazo is { } prazo)
                {
                    var ticks = Math.Max(0, prazo - Stopwatch.GetTimestamp());
                    espera = TimeSpan.FromTicks(ticks * TimeSpan.TicksPerSecond / Stopwatch.Frequency);
                }

                if (Fila.TentaRetirar(out var item, espera, token))
                {
                    _liberada.Wait(token); // pausada: bloqueada aqui
                    if (Estado == EstadoCondicao.Encerrando)
                    {
                        continue; // drena sem avaliar
                    }

                    Processa(item);
                }
                else if (Fila.Completa)
                {
                    break; // fila fechada e vazia (remoção)
                }

                if (_temporal is not null && Estado == EstadoCondicao.Ativa)
                {
                    _temporal.Expira(Stopwatch.GetTimestamp(), _transicoes);
                    AplicaTransicoes(Stopwatch.GetTimestamp());
                }
            }
        }
        catch (OperationCanceledException)
        {
            // encerramento do programa
        }
#pragma warning disable CA1031 // A falha fica isolada nesta condição (TR req. 1.4): as demais seguem avaliando.
        catch (Exception e)
#pragma warning restore CA1031
        {
            // FSM Condição: ATIVA → FALHA (exceção isolada nesta condição; as demais seguem)
            Volatile.Write(ref _estado, (int)EstadoCondicao.Falha);
            _amb.Log.Erro($"Condição {Id} ({Descricao}) em FALHA: {e.Message}. As demais condições seguem.");
            return;
        }

        // FSM Condição: ENCERRANDO → ENCERRADA (fila drenada, a thread terminou)
        Volatile.Write(ref _estado, (int)EstadoCondicao.Encerrada);
    }

    private void Processa(ItemCondicao item)
    {
        if (Volatile.Read(ref _falhaInjetada) == 1)
        {
            throw new InvalidOperationException("falha injetada para o teste T10");
        }

        var atraso = Volatile.Read(ref _atrasoInjetadoMs);
        if (atraso > 0)
        {
            Thread.Sleep(atraso);
        }

        var pacote = item.Pacote;
        bool anomalia;
        if (_temporal is not null)
        {
            _temporal.Expira(item.ChegadaTicks, _transicoes); // prazos vencidos antes deste pacote chegar
            _temporal.Processa(pacote, item.ChegadaTicks, _transicoes, out anomalia);
            AplicaTransicoes(item.ChegadaTicks);
        }
        else if (Expressao.Avalia(pacote, out anomalia))
        {
            RegistraOcorrencia(pacote, item.ChegadaTicks);
        }

        if (anomalia)
        {
            _amb.Contadores.RegistraAnomaliaTipoCampo();
        }

        _amb.LatenciaAvaliacao.RegistraTicks(Stopwatch.GetTimestamp() - item.ChegadaTicks);
        Interlocked.Increment(ref _avaliados); // avaliação concluída, inclusive o 104/1 enfileirado
    }

    /// <summary>TR Evento 2, passo d: conta e, passado o intervalo mínimo por (condição, origem), enfileira o 104/1.</summary>
    private void RegistraOcorrencia(Pacote pacote, long chegadaTicks)
    {
        var agora = Stopwatch.GetTimestamp();
        var origem = pacote.ChaveEmissor;
        var envia = !_ultimoEnvioPorOrigem.TryGetValue(origem, out var ultimo) || agora - ultimo >= _intervaloMinimoTicks;
        _amb.Contadores.RegistraOcorrencia(Id, pacote.ChaveIED, suprimida: !envia);
        if (!envia)
        {
            return;
        }

        _ultimoEnvioPorOrigem[origem] = agora;
        Envia104(pacote, chegadaTicks);
        _amb.AoEvento?.Invoke(new EventoRegra(Id, Descricao, TipoTransicao.Disparo, origem, pacote.ChaveIED, 0, false, DateTimeOffset.Now, Prioridade, SilenciadaAte is not null));
    }

    private void Envia104(Pacote pacote, long chegadaTicks)
    {
        var notificacao = new Notificacao104(Id, Descricao, pacote.Tipo, pacote.Modulo, pacote.IdOrigem, pacote.Seq, chegadaTicks);
        if (_amb.FilaSaida.Publica(notificacao) != ResultadoPublicacao.Inserido)
        {
            _amb.Contadores.RegistraDescartadoFilaSaida(); // o mais antigo saiu (ou a fila já foi fechada)
        }
    }

    /// <summary>
    /// Regra temporal: cada disparo é uma ocorrência e um 104/1 (sem antirrajada: o episódio já limita a repetição);
    /// a normalização fica no M4 (log, tela e notificação), sem pacote ao Módulo 3.
    /// </summary>
    private void AplicaTransicoes(long instanteTicks)
    {
        foreach (var t in _transicoes)
        {
            var origem = DescreveOrigem(t);
            if (t.Tipo == TipoTransicao.Disparo)
            {
                Interlocked.Increment(ref _episodios);
                _amb.Contadores.RegistraOcorrencia(Id, t.Pacote.ChaveIED, suprimida: false);
                Envia104(t.Pacote, instanteTicks);
                _amb.Log.Aviso($"Condição {Id} ({Descricao}) DISPAROU: {origem}");
            }
            else
            {
                _amb.Log.Info($"Condição {Id} ({Descricao}) normalizou: {origem}, após {t.DuracaoMs / 1000:0.0##} s");
            }

            _amb.AoEvento?.Invoke(new EventoRegra(Id, Descricao, t.Tipo, origem, t.Pacote.ChaveIED, t.DuracaoMs, true, DateTimeOffset.Now, Prioridade, SilenciadaAte is not null));
        }

        _transicoes.Clear();
        Volatile.Write(ref _disparadas, _temporal!.Disparadas + _temporal.Pendentes);
    }

    private string DescreveOrigem(Transicao t) => Expressao.Temporal!.Forma switch
    {
        FormaTemporal.Ausencia => $"{t.Pacote.Tipo} {Expressao.Temporal.CampoCorrelacao} = {t.Origem} sem {Expressao.Temporal.TipoB} em {RegraTemporal.Duracao(Expressao.Temporal.JanelaMs)}",
        FormaTemporal.Sequencia => $"{Expressao.Temporal.TipoA} → {t.Pacote.Tipo} com {Expressao.Temporal.CampoCorrelacao} = {t.Origem} em {t.DuracaoMs:0.#} ms",
        _ => $"emissor {t.Origem} (IED {t.Pacote.ChaveIED})",
    };
}
