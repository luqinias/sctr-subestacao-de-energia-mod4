using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using Filtros.Core.Condicoes;
using Filtros.Core.Pacotes;
using Filtros.Core.Registro;
using Filtros.Net.Condicoes;

namespace Filtros.Net.Monitoramento;

/// <summary>Parâmetros do registrador de perturbações (adicional A16).</summary>
public sealed record ConfiguracaoRegistrador
{
    public required string Pasta { get; init; }

    public TimeSpan Antes { get; init; } = TimeSpan.FromSeconds(5);

    public TimeSpan Depois { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Intervalo mínimo entre duas gravações automáticas (evita encher o disco numa rajada).</summary>
    public TimeSpan IntervaloMinimo { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Limite de pacotes guardados no buffer "antes" (10 MUs a 1 ms em 5 s = 50 mil).</summary>
    public int MaximoPacotes { get; init; } = 100_000;
}

/// <summary>
/// Registrador de perturbações, no espírito do oscilógrafo dos relés de proteção (arquivos COMTRADE): o M4 guarda
/// sempre os pacotes dos últimos 5 s (buffer circular) e, quando uma regra de prioridade P1 dispara (ou o operador
/// pede), grava em NDJSON os 5 s antes e os 5 s depois do disparo. Cada linha é o pacote como chegou, mais o campo
/// <c>_t</c> (ms em relação ao disparo), que o próprio M4 ignora na recepção; assim o arquivo pode ser reproduzido
/// de volta com <c>tests/integracao/reproduz.py</c>. Listas (harmônicas, fases) são gravadas vazias.
/// <para>
/// As threads receptoras só acrescentam referências a pacotes (imutáveis) sob um lock curto; a gravação em disco é
/// feita por uma thread própria.
/// </para>
/// </summary>
public sealed class RegistradorPerturbacoes : IDisposable
{
    private static readonly JsonWriterOptions Opcoes = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private readonly ConfiguracaoRegistrador _config;
    private readonly RegistroLog _log;
    private readonly object _lock = new();
    private readonly Queue<(long Ticks, Pacote Pacote)> _recentes = new();
    private readonly long _antesTicks;
    private readonly long _depoisTicks;
    private readonly CancellationTokenSource _cancelamento = new();
    private Captura? _atual;
    private Captura? _pronta;
    private long? _ultimaAutomatica; // null: nenhuma gravação automática ainda
    private Thread? _thread;
    private int _gravacoes;
    private string? _ultimoArquivo;

    public RegistradorPerturbacoes(ConfiguracaoRegistrador config, RegistroLog log)
    {
        _config = config;
        _log = log;
        _antesTicks = (long)(config.Antes.TotalSeconds * Stopwatch.Frequency);
        _depoisTicks = (long)(config.Depois.TotalSeconds * Stopwatch.Frequency);
    }

    public int Gravacoes => Volatile.Read(ref _gravacoes);

    public string? UltimoArquivo => Volatile.Read(ref _ultimoArquivo);

    /// <summary>Gravando agora (entre o disparo e o fim da janela "depois")?</summary>
    public bool Gravando
    {
        get
        {
            lock (_lock)
            {
                return _atual is not null;
            }
        }
    }

    public string Pasta => _config.Pasta;

    public void Inicia()
    {
        _thread = new Thread(Laco) { IsBackground = true, Name = "Registrador de perturbações", Priority = ThreadPriority.BelowNormal };
        _thread.Start();
    }

    /// <summary>Threads receptoras: guarda o pacote no buffer (e na gravação em andamento).</summary>
    public void Registra(Pacote pacote, long chegadaTicks)
    {
        lock (_lock)
        {
            _recentes.Enqueue((chegadaTicks, pacote));
            while (_recentes.Count > _config.MaximoPacotes || (_recentes.Count > 0 && chegadaTicks - _recentes.Peek().Ticks > _antesTicks))
            {
                _recentes.Dequeue();
            }

            _atual?.Pacotes.Add((chegadaTicks, pacote));
        }
    }

    /// <summary>Threads de condição: um disparo de regra P1 abre uma gravação (respeitando o intervalo mínimo).</summary>
    public void AoEvento(EventoRegra e)
    {
        if (e.Tipo == TipoTransicao.Disparo && e.Prioridade == 1)
        {
            Abre($"cond{e.IdCondicao}", $"disparo da condição {e.IdCondicao} ({e.Descricao}) em {e.Origem}", automatica: true);
        }
    }

    /// <summary>Gravação pedida pelo operador (menu).</summary>
    public bool GravaAgora() => Abre("manual", "pedido do operador", automatica: false);

    public void Para()
    {
        lock (_lock)
        {
            if (_atual is not null)
            {
                _pronta = _atual; // grava o que já tem
                _atual = null;
            }
        }

        _cancelamento.Cancel();
        _thread?.Join(TimeSpan.FromSeconds(3));
        GravaPronta();
    }

    public void Dispose()
    {
        Para();
        _cancelamento.Dispose();
    }

    private bool Abre(string rotulo, string motivo, bool automatica)
    {
        var agora = Stopwatch.GetTimestamp();
        lock (_lock)
        {
            if (_atual is not null || _pronta is not null
                || (automatica && _ultimaAutomatica is { } ultima && agora - ultima < (long)(_config.IntervaloMinimo.TotalSeconds * Stopwatch.Frequency)))
            {
                return false;
            }

            if (automatica)
            {
                _ultimaAutomatica = agora;
            }

            _atual = new Captura(DateTimeOffset.Now, agora, agora + _depoisTicks, rotulo, motivo, [.. _recentes]);
        }

        _log.Info($"Registro de perturbação iniciado: {motivo} ({_config.Antes.TotalSeconds:0} s antes e {_config.Depois.TotalSeconds:0} s depois)");
        return true;
    }

    private void Laco()
    {
        var token = _cancelamento.Token;
        while (!token.WaitHandle.WaitOne(250))
        {
            lock (_lock)
            {
                if (_atual is not null && Stopwatch.GetTimestamp() >= _atual.FimTicks)
                {
                    _pronta = _atual;
                    _atual = null;
                }
            }

            GravaPronta();
        }
    }

    private void GravaPronta()
    {
        Captura? c;
        lock (_lock)
        {
            c = _pronta;
        }

        if (c is null)
        {
            return;
        }

        var arquivo = Path.Combine(_config.Pasta, string.Create(CultureInfo.InvariantCulture,
            $"modulo4_perturbacao_{c.Inicio:yyyy-MM-dd_HHmmss}_{c.Rotulo}.ndjson"));
        var gravou = false;
        try
        {
            Directory.CreateDirectory(_config.Pasta);
            using (var fluxo = new FileStream(arquivo, FileMode.Create, FileAccess.Write, FileShare.Read))
            {
                var buffer = new ArrayBufferWriter<byte>(1024);
                foreach (var (ticks, pacote) in c.Pacotes)
                {
                    buffer.ResetWrittenCount();
                    EscreveLinha(buffer, pacote, (ticks - c.DisparoTicks) * 1000.0 / Stopwatch.Frequency);
                    fluxo.Write(buffer.WrittenSpan);
                }
            }

            gravou = true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _log.Aviso($"Registro de perturbação não foi salvo: {e.Message}");
        }
        finally
        {
            lock (_lock)
            {
                _pronta = null; // libera a próxima gravação antes de anunciar esta
            }
        }

        if (gravou)
        {
            Volatile.Write(ref _ultimoArquivo, arquivo);
            Interlocked.Increment(ref _gravacoes);
            _log.Info($"Registro de perturbação salvo: {Path.GetFileName(arquivo)} ({c.Pacotes.Count:N0} pacotes; {c.Motivo})");
        }
    }

    /// <summary>O pacote como JSON plano (campos na ordem em que chegaram) mais o "_t" em ms relativo ao disparo.</summary>
    internal static void EscreveLinha(IBufferWriter<byte> destino, Pacote p, double tMs)
    {
        using (var w = new Utf8JsonWriter(destino, Opcoes))
        {
            w.WriteStartObject();
            foreach (var (nome, valor) in p.Campos)
            {
                switch (valor.Tipo)
                {
                    case TipoValor.Numero:
                        w.WriteNumber(nome, valor.Numero);
                        break;
                    case TipoValor.Texto:
                        w.WriteString(nome, valor.Texto);
                        break;
                    case TipoValor.Lista:
                        w.WriteStartArray(nome);
                        w.WriteEndArray();
                        break;
                    default:
                        w.WriteNull(nome);
                        break;
                }
            }

            w.WriteNumber("_t", Math.Round(tMs, 3));
            w.WriteEndObject();
        }

        destino.GetSpan(1)[0] = (byte)'\n';
        destino.Advance(1);
    }

    private sealed record Captura(
        DateTimeOffset Inicio, long DisparoTicks, long FimTicks, string Rotulo, string Motivo, List<(long Ticks, Pacote Pacote)> Pacotes);
}
