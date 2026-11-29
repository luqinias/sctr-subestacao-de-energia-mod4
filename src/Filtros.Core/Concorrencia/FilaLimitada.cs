namespace Filtros.Core.Concorrencia;

/// <summary>
/// Fila produtor-consumidor limitada que nunca bloqueia o produtor: com a fila cheia, descarta o item mais
/// antigo e insere o novo (TR-04 v1.2, req. 1.7 e research R2). Usada na fila de cada condição (4096) e na
/// fila de saída ao Módulo 3 (1024).
/// <para>
/// A <c>BlockingCollection</c> limitada do .NET bloqueia o produtor quando enche, o que travaria a thread
/// receptora; por isso esta fila combina um <c>lock</c> curto sobre a <see cref="Queue{T}"/> com um
/// <see cref="SemaphoreSlim"/> que conta os itens disponíveis para o consumidor.
/// </para>
/// </summary>
public sealed class FilaLimitada<T> : IDisposable
{
    private readonly Queue<T> _itens;
    private readonly object _lock = new();
    private readonly SemaphoreSlim _disponiveis = new(0);
    private bool _completa;
    private long _descartados;

    public FilaLimitada(int capacidade)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacidade, 1);
        Capacidade = capacidade;
        _itens = new Queue<T>(capacidade);
    }

    public int Capacidade { get; }

    /// <summary>Itens pendentes agora (entra na invariante dos contadores, TR Tabela 3.4.5.1).</summary>
    public int Quantidade
    {
        get
        {
            lock (_lock)
            {
                return _itens.Count;
            }
        }
    }

    /// <summary>Itens descartados por fila cheia desde a criação.</summary>
    public long Descartados => Interlocked.Read(ref _descartados);

    /// <summary>Verdadeiro depois de <see cref="CompletaAdicao"/>.</summary>
    public bool Completa
    {
        get
        {
            lock (_lock)
            {
                return _completa;
            }
        }
    }

    /// <summary>
    /// Insere sem bloquear. Devolve <see cref="ResultadoPublicacao.DescartouAntigo"/> se a fila estava cheia e o
    /// mais antigo saiu, e <see cref="ResultadoPublicacao.Recusado"/> se a fila já foi completada.
    /// </summary>
    public ResultadoPublicacao Publica(T item)
    {
        lock (_lock)
        {
            if (_completa)
            {
                return ResultadoPublicacao.Recusado;
            }

            if (_itens.Count == Capacidade)
            {
                // A quantidade não muda: sai um, entra outro; o semáforo continua certo.
                _itens.Dequeue();
                _itens.Enqueue(item);
                Interlocked.Increment(ref _descartados);
                return ResultadoPublicacao.DescartouAntigo;
            }

            _itens.Enqueue(item);
        }

        _disponiveis.Release();
        return ResultadoPublicacao.Inserido;
    }

    /// <summary>
    /// Espera um item até o fim do <paramref name="tempoLimite"/> (infinito com <see cref="Timeout.InfiniteTimeSpan"/>).
    /// Falso se o tempo acabou ou se a fila foi completada e esvaziada. Lança
    /// <see cref="OperationCanceledException"/> se o token for cancelado.
    /// </summary>
    public bool TentaRetirar(out T item, TimeSpan tempoLimite, CancellationToken cancelamento = default)
    {
        while (true)
        {
            if (!_disponiveis.Wait(tempoLimite, cancelamento))
            {
                item = default!;
                return false;
            }

            lock (_lock)
            {
                if (_itens.Count > 0)
                {
                    item = _itens.Dequeue();
                    return true;
                }

                if (_completa)
                {
                    // Mantém o sinal para outros consumidores que estejam esperando.
                    _disponiveis.Release();
                    item = default!;
                    return false;
                }
            }

            // Sinal sem item (não deve ocorrer); volta a esperar.
        }
    }

    /// <summary>Espera indefinidamente por um item; falso quando a fila foi completada e esvaziada.</summary>
    public bool Retira(out T item, CancellationToken cancelamento = default) =>
        TentaRetirar(out item, Timeout.InfiniteTimeSpan, cancelamento);

    /// <summary>
    /// Fecha a fila para novas publicações; o consumidor ainda retira o que restou e depois recebe falso
    /// (TR Evento 3, passo 3.a: remover uma condição).
    /// </summary>
    public void CompletaAdicao()
    {
        lock (_lock)
        {
            if (_completa)
            {
                return;
            }

            _completa = true;
        }

        _disponiveis.Release();
    }

    public void Dispose() => _disponiveis.Dispose();
}

/// <summary>Resultado de <see cref="FilaLimitada{T}.Publica"/>.</summary>
public enum ResultadoPublicacao
{
    Inserido,
    DescartouAntigo,
    Recusado,
}
