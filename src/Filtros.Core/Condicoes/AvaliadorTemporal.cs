using System.Globalization;
using Filtros.Core.Pacotes;

namespace Filtros.Core.Condicoes;

public enum TipoTransicao
{
    /// <summary>A regra disparou: gera ocorrência e 104/1.</summary>
    Disparo,

    /// <summary>O episódio terminou (só no M4: tela, log e notificação; nada vai ao Módulo 3).</summary>
    Normalizacao,
}

/// <summary>Mudança de estado de uma regra temporal para um emissor (ou para um par A/B nas formas apos).</summary>
/// <param name="Pacote">Pacote que causou a transição (na ausência, o pacote A que ficou sem resposta).</param>
/// <param name="Origem">Emissor (modulo#idOrigem) ou valor do campo de correlação.</param>
/// <param name="DuracaoMs">Na normalização, quanto tempo o episódio durou.</param>
public readonly record struct Transicao(TipoTransicao Tipo, Pacote Pacote, string Origem, double DuracaoMs);

/// <summary>
/// Máquina de estados de uma regra temporal (adicional A12). Usada por uma única thread, a da condição, então não
/// tem lock. Os instantes são ticks de um relógio monotônico (<c>Stopwatch</c>), passados por quem chama: a chegada
/// do pacote no <see cref="Processa"/> e o "agora" no <see cref="Expira"/>.
/// <list type="bullet">
/// <item><b>Persistência e histerese</b>, por emissor: NORMAL → (condição verdadeira há T) → DISPARADA →
/// (normaliza verdadeira, ou a condição falsa se não houver normaliza) → NORMAL.</item>
/// <item><b>Contagem e agregado</b>, por emissor, em janela deslizante: dispara ao passar do limite e normaliza ao
/// voltar. Máximo e mínimo usam deques monotônicos (O(1) amortizado por amostra).</item>
/// <item><b>Ausência e sequência</b>, por valor do campo de correlação: o pacote A abre um prazo; o B com o mesmo
/// valor o fecha. Os prazos ficam numa fila de prioridade; a thread acorda no mais próximo para detectar a
/// ausência mesmo sem nenhum pacote chegando.</item>
/// </list>
/// </summary>
public sealed class AvaliadorTemporal
{
    /// <summary>Limite de amostras por emissor numa janela (99/2 a cada 1 ms em 60 s) e de prazos pendentes.</summary>
    public const int MaximoAmostras = 60_000;

    public const int MaximoPendentes = 10_000;

    private readonly ExpressaoValidada _expressao;
    private readonly RegraTemporal _regra;
    private readonly long _janelaTicks;
    private readonly double _ticksPorMs;
    private readonly Dictionary<string, EstadoEmissor> _emissores = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Pendente> _pendentes = new(StringComparer.Ordinal);
    private readonly PriorityQueue<string, long> _prazos = new();

    public AvaliadorTemporal(ExpressaoValidada expressao, long ticksPorSegundo)
    {
        _expressao = expressao;
        _regra = expressao.Temporal ?? throw new ArgumentException("A expressão não tem parte temporal.", nameof(expressao));
        _ticksPorMs = ticksPorSegundo / 1000.0;
        _janelaTicks = (long)(_regra.JanelaMs * _ticksPorMs);
    }

    /// <summary>Emissores com episódio aberto agora (DISPARADA).</summary>
    public int Disparadas { get; private set; }

    /// <summary>Prazos abertos nas formas apos (pacote A esperando o B).</summary>
    public int Pendentes => _pendentes.Count;

    /// <summary>Pacotes A ignorados porque já havia <see cref="MaximoPendentes"/> prazos abertos.</summary>
    public long PendentesDescartados { get; private set; }

    /// <summary>Próximo prazo (ticks), para a thread acordar a tempo; null se não há prazo aberto.</summary>
    public long? ProximoPrazo => _prazos.TryPeek(out _, out var prazo) ? prazo : null;

    /// <summary>Avalia um pacote que chegou em <paramref name="agora"/> e acrescenta as transições em <paramref name="saida"/>.</summary>
    public void Processa(Pacote pacote, long agora, List<Transicao> saida, out bool anomalia)
    {
        anomalia = false;
        switch (_regra.Forma)
        {
            case FormaTemporal.Persistencia:
                Persistencia(pacote, agora, saida, out anomalia);
                break;
            case FormaTemporal.Contagem:
                Contagem(pacote, agora, saida, out anomalia);
                break;
            case FormaTemporal.Agregado:
                Agregado(pacote, agora, saida);
                break;
            default:
                Apos(pacote, agora, saida, out anomalia);
                break;
        }
    }

