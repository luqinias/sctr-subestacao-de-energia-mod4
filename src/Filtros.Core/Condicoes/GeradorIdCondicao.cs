namespace Filtros.Core.Condicoes;

/// <summary>
/// idCondicao por auto-incremento a partir de 1, sem reutilizar números na sessão (TR-04 v1.2, req. 2.5 e
/// Evento 3, passo 2.a: <c>Interlocked.Increment(proximoId)</c>). Seguro para várias threads.
/// </summary>
public sealed class GeradorIdCondicao
{
    private int _ultimo;

    /// <summary>
    /// <paramref name="ultimoUsado"/>: maior id já usado (para recarregar condições persistidas sem colisão,
    /// TR req. 2.15).
    /// </summary>
    public GeradorIdCondicao(int ultimoUsado = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(ultimoUsado);
        _ultimo = ultimoUsado;
    }

    public int Proximo() => Interlocked.Increment(ref _ultimo);

    public int Ultimo => Volatile.Read(ref _ultimo);
}
