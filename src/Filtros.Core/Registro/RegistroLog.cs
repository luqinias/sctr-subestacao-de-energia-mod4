using System.Collections.Concurrent;

namespace Filtros.Core.Registro;

public enum NivelLog
{
    Info,
    Aviso,
    Erro,
}

/// <summary>Entrada de log: instante, nível e mensagem (TR Tabela 3.1.2).</summary>
public readonly record struct EntradaLog(DateTime Instante, NivelLog Nivel, string Mensagem)
{
    public override string ToString() =>
        $"{Instante:HH:mm:ss.fff}  {Nivel.ToString().ToUpperInvariant(),-5}  {Mensagem}";
}

/// <summary>
/// Log do módulo (TR-04 v1.2, T203 e Evento 6): qualquer thread registra sem bloquear e a interface esvazia
/// a fila no temporizador de 500 ms. A fila é limitada: se um emissor gerar milhares de linhas inválidas por
/// segundo, as entradas mais antigas saem e são contadas, sem crescer a memória nem travar a recepção.
/// </summary>
public sealed class RegistroLog
{
    public const int CapacidadePadrao = 5000;

    private readonly ConcurrentQueue<EntradaLog> _fila = new();
    private readonly Func<DateTime> _relogio;
    private int _quantidade;
    private long _perdidas;

    public RegistroLog(int capacidade = CapacidadePadrao, Func<DateTime>? relogio = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacidade, 1);
        Capacidade = capacidade;
        _relogio = relogio ?? (() => DateTime.Now);
    }

    public int Capacidade { get; }

    /// <summary>Entradas descartadas por excesso antes de a interface ler.</summary>
    public long Perdidas => Interlocked.Read(ref _perdidas);

    /// <summary>Evento opcional chamado na thread que registrou (por exemplo, para gravar em arquivo).</summary>
    public event Action<EntradaLog>? Registrado;

    public void Info(string mensagem) => Registra(NivelLog.Info, mensagem);

    public void Aviso(string mensagem) => Registra(NivelLog.Aviso, mensagem);

    public void Erro(string mensagem) => Registra(NivelLog.Erro, mensagem);

    public void Registra(NivelLog nivel, string mensagem)
    {
        var entrada = new EntradaLog(_relogio(), nivel, mensagem);
        _fila.Enqueue(entrada);
        if (Interlocked.Increment(ref _quantidade) > Capacidade && _fila.TryDequeue(out _))
        {
            Interlocked.Decrement(ref _quantidade);
            Interlocked.Increment(ref _perdidas);
        }

        Registrado?.Invoke(entrada);
    }

    /// <summary>Retira até <paramref name="maximo"/> entradas, da mais antiga para a mais nova.</summary>
    public IReadOnlyList<EntradaLog> Drena(int maximo = int.MaxValue)
    {
        var saida = new List<EntradaLog>();
        while (saida.Count < maximo && _fila.TryDequeue(out var entrada))
        {
            Interlocked.Decrement(ref _quantidade);
            saida.Add(entrada);
        }

        return saida;
    }
}