    /// <summary>Fecha os prazos vencidos até <paramref name="agora"/> (ausência: dispara; sequência: só descarta).</summary>
    public void Expira(long agora, List<Transicao> saida)
    {
        while (_prazos.TryPeek(out var chave, out var prazo) && prazo <= agora)
        {
            _prazos.Dequeue();
            if (!_pendentes.TryGetValue(chave, out var p) || p.Prazo != prazo)
            {
                continue; // já respondido (ou reaberto com outro prazo)
            }

            _pendentes.Remove(chave);
            // FSM Regra temporal: AGUARDANDO_B → DISPARADA (ausência: prazo venceu sem B) | descartado (sequência)
            if (_regra.Forma == FormaTemporal.Ausencia)
            {
                saida.Add(new Transicao(TipoTransicao.Disparo, p.Pacote, chave, 0));
            }
        }
    }

    // ------------------------------------------------------------------ persistência e histerese

    private void Persistencia(Pacote pacote, long agora, List<Transicao> saida, out bool anomalia)
    {
        var verdadeira = ExpressaoValidada.AvaliaTermos(_expressao.Termos, pacote, out anomalia);
        var e = Estado(pacote.ChaveEmissor);
        if (!e.Disparada)
        {
            if (!verdadeira)
            {
                // FSM Regra temporal: PENDENTE → NORMAL (cond voltou a falso antes de T: não dispara)
                e.InicioVerdadeira = null;
                return;
            }

            // FSM Regra temporal: NORMAL → PENDENTE (cond ficou verdadeira; começa a contar o "por T")
            e.InicioVerdadeira ??= agora;
            // FSM Regra temporal: PENDENTE → DISPARADA (verdadeira por T inteiro: 104/1 + evento)
            if (agora - e.InicioVerdadeira.Value >= _janelaTicks)
            {
                Dispara(e, pacote, agora, saida);
            }

            return;
        }

        var normaliza = _regra.Normaliza is { } n
            ? ExpressaoValidada.AvaliaTermos(n, pacote, out _)
            : !verdadeira;
        // FSM Regra temporal: DISPARADA → NORMAL (condição de normalização / histerese atendida)
        if (normaliza)
        {
            Normaliza(e, pacote, agora, saida);
        }
    }

    // ------------------------------------------------------------------ contagem e agregado em janela

    private void Contagem(Pacote pacote, long agora, List<Transicao> saida, out bool anomalia)
    {
        var e = Estado(pacote.ChaveEmissor);
        if (ExpressaoValidada.AvaliaTermos(_expressao.Termos, pacote, out anomalia))
        {
            e.Janela.Adiciona(agora, 1);
        }

        e.Janela.RemoveAntesDe(agora - _janelaTicks);
        var atende = ExpressaoValidada.ComparaNumeros(e.Janela.Quantidade, _regra.OperadorLimite, _regra.Limite);
        Borda(e, atende, pacote, agora, saida);
    }

    private void Agregado(Pacote pacote, long agora, List<Transicao> saida)
    {
        if (!pacote.TryObtem(_regra.CampoAgregado!, out var valor) || valor.Tipo != TipoValor.Numero)
        {
            return; // campo opcional ausente: o pacote não entra na janela
        }

        var e = Estado(pacote.ChaveEmissor);
        e.Janela.Adiciona(agora, valor.Numero);
        e.Janela.RemoveAntesDe(agora - _janelaTicks);
        var agregado = _regra.Funcao switch
        {
            FuncaoAgregado.Media => e.Janela.Media,
            FuncaoAgregado.Max => e.Janela.Maximo,
            _ => e.Janela.Minimo,
        };
        Borda(e, ExpressaoValidada.ComparaNumeros(agregado, _regra.OperadorLimite, _regra.Limite), pacote, agora, saida);
    }

    private void Borda(EstadoEmissor e, bool atende, Pacote pacote, long agora, List<Transicao> saida)
    {
        // FSM Regra temporal (contagem/agregado): NORMAL → DISPARADA ao atender; DISPARADA → NORMAL ao deixar de atender
        if (atende && !e.Disparada)
        {
            Dispara(e, pacote, agora, saida);
        }
        else if (!atende && e.Disparada)
        {
            Normaliza(e, pacote, agora, saida);
        }
    }

    // ------------------------------------------------------------------ ausência e sequência

