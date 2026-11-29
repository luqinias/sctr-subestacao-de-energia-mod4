namespace Filtros.Core.Estatistica;

/// <summary>
/// Contadores locais do módulo (TR-04 v1.2, Tabela 3.4.5.1), atualizados por várias threads.
/// <list type="bullet">
/// <item>Escalares independentes: <see cref="Interlocked"/>.</item>
/// <item>Recebidos (total, por tipo, por origem): total com Interlocked e mapas com lock curto.</item>
/// <item>Ocorrências (total, por condição, por IED, por condição e IED, suprimidas): atualizadas juntas sob um
/// lock curto, para que a cópia mantenha a invariante "soma por IED = total" exigida pelo 104/2 e pelo T12.</item>
/// </list>
/// As leituras (interface a cada 500 ms e 104/2) usam <see cref="Instantaneo"/>, que devolve cópias.
/// </summary>
public sealed class Contadores
{
    private readonly object _lockRecebidos = new();
    private readonly object _lockOcorrencias = new();

    private readonly Dictionary<string, long> _recebidosPorTipo = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> _recebidosPorOrigem = new(StringComparer.Ordinal);
    private readonly Dictionary<int, long> _ocorrenciasPorCondicao = [];
    private readonly Dictionary<string, long> _ocorrenciasPorIED = new(StringComparer.Ordinal);
    private readonly Dictionary<(int, string), long> _ocorrenciasPorCondicaoIED = [];
    private readonly Dictionary<int, long> _suprimidosPorCondicao = [];
    private readonly Dictionary<string, long> _recebidosPorIED = new(StringComparer.Ordinal);

    private long _recebidosTotal;
    private long _descartadosInvalidos;
    private long _ignoradosTipoDesconhecido;
    private long _duplicados;
    private long _avisosVersao;
    private long _anomaliasTipoCampo;
    private long _ocorrenciasTotal;
    private long _enviados104;
    private long _suprimidos104;
    private long _enviados104_2;
    private long _relatoriosDescartados;
    private long _descartadosFilaCondicao;
    private long _descartadosFilaSaida;
    private long _enviadosHeartbeat;

    // ------------------------------------------------------------ recepção (threads receptoras)

    /// <summary>Pacote válido, não repetido (TR Evento 1, passo g).</summary>
    public void RegistraRecebido(string tipo, string chaveEmissor, string chaveIED)
    {
        Interlocked.Increment(ref _recebidosTotal);
        lock (_lockRecebidos)
        {
            Soma(_recebidosPorTipo, tipo);
            Soma(_recebidosPorOrigem, chaveEmissor);
            Soma(_recebidosPorIED, chaveIED);
        }
    }

    public void RegistraDescartadoInvalido() => Interlocked.Increment(ref _descartadosInvalidos);

    public void RegistraIgnoradoTipoDesconhecido() => Interlocked.Increment(ref _ignoradosTipoDesconhecido);

    public void RegistraDuplicado() => Interlocked.Increment(ref _duplicados);

    public void RegistraAvisoVersao() => Interlocked.Increment(ref _avisosVersao);

    public void RegistraDescartadoFilaCondicao() => Interlocked.Increment(ref _descartadosFilaCondicao);

    // ------------------------------------------------------------ avaliação (threads de condição)

    public void RegistraAnomaliaTipoCampo() => Interlocked.Increment(ref _anomaliasTipoCampo);

    /// <summary>Condição atendida (TR Evento 2, passo d). <paramref name="suprimida"/>: não gerou 104/1 (antirrajada).</summary>
    public void RegistraOcorrencia(int idCondicao, string chaveIED, bool suprimida)
    {
        lock (_lockOcorrencias)
        {
            _ocorrenciasTotal++;
            Soma(_ocorrenciasPorCondicao, idCondicao);
            Soma(_ocorrenciasPorIED, chaveIED);
            Soma(_ocorrenciasPorCondicaoIED, (idCondicao, chaveIED));
            if (suprimida)
            {
                _suprimidos104++;
                Soma(_suprimidosPorCondicao, idCondicao);
            }
        }
    }

    public void RegistraDescartadoFilaSaida() => Interlocked.Increment(ref _descartadosFilaSaida);

    // ------------------------------------------------------------ saída (thread Emissor M3)

    public void RegistraEnviado104() => Interlocked.Increment(ref _enviados104);

    public void RegistraEnviado104_2() => Interlocked.Increment(ref _enviados104_2);

    public void RegistraRelatorioDescartado() => Interlocked.Increment(ref _relatoriosDescartados);

    public void RegistraEnviadoHeartbeat() => Interlocked.Increment(ref _enviadosHeartbeat);

    // ------------------------------------------------------------ leitura

