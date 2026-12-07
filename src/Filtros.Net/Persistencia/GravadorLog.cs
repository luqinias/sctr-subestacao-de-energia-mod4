using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using Filtros.Core.Concorrencia;
using Filtros.Core.Registro;

namespace Filtros.Net.Persistencia;

/// <summary>Parâmetros do log em disco (melhoria fora do enunciado, AJUSTES_TR_FINAL item 25).</summary>
public sealed record ConfiguracaoGravadorLog
{
    /// <summary>Pasta dos arquivos; criada se não existir.</summary>
    public required string Pasta { get; init; }

    /// <summary>Também grava em NDJSON, como saiu, tudo o que o módulo envia ao Módulo 3 (104/1, 104/2, 1/1).</summary>
    public bool RegistrarSaida { get; init; }

    public long TamanhoMaximoArquivoBytes { get; init; } = 10L * 1024 * 1024;

    public TimeSpan Retencao { get; init; } = TimeSpan.FromDays(14);

    /// <summary>Soma de todos os logs do módulo na pasta (de todas as execuções).</summary>
    public long TamanhoMaximoTotalBytes { get; init; } = 100L * 1024 * 1024;

    public TimeSpan IntervaloResumo { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>Linhas INFO/AVISO por segundo; o excesso é contado numa linha só. ERRO sempre é gravado.</summary>
    public int MaximoLinhasPorSegundo { get; init; } = 50;

    public int CapacidadeFila { get; init; } = 10_000;

    /// <summary>Linhas extras do cabeçalho (argumentos, portas, destino do Módulo 3…).</summary>
    public IReadOnlyList<string> Cabecalho { get; init; } = [];

    /// <summary>%LOCALAPPDATA%\Modulo4\logs.</summary>
    public static string PastaPadrao =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Modulo4", "logs");
}

/// <summary>
/// Grava o log do módulo em disco, numa thread própria: as threads de recepção, de condição e de saída só
/// publicam numa fila limitada (sem bloquear e sem tocar no disco), como no <see cref="RegistroLog"/> da interface.
/// <list type="bullet">
/// <item>um arquivo por execução, <c>modulo4_AAAA-MM-DD_HHmmss_pidN.log</c>, com cabeçalho (versão, data do
/// build, PID, executável, argumentos): duas execuções simultâneas ou um build antigo aparecem de imediato;</item>
/// <item>troca de parte a cada 10 MB e limpeza (14 dias, 100 MB no total) ao iniciar e a cada troca de parte;</item>
/// <item>mensagens iguais seguidas viram uma linha "(repetida N vezes)"; acima de 50 linhas/s, o excesso é
/// contado numa linha só;</item>
/// <item>resumo dos contadores a cada 60 s e no encerramento;</item>
/// <item>com <see cref="ConfiguracaoGravadorLog.RegistrarSaida"/>, cada linha enviada ao Módulo 3 vai para
/// <c>…_saida.ndjson</c>, byte a byte, para comparar com o que o Módulo 3 recebeu.</item>
/// </list>
/// Falha de disco desliga o gravador com um aviso no log da tela; o módulo segue funcionando.
/// </summary>
public sealed class GravadorLog : IDisposable
{
    private readonly ConfiguracaoGravadorLog _config;
    private readonly RegistroLog _log;
    private readonly Func<string>? _fonteResumo;
    private readonly FilaLimitada<Item> _fila;
    private readonly DateTime _inicio = DateTime.Now;
    private Thread? _thread;
    private ArquivoRotativo? _arquivoLog;
    private ArquivoRotativo? _arquivoSaida;
    private volatile bool _desligado;
    private long _suprimidas;

    // Estado da thread gravadora.
    private long _segundo = -1;
    private int _linhasNoSegundo;
    private int _suprimidasNoSegundo;
    private EntradaLog? _ultima;
    private int _repeticoes;

    public GravadorLog(ConfiguracaoGravadorLog config, RegistroLog log, Func<string>? fonteResumo = null)
    {
        _config = config;
        _log = log;
        _fonteResumo = fonteResumo;
        _fila = new FilaLimitada<Item>(config.CapacidadeFila);
        _log.Registrado += Enfileira; // desde já: o que for registrado antes de Inicia também vai para o arquivo
    }

    /// <summary>Arquivo de log atual (null antes de iniciar ou se o disco falhou).</summary>
    public string? CaminhoLog => _arquivoLog?.CaminhoAtual;

    /// <summary>Arquivo NDJSON da saída (null se desligado).</summary>
    public string? CaminhoSaida => _arquivoSaida?.CaminhoAtual;

    /// <summary>Itens perdidos porque a fila do gravador encheu (disco lento demais).</summary>
    public long PerdidasNaFila => _fila.Descartados;

    /// <summary>Linhas não gravadas pelo limite por segundo.</summary>
    public long Suprimidas => Interlocked.Read(ref _suprimidas);