    private void Apos(Pacote pacote, long agora, List<Transicao> saida, out bool anomalia)
    {
        anomalia = false;
        if (!pacote.TryObtem(_regra.CampoCorrelacao!, out var valor))
        {
            return;
        }

        var chave = valor.Tipo == TipoValor.Numero
            ? valor.Numero.ToString("R", CultureInfo.InvariantCulture)
            : valor.Texto ?? "";
        if (pacote.Tipo == _regra.TipoA)
        {
            if (!ExpressaoValidada.AvaliaTermos(_expressao.Termos, pacote, out anomalia) || _pendentes.ContainsKey(chave))
            {
                return; // filtro onde falso, ou reenvio do mesmo A: o prazo é o do primeiro
            }

            if (_pendentes.Count >= MaximoPendentes)
            {
                PendentesDescartados++;
                return;
            }

            // FSM Regra temporal (ausência/sequência): AGUARDANDO_B (chegou A; prazo T aberto)
            var prazo = agora + _janelaTicks;
            _pendentes[chave] = new Pendente(pacote, prazo);
            _prazos.Enqueue(chave, prazo);
            return;
        }

        // FSM Regra temporal: AGUARDANDO_B → DISPARADA (sequência: B chegou no prazo) | encerrado (ausência)
        if (pacote.Tipo == _regra.TipoB && _pendentes.Remove(chave, out var p)
            && _regra.Forma == FormaTemporal.Sequencia && agora <= p.Prazo)
        {
            saida.Add(new Transicao(TipoTransicao.Disparo, pacote, chave, (agora - (p.Prazo - _janelaTicks)) / _ticksPorMs));
        }
    }

    // ------------------------------------------------------------------ apoio

    private EstadoEmissor Estado(string chave)
    {
        if (!_emissores.TryGetValue(chave, out var e))
        {
            e = new EstadoEmissor();
            _emissores[chave] = e;
        }

        return e;
    }

    private void Dispara(EstadoEmissor e, Pacote pacote, long agora, List<Transicao> saida)
    {
        e.Disparada = true;
        e.DisparadaDesde = agora;
        Disparadas++;
        saida.Add(new Transicao(TipoTransicao.Disparo, pacote, pacote.ChaveEmissor, 0));
    }

    private void Normaliza(EstadoEmissor e, Pacote pacote, long agora, List<Transicao> saida)
    {
        e.Disparada = false;
        e.InicioVerdadeira = null;
        Disparadas--;
        saida.Add(new Transicao(TipoTransicao.Normalizacao, pacote, pacote.ChaveEmissor, (agora - e.DisparadaDesde) / _ticksPorMs));
    }

    private sealed class EstadoEmissor
    {
        public bool Disparada;
        public long DisparadaDesde;
        public long? InicioVerdadeira;
        public readonly JanelaDeslizante Janela = new(MaximoAmostras);
    }

    private readonly record struct Pendente(Pacote Pacote, long Prazo);
}

/// <summary>
/// Janela deslizante de amostras (instante, valor): quantidade e soma em O(1) e máximo/mínimo por deques
/// monotônicos (cada amostra entra e sai uma vez de cada deque: O(1) amortizado).
/// </summary>
public sealed class JanelaDeslizante(int capacidade)
{
    private readonly LinkedList<(long Id, long T, double V)> _amostras = new();
    private readonly LinkedList<(long Id, long T, double V)> _maximos = new(); // valores decrescentes
    private readonly LinkedList<(long Id, long T, double V)> _minimos = new(); // valores crescentes
    private double _soma;
    private long _proximoId;

    public int Quantidade => _amostras.Count;

    public double Media => _amostras.Count == 0 ? 0 : _soma / _amostras.Count;

    public double Maximo => _maximos.First?.Value.V ?? 0;

    public double Minimo => _minimos.First?.Value.V ?? 0;

    public void Adiciona(long t, double v)
    {
        if (_amostras.Count >= capacidade)
        {
            RemovePrimeira();
        }

        var amostra = (_proximoId++, t, v);
        _amostras.AddLast(amostra);
        _soma += v;
        while (_maximos.Last is { } m && m.Value.V <= v)
        {
            _maximos.RemoveLast();
        }

        _maximos.AddLast(amostra);
        while (_minimos.Last is { } m && m.Value.V >= v)
        {
            _minimos.RemoveLast();
        }

        _minimos.AddLast(amostra);
    }

    /// <summary>Tira as amostras com instante anterior a <paramref name="limite"/>.</summary>
    public void RemoveAntesDe(long limite)
    {
        while (_amostras.First is { } a && a.Value.T < limite)
        {
            RemovePrimeira();
        }
    }

    private void RemovePrimeira()
    {
        var (id, _, v) = _amostras.First!.Value;
        _amostras.RemoveFirst();
        _soma -= v;
        if (_amostras.Count == 0)
        {
            _soma = 0; // evita resíduo de ponto flutuante
        }

        if (_maximos.First is { } max && max.Value.Id == id)
        {
            _maximos.RemoveFirst();
        }

        if (_minimos.First is { } min && min.Value.Id == id)
        {
            _minimos.RemoveFirst();
        }
    }
}
