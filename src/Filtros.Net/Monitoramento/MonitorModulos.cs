using System.Diagnostics;
using System.Globalization;
using Filtros.Core.Condicoes;
using Filtros.Core.Pacotes;
using Filtros.Net.Condicoes;
using Filtros.Net.Recepcao;

namespace Filtros.Net.Monitoramento;

/// <summary>Última medição de uma MU (aba do Módulo 1).</summary>
public sealed record MedicaoMU(
    string IdMU, string Tipo, double? Ia, double? Ib, double? Ic, double? Va, double? Freq, string Modo,
    DateTimeOffset Quando, long Pacotes, long Eventos99_2);

/// <summary>Ponto do gráfico: segundos em relação ao instante da cópia (negativo = passado).</summary>
public readonly record struct PontoCorrente(double Segundos, double Ia, double Ib, double Ic);

/// <summary>Evento de proteção do Módulo 2 (101/1 abre, 101/2 encerra).</summary>
public sealed record EventoProtecao(
    string IdEvento, string IdMU, string Funcao, double? CorrenteA, double? PickupA, DateTimeOffset Inicio, DateTimeOffset? Fim);

/// <summary>Estado de uma chave do Módulo 6 e o último comando que ela recebeu.</summary>
public sealed record EstadoChave(
    int IdChave, string IdMU, string Estado, string Modo, DateTimeOffset Atualizado,
    string? UltimoComando, string? Acao, string? OrigemComando, string? Resultado, double? RespostaMs);

/// <summary>Comando de chave (102/10), do Módulo 2 ou do operador no Módulo 3, e a resposta (102/11).</summary>
public sealed record ComandoChave(
    string IdComando, string Modulo, int IdChave, string Acao, string Origem, DateTimeOffset Quando, string? Resultado, double? RespostaMs);

/// <summary>Pacote no monitor (o resumo dos campos é montado só na cópia, na thread da interface).</summary>
public sealed record PacoteMonitorado(DateTimeOffset Quando, Pacote Pacote)
{
    public string Resumo => string.Join("  ", Pacote.Campos
        .Where(kv => !CatalogoCampos.CamposCabecalho.Contains(kv.Key))
        .Select(kv => $"{kv.Key}={kv.Value}"));
}

/// <summary>
/// Evento de regra na tela, com o reconhecimento do operador (ISA-18.2: alarme novo fica destacado até ser
/// reconhecido). Só pedem reconhecimento os disparos que funcionam como alarme: os de regras temporais (um por
/// episódio) e os de regras P1. Os disparos de regras simples P2/P3 (um a cada 104/1, que pode ser frequente)
/// são informativos. O reconhecimento é só da tela do M4: não vai ao Módulo 3 nem afeta contagem e avisos.
/// </summary>
public sealed record EventoMonitorado(long Id, EventoRegra Evento, DateTimeOffset? ReconhecidoEm)
{
    /// <summary>Disparo que pede reconhecimento (regra temporal ou P1, não silenciada).</summary>
    public bool ExigeReconhecimento =>
        Evento.Tipo == TipoTransicao.Disparo && !Evento.Silenciada && (Evento.Temporal || Evento.Prioridade == 1);

    public bool PendenteDeReconhecimento => ExigeReconhecimento && ReconhecidoEm is null;
}

/// <summary>Cópia de tudo o que o monitor guarda, para a interface.</summary>
public sealed record InstantaneoMonitor(
    IReadOnlyList<MedicaoMU> Medicoes,
    IReadOnlyDictionary<string, IReadOnlyList<PontoCorrente>> Series,
    IReadOnlyList<EventoProtecao> Protecao,
    IReadOnlyList<EstadoChave> Chaves,
    IReadOnlyList<ComandoChave> Comandos,
    IReadOnlyList<PacoteMonitorado> Pacotes,
    IReadOnlyList<EventoMonitorado> EventosRegras,
    long PacotesVistos);

/// <summary>
/// Visão por módulo do que chega na 5400 (adicional A13): última medição e série de corrente de cada MU, eventos de
/// proteção, estado das chaves com o tempo de resposta dos comandos, comandos do operador, os últimos pacotes e os
/// disparos/normalizações das regras.
/// <para>
/// Fica entre a recepção e as condições (<see cref="IDestinoPacotes"/>): as threads receptoras atualizam estruturas
/// pequenas e limitadas sob um lock curto e repassam o pacote; a interface lê uma cópia a cada 500 ms. O gráfico
/// guarda no máximo um ponto a cada 20 ms por MU, nos últimos 10 s.
/// </para>
/// </summary>
public sealed class MonitorModulos : IDestinoPacotes
{
    public const int MaximoPacotes = 400;
    public const int MaximoEventos = 300;
    public const double JanelaGraficoSegundos = 10;