    /// <summary>Cópia consistente para a interface e para o 104/2 (TR Eventos 6 e 7).</summary>
    public InstantaneoContadores Instantaneo()
    {
        Dictionary<string, long> porTipo, porOrigem, recebidosPorIED;
        lock (_lockRecebidos)
        {
            porTipo = new(_recebidosPorTipo, StringComparer.Ordinal);
            porOrigem = new(_recebidosPorOrigem, StringComparer.Ordinal);
            recebidosPorIED = new(_recebidosPorIED, StringComparer.Ordinal);
        }

        long ocorrencias, suprimidos;
        Dictionary<int, long> porCondicao, suprimidosPorCondicao;
        Dictionary<string, long> porIED;
        Dictionary<(int, string), long> porCondicaoIED;
        lock (_lockOcorrencias)
        {
            ocorrencias = _ocorrenciasTotal;
            suprimidos = _suprimidos104;
            porCondicao = new(_ocorrenciasPorCondicao);
            porIED = new(_ocorrenciasPorIED, StringComparer.Ordinal);
            porCondicaoIED = new(_ocorrenciasPorCondicaoIED);
            suprimidosPorCondicao = new(_suprimidosPorCondicao);
        }

        return new InstantaneoContadores
        {
            RecebidosTotal = Interlocked.Read(ref _recebidosTotal),
            DescartadosInvalidos = Interlocked.Read(ref _descartadosInvalidos),
            IgnoradosTipoDesconhecido = Interlocked.Read(ref _ignoradosTipoDesconhecido),
            Duplicados = Interlocked.Read(ref _duplicados),
            AvisosVersao = Interlocked.Read(ref _avisosVersao),
            AnomaliasTipoCampo = Interlocked.Read(ref _anomaliasTipoCampo),
            OcorrenciasTotal = ocorrencias,
            Suprimidos104 = suprimidos,
            Enviados104 = Interlocked.Read(ref _enviados104),
            Enviados104_2 = Interlocked.Read(ref _enviados104_2),
            RelatoriosDescartados = Interlocked.Read(ref _relatoriosDescartados),
            DescartadosFilaCondicao = Interlocked.Read(ref _descartadosFilaCondicao),
            DescartadosFilaSaida = Interlocked.Read(ref _descartadosFilaSaida),
            EnviadosHeartbeat = Interlocked.Read(ref _enviadosHeartbeat),
            RecebidosPorTipo = porTipo,
            RecebidosPorOrigem = porOrigem,
            RecebidosPorIED = recebidosPorIED,
            OcorrenciasPorCondicao = porCondicao,
            OcorrenciasPorIED = porIED,
            OcorrenciasPorCondicaoIED = porCondicaoIED,
            SuprimidosPorCondicao = suprimidosPorCondicao,
        };
    }

    private static void Soma<TChave>(Dictionary<TChave, long> mapa, TChave chave)
        where TChave : notnull
    {
        mapa[chave] = mapa.TryGetValue(chave, out var n) ? n + 1 : 1;
    }
}

/// <summary>Cópia dos contadores num instante; segura para ler em qualquer thread.</summary>
public sealed class InstantaneoContadores
{
    public long RecebidosTotal { get; init; }

    public long DescartadosInvalidos { get; init; }

    public long IgnoradosTipoDesconhecido { get; init; }

    public long Duplicados { get; init; }

    public long AvisosVersao { get; init; }

    public long AnomaliasTipoCampo { get; init; }

    public long OcorrenciasTotal { get; init; }

    public long Suprimidos104 { get; init; }

    public long Enviados104 { get; init; }

    public long Enviados104_2 { get; init; }

    public long RelatoriosDescartados { get; init; }

    public long DescartadosFilaCondicao { get; init; }

    public long DescartadosFilaSaida { get; init; }

    public long EnviadosHeartbeat { get; init; }

    public IReadOnlyDictionary<string, long> RecebidosPorTipo { get; init; } = new Dictionary<string, long>();

    public IReadOnlyDictionary<string, long> RecebidosPorOrigem { get; init; } = new Dictionary<string, long>();

    /// <summary>Pacotes recebidos por IED (painel ❺ do TR).</summary>
    public IReadOnlyDictionary<string, long> RecebidosPorIED { get; init; } = new Dictionary<string, long>();

    public IReadOnlyDictionary<int, long> OcorrenciasPorCondicao { get; init; } = new Dictionary<int, long>();

    public IReadOnlyDictionary<string, long> OcorrenciasPorIED { get; init; } = new Dictionary<string, long>();

    public IReadOnlyDictionary<(int IdCondicao, string ChaveIED), long> OcorrenciasPorCondicaoIED { get; init; } =
        new Dictionary<(int, string), long>();

    public IReadOnlyDictionary<int, long> SuprimidosPorCondicao { get; init; } = new Dictionary<int, long>();
}
