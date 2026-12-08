using System.Collections.Concurrent;
using System.Diagnostics;
using Filtros.Core;

namespace Filtros.Net.Recepcao;

/// <summary>Estado de um emissor (TR-04 v1.2, Tabela 3.1.2 e Evento 5).</summary>
public enum EstadoEmissor
{
    Ativo,
    Atrasado,
    Perdido,
}

/// <summary>Resultado da verificação de seq e de idComando de um pacote (TR Evento 1, passo f).</summary>
public enum VerificacaoSeq
{
    Novo,
    Repetido,
}

/// <summary>
/// Instância que gera pacotes, identificada por (modulo, idOrigem) (TR Tabela 3.1.2). Guarda o último seq,
/// as lacunas, os idComando recentes e o aviso de versão. É escrito pela thread receptora da conexão que traz o
/// emissor; um lock curto e sem disputa protege o caso raro de o emissor reconectar por outra conexão antes de a
/// antiga ser declarada perdida. Watchdog e interface só leem campos voláteis.
/// </summary>
public sealed class Emissor
{
    private readonly object _lock = new();
    private readonly HashSet<(string Tipo, string IdComando)> _comandos = [];
    private readonly Queue<(string Tipo, string IdComando)> _ordemComandos = new();
    private long _ultimoSeq = -1;
    private long _pacotesPerdidos;
    private long _ultimoVistoTicks;
    private int _estado;
    private int _avisouVersao;

    public Emissor(string modulo, int idOrigem)
    {
        Modulo = modulo;
        IdOrigem = idOrigem;
        Chave = $"{modulo}#{idOrigem}";
    }

    public string Modulo { get; }

    public int IdOrigem { get; }

    public string Chave { get; }

    /// <summary>Conexão que trouxe o último pacote (para o watchdog e a interface).</summary>
    public int IdConexao { get; private set; }

    public long UltimoSeq => Interlocked.Read(ref _ultimoSeq);

    public long PacotesPerdidos => Interlocked.Read(ref _pacotesPerdidos);

    /// <summary>Instante do último pacote (<see cref="Stopwatch.GetTimestamp"/>).</summary>
    public long UltimoVistoTicks => Volatile.Read(ref _ultimoVistoTicks);

    public EstadoEmissor Estado
    {
        get => (EstadoEmissor)Volatile.Read(ref _estado);
        internal set => Volatile.Write(ref _estado, (int)value);
    }

    /// <summary>
    /// Passo f do Evento 1: renova a vivacidade, verifica o seq (repetido, lacuna, reinício) e, no 102/10 e no
    /// 102/11, o idComando entre os últimos 256 do emissor.
    /// </summary>
    public VerificacaoSeq Verifica(long seq, string tipo, string? idComando, int idConexao, long agoraTicks)
    {
        Volatile.Write(ref _ultimoVistoTicks, agoraTicks);
        // FSM Emissor: (novo) | ATRASADO | PERDIDO → ATIVO (chegou pacote válido do emissor)
        Estado = EstadoEmissor.Ativo;
        lock (_lock)
        {
            IdConexao = idConexao;
            var ultimo = _ultimoSeq;
            if (ultimo >= 0 && seq == ultimo)
            {
                return VerificacaoSeq.Repetido; // mesmo modulo + idOrigem + seq
            }

            if (ultimo >= 0 && seq > ultimo + 1)
            {
                Interlocked.Add(ref _pacotesPerdidos, seq - ultimo - 1);
            }

            // seq < ultimo: o emissor reiniciou; a contagem de lacunas recomeça a partir daqui.
            Interlocked.Exchange(ref _ultimoSeq, seq);

            if (idComando is not null && tipo is "102/10" or "102/11")
            {
                var chave = (tipo, idComando);
                if (_comandos.Contains(chave))
                {
                    return VerificacaoSeq.Repetido; // reenvio do 102/10 ou repetição do 102/11
                }

                _comandos.Add(chave);
                _ordemComandos.Enqueue(chave);
                if (_ordemComandos.Count > Contrato.ComandosRecentesPorEmissor)
                {
                    _comandos.Remove(_ordemComandos.Dequeue());
                }
            }

            return VerificacaoSeq.Novo;
        }
    }

    /// <summary>Verdadeiro só na primeira vez (aviso de versao maior: um por emissor, TR req. 1.10).</summary>
    public bool MarcaAvisoVersao() => Interlocked.Exchange(ref _avisouVersao, 1) == 0;
}

/// <summary>Emissores conhecidos, compartilhados entre as threads receptoras, o watchdog e a interface.</summary>
public sealed class RegistroEmissores
{
    private readonly ConcurrentDictionary<string, Emissor> _emissores = new(StringComparer.Ordinal);

    public Emissor Obtem(string modulo, int idOrigem, string chave) =>
        _emissores.GetOrAdd(chave, _ => new Emissor(modulo, idOrigem));

    public IReadOnlyCollection<Emissor> Todos => _emissores.Values.ToArray();
}