    private static readonly long IntervaloPontoTicks = Stopwatch.Frequency / 50; // 20 ms
    private readonly IDestinoPacotes _proximo;
    private readonly object _lock = new();
    private readonly Dictionary<string, MedicaoMU> _medicoes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Queue<(long Ticks, double Ia, double Ib, double Ic)>> _series = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> _ultimoPonto = new(StringComparer.Ordinal);
    private readonly Dictionary<string, EventoProtecao> _protecao = new(StringComparer.Ordinal);
    private readonly Queue<string> _ordemProtecao = new();
    private readonly Dictionary<int, EstadoChave> _chaves = [];
    private readonly Dictionary<string, (ComandoChave Comando, long Ticks)> _comandos = new(StringComparer.Ordinal);
    private readonly Queue<string> _ordemComandos = new();
    private readonly Queue<PacoteMonitorado> _pacotes = new();
    private readonly LinkedList<EventoMonitorado> _eventosRegras = new();
    private long _proximoIdEvento;
    private long _vistos;

    public MonitorModulos(IDestinoPacotes proximo)
    {
        _proximo = proximo;
    }

    /// <summary>Registrador de perturbações que também recebe cada pacote (opcional).</summary>
    public RegistradorPerturbacoes? Registrador { get; init; }

    /// <summary>Chamado pelas threads receptoras (TR Evento 1, passo i): registra e repassa às condições.</summary>
    public void Publica(Pacote pacote, long chegadaTicks)
    {
        Registra(pacote, chegadaTicks);
        Registrador?.Registra(pacote, chegadaTicks);
        _proximo.Publica(pacote, chegadaTicks);
    }

    /// <summary>Chamado pelas threads de condição a cada disparo ou normalização.</summary>
    public void RegistraEvento(EventoRegra e)
    {
        lock (_lock)
        {
            _eventosRegras.AddLast(new EventoMonitorado(++_proximoIdEvento, e, null));
            while (_eventosRegras.Count > MaximoEventos)
            {
                _eventosRegras.RemoveFirst();
            }
        }
    }

    /// <summary>Reconhece um disparo (id do evento) ou todos os pendentes (null); devolve quantos reconheceu.</summary>
    public int Reconhece(long? id = null) => Reconhece(e => id is null || e.Id == id);

    /// <summary>
    /// Reconhece todos os disparos pendentes da mesma regra do evento indicado; devolve quantos reconheceu e o id
    /// da regra (0 se o evento não existe mais na lista).
    /// </summary>
    public (int Quantidade, int IdCondicao) ReconheceRegraDoEvento(long idEvento)
    {
        int idCondicao;
        lock (_lock)
        {
            idCondicao = _eventosRegras.FirstOrDefault(e => e.Id == idEvento)?.Evento.IdCondicao ?? 0;
        }

        return idCondicao == 0 ? (0, 0) : (Reconhece(e => e.Evento.IdCondicao == idCondicao), idCondicao);
    }

    private int Reconhece(Func<EventoMonitorado, bool> filtro)
    {
        var agora = DateTimeOffset.Now;
        var n = 0;
        lock (_lock)
        {
            for (var no = _eventosRegras.First; no is not null; no = no.Next)
            {
                if (filtro(no.Value) && no.Value.PendenteDeReconhecimento)
                {
                    no.Value = no.Value with { ReconhecidoEm = agora };
                    n++;
                }
            }
        }

        return n;
    }

    public InstantaneoMonitor Instantaneo()
    {
        var agora = Stopwatch.GetTimestamp();
        lock (_lock)
        {
            var series = _series.ToDictionary(
                kv => kv.Key,
                kv => (IReadOnlyList<PontoCorrente>)kv.Value
                    .Select(p => new PontoCorrente((p.Ticks - agora) / (double)Stopwatch.Frequency, p.Ia, p.Ib, p.Ic))
                    .Where(p => p.Segundos >= -JanelaGraficoSegundos)
                    .ToArray(),
                StringComparer.Ordinal);
            return new InstantaneoMonitor(
                _medicoes.Values.OrderBy(m => Ordem(m.IdMU)).ToArray(),
                series,
                _protecao.Values.OrderByDescending(e => e.Inicio).ToArray(),
                _chaves.Values.OrderBy(c => c.IdChave).ToArray(),
                _comandos.Values.Select(c => c.Comando).OrderByDescending(c => c.Quando).ToArray(),
                _pacotes.Reverse().ToArray(),
                _eventosRegras.Reverse().ToArray(),
                _vistos);
        }
    }