    /// <summary>Chamado pela thread Emissor M3 a cada linha enviada (só com RegistrarSaida).</summary>
    public void RegistraEnviado(byte[] linha)
    {
        if (_config.RegistrarSaida && !_desligado)
        {
            _fila.Publica(new Item(null, linha));
        }
    }

    /// <summary>Cria a pasta, limpa os logs antigos, abre os arquivos, grava o cabeçalho e inicia a thread.</summary>
    public void Inicia()
    {
        if (_thread is not null)
        {
            throw new InvalidOperationException("O gravador de log já foi iniciado.");
        }

        var nome = string.Create(CultureInfo.InvariantCulture,
            $"{LimpezaLogs.Prefixo}{_inicio:yyyy-MM-dd_HHmmss}_pid{Environment.ProcessId}");
        try
        {
            Directory.CreateDirectory(_config.Pasta);
            _arquivoLog = new ArquivoRotativo(_config.Pasta, nome, ".log", _config.TamanhoMaximoArquivoBytes)
            {
                AoTrocarDeParte = (a, anterior) =>
                {
                    a.EscreveLinha($"(continuação de {Path.GetFileName(anterior)})");
                    Limpa();
                },
            };
            if (_config.RegistrarSaida)
            {
                _arquivoSaida = new ArquivoRotativo(_config.Pasta, nome + "_saida", ".ndjson", _config.TamanhoMaximoArquivoBytes)
                {
                    AoTrocarDeParte = (_, _) => Limpa(),
                };
            }

            var apagados = Limpa();
            foreach (var linha in Cabecalho(apagados))
            {
                _arquivoLog.EscreveLinha(linha);
            }

            _arquivoLog.Descarrega();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Desliga($"não foi possível gravar o log em {_config.Pasta}: {e.Message}");
            return;
        }

        _thread = new Thread(Laco) { IsBackground = true, Name = "Gravador de log", Priority = ThreadPriority.BelowNormal };
        _thread.Start();
        _log.Info($"Log gravado em {_arquivoLog.CaminhoAtual}" + (_arquivoSaida is null ? "" : $"; saída ao Módulo 3 em {Path.GetFileName(_arquivoSaida.CaminhoAtual)}"));
    }

    /// <summary>Grava o que falta, o resumo final, e fecha os arquivos.</summary>
    public bool Para(TimeSpan prazo)
    {
        _fila.CompletaAdicao();
        var ok = _thread?.Join(prazo) ?? true;
        if (ok)
        {
            FechaArquivos();
        }

        return ok;
    }

    public void Dispose()
    {
        _log.Registrado -= Enfileira;
        Para(TimeSpan.FromSeconds(3));
        _fila.Dispose();
    }

    private void Enfileira(EntradaLog entrada)
    {
        if (!_desligado)
        {
            _fila.Publica(new Item(entrada, null));
        }
    }

    // ------------------------------------------------------------------ thread gravadora

    private void Laco()
    {
        var proximoResumo = Stopwatch.GetTimestamp() + (long)(_config.IntervaloResumo.TotalSeconds * Stopwatch.Frequency);
        var proximoDescarrego = Stopwatch.GetTimestamp() + Stopwatch.Frequency;
        try
        {
            while (true)
            {
                var agora = Stopwatch.GetTimestamp();
                var espera = TimeSpan.FromSeconds(Math.Max(0, (Math.Min(proximoResumo, proximoDescarrego) - agora) / (double)Stopwatch.Frequency));
                if (_fila.TentaRetirar(out var item, espera))
                {
                    Processa(item);
                }
                else if (_fila.Completa && _fila.Quantidade == 0)
                {
                    break;
                }

                agora = Stopwatch.GetTimestamp();
                if (agora >= proximoResumo)
                {
                    EscreveResumo("Resumo");
                    proximoResumo = agora + (long)(_config.IntervaloResumo.TotalSeconds * Stopwatch.Frequency);
                }

                if (agora >= proximoDescarrego)
                {
                    FechaRepeticao();
                    Descarrega();
                    proximoDescarrego = agora + Stopwatch.Frequency; // no máximo 1 s sem ir ao disco
                }
            }

            FechaRepeticao();
            FechaSegundo();
            EscreveResumo("Resumo final");
            _arquivoLog?.EscreveLinha($"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  INFO   Log encerrado");
            Descarrega();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Desliga($"erro ao gravar o log: {e.Message}");
        }
    }

    private void Processa(Item item)
    {
        if (item.Linha is { } linha)
        {
            _arquivoSaida?.Escreve(linha);
            return;
        }

        var e = item.Entrada!.Value;
        if (_ultima is { } u && u.Nivel == e.Nivel && u.Mensagem == e.Mensagem)
        {
            _repeticoes++;
            return;
        }

        FechaRepeticao();
        var segundo = e.Instante.Ticks / TimeSpan.TicksPerSecond;
        if (segundo != _segundo)
        {
            FechaSegundo();
            _segundo = segundo;
        }

        if (e.Nivel != NivelLog.Erro && _linhasNoSegundo >= _config.MaximoLinhasPorSegundo)
        {
            _suprimidasNoSegundo++;
            Interlocked.Increment(ref _suprimidas);
            return;
        }

        _linhasNoSegundo++;
        _ultima = e;
        _arquivoLog!.EscreveLinha(Formata(e.Instante, e.Nivel, e.Mensagem));
        if (e.Nivel != NivelLog.Info)
        {
            Descarrega(); // aviso e erro vão ao disco na hora
        }
    }