    private void Registra(Pacote p, long chegada)
    {
        var quando = DateTimeOffset.Now;
        lock (_lock)
        {
            _vistos++;
            _pacotes.Enqueue(new PacoteMonitorado(quando, p));
            if (_pacotes.Count > MaximoPacotes)
            {
                _pacotes.Dequeue();
            }

            switch (p.Tipo)
            {
                case "99/1" or "99/2":
                    Medicao(p, chegada, quando);
                    break;
                case "101/1":
                    Lembra(_protecao, _ordemProtecao, Texto(p, "idEvento"), new EventoProtecao(
                        Texto(p, "idEvento"), p.ChaveIED, Texto(p, "funcao"), Numero(p, "correnteA"), Numero(p, "pickupA"), quando, null));
                    break;
                case "101/2":
                    if (_protecao.TryGetValue(Texto(p, "idEvento"), out var aberto))
                    {
                        _protecao[aberto.IdEvento] = aberto with { Fim = quando };
                    }

                    break;
                case "102/1":
                    var id = (int)(Numero(p, "idChave") ?? p.IdOrigem);
                    var anterior = _chaves.GetValueOrDefault(id);
                    _chaves[id] = new EstadoChave(id, p.ChaveIED, Texto(p, "estado"), Texto(p, "modo"), quando,
                        anterior?.UltimoComando, anterior?.Acao, anterior?.OrigemComando, anterior?.Resultado, anterior?.RespostaMs);
                    break;
                case "102/10":
                    Comando(p, chegada, quando);
                    break;
                case "102/11":
                    Resposta(p, chegada, quando);
                    break;
            }
        }
    }

    private void Medicao(Pacote p, long chegada, DateTimeOffset quando)
    {
        var mu = p.ChaveIED;
        var anterior = _medicoes.GetValueOrDefault(mu);
        var ia = Numero(p, "ia");
        var ib = Numero(p, "ib");
        var ic = Numero(p, "ic");
        _medicoes[mu] = new MedicaoMU(mu, p.Tipo, ia, ib, ic, Numero(p, "va"), Numero(p, "freq"), Texto(p, "modo"), quando,
            (anterior?.Pacotes ?? 0) + 1, (anterior?.Eventos99_2 ?? 0) + (p.Tipo == "99/2" ? 1 : 0));

        if (!_series.TryGetValue(mu, out var serie))
        {
            serie = new Queue<(long, double, double, double)>();
            _series[mu] = serie;
        }

        if (_ultimoPonto.TryGetValue(mu, out var ultimo) && chegada - ultimo < IntervaloPontoTicks)
        {
            return;
        }

        _ultimoPonto[mu] = chegada;
        serie.Enqueue((chegada, ia ?? 0, ib ?? 0, ic ?? 0));
        var limite = chegada - (long)(JanelaGraficoSegundos * Stopwatch.Frequency);
        while (serie.Count > 0 && serie.Peek().Ticks < limite)
        {
            serie.Dequeue();
        }
    }

    private void Comando(Pacote p, long chegada, DateTimeOffset quando)
    {
        var id = p.IdComando ?? "";
        if (_comandos.ContainsKey(id))
        {
            return; // reenvio do mesmo idComando: o tempo de resposta conta do primeiro
        }

        var idChave = (int)(Numero(p, "idChave") ?? 0);
        var c = new ComandoChave(id, p.Modulo, idChave, Texto(p, "acao"), Texto(p, "origemComando"), quando, null, null);
        Lembra(_comandos, _ordemComandos, id, (c, chegada));
        if (_chaves.TryGetValue(idChave, out var chave))
        {
            _chaves[idChave] = chave with { UltimoComando = id, Acao = c.Acao, OrigemComando = c.Origem, Resultado = "aguardando", RespostaMs = null };
        }
    }

    private void Resposta(Pacote p, long chegada, DateTimeOffset quando)
    {
        var id = p.IdComando ?? "";
        var resultado = Texto(p, "resultado");
        double? resposta = null;
        if (_comandos.TryGetValue(id, out var c) && c.Comando.Resultado is null)
        {
            resposta = (chegada - c.Ticks) * 1000.0 / Stopwatch.Frequency;
            _comandos[id] = (c.Comando with { Resultado = resultado, RespostaMs = resposta }, c.Ticks);
        }

        var idChave = (int)(Numero(p, "idChave") ?? p.IdOrigem);
        var anterior = _chaves.GetValueOrDefault(idChave);
        _chaves[idChave] = new EstadoChave(idChave, anterior?.IdMU ?? p.ChaveIED, Texto(p, "estado"), Texto(p, "modo"), quando,
            id, c.Comando?.Acao ?? anterior?.Acao, c.Comando?.Origem ?? anterior?.OrigemComando, resultado, resposta ?? anterior?.RespostaMs);
    }

    private static void Lembra<TValor>(Dictionary<string, TValor> mapa, Queue<string> ordem, string chave, TValor valor)
    {
        if (!mapa.ContainsKey(chave))
        {
            ordem.Enqueue(chave);
            while (ordem.Count > MaximoEventos)
            {
                mapa.Remove(ordem.Dequeue());
            }
        }

        mapa[chave] = valor;
    }

    private static double? Numero(Pacote p, string campo) =>
        p.TryObtem(campo, out var v) && v.Tipo == TipoValor.Numero ? v.Numero : null;

    private static string Texto(Pacote p, string campo) =>
        p.TryObtem(campo, out var v) && v.Tipo == TipoValor.Texto ? v.Texto ?? "" : "";

    private static int Ordem(string mu) => int.TryParse(mu, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : int.MaxValue;
}