    private void FechaRepeticao()
    {
        if (_repeticoes > 0)
        {
            _arquivoLog!.EscreveLinha(string.Create(CultureInfo.InvariantCulture, $"{new string(' ', 31)}(repetida mais {_repeticoes} vez(es))"));
        }

        _repeticoes = 0;
        _ultima = null;
    }

    private void FechaSegundo()
    {
        if (_suprimidasNoSegundo > 0)
        {
            var instante = new DateTime(_segundo * TimeSpan.TicksPerSecond);
            _arquivoLog!.EscreveLinha(Formata(instante, NivelLog.Aviso, string.Create(CultureInfo.InvariantCulture,
                $"{_suprimidasNoSegundo} linha(s) de log não gravada(s) neste segundo (limite de {_config.MaximoLinhasPorSegundo}/s); os contadores do resumo seguem exatos")));
        }

        _linhasNoSegundo = 0;
        _suprimidasNoSegundo = 0;
    }

    private void EscreveResumo(string titulo)
    {
        if (_fonteResumo is null || _arquivoLog is null)
        {
            return;
        }

        FechaRepeticao();
        var extra = PerdidasNaFila > 0 || Suprimidas > 0
            ? string.Create(CultureInfo.InvariantCulture, $"; log: {Suprimidas} suprimida(s), {PerdidasNaFila} perdida(s) na fila")
            : "";
        _arquivoLog.EscreveLinha(Formata(DateTime.Now, NivelLog.Info, $"{titulo}: {_fonteResumo()}{extra}"));
    }

    private void Descarrega()
    {
        _arquivoLog?.Descarrega();
        _arquivoSaida?.Descarrega();
    }

    // ------------------------------------------------------------------ apoio

    private int Limpa()
    {
        var emUso = new[] { _arquivoLog?.CaminhoAtual, _arquivoSaida?.CaminhoAtual }.OfType<string>().ToArray();
        return LimpezaLogs.Limpa(_config.Pasta, DateTime.UtcNow, _config.Retencao, _config.TamanhoMaximoTotalBytes, emUso);
    }

    private IEnumerable<string> Cabecalho(int apagados)
    {
        var montagem = Assembly.GetEntryAssembly() ?? typeof(GravadorLog).Assembly;
        var versao = montagem.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                     ?? montagem.GetName().Version?.ToString() ?? "?";
        var executavel = Environment.ProcessPath ?? montagem.Location;
        var build = File.Exists(montagem.Location)
            ? File.GetLastWriteTime(montagem.Location).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
            : "?";
        yield return "==== Módulo 4 – Filtragem de parâmetros e eventos em tempo real ====";
        yield return string.Create(CultureInfo.InvariantCulture,
            $"Início:      {_inicio:yyyy-MM-dd HH:mm:ss.fff} (UTC {_inicio.ToUniversalTime():HH:mm:ss.fff})");
        yield return $"Versão:      {versao} · build de {build}";
        yield return string.Create(CultureInfo.InvariantCulture, $"Processo:    PID {Environment.ProcessId} · {executavel}");
        foreach (var linha in _config.Cabecalho)
        {
            yield return linha;
        }

        yield return string.Create(CultureInfo.InvariantCulture,
            $"Logs:        {_config.Pasta} (partes de {_config.TamanhoMaximoArquivoBytes / (1024 * 1024)} MB, {_config.Retencao.TotalDays:0} dias, {_config.TamanhoMaximoTotalBytes / (1024 * 1024)} MB no total; {apagados} arquivo(s) antigo(s) apagado(s))");
        yield return new string('=', 68);
    }

    private static string Formata(DateTime instante, NivelLog nivel, string mensagem) =>
        string.Create(CultureInfo.InvariantCulture, $"{instante:yyyy-MM-dd HH:mm:ss.fff}  {nivel.ToString().ToUpperInvariant(),-5}  {mensagem}");

    private void Desliga(string motivo)
    {
        _desligado = true;
        _log.Registrado -= Enfileira;
        _log.Aviso($"Log em disco desligado: {motivo}");
        FechaArquivos();
    }

    private void FechaArquivos()
    {
        try
        {
            _arquivoLog?.Dispose();
            _arquivoSaida?.Dispose();
        }
        catch (IOException)
        {
            // disco já com problema: nada mais a fazer
        }
    }

    private readonly record struct Item(EntradaLog? Entrada, byte[]? Linha);
}
