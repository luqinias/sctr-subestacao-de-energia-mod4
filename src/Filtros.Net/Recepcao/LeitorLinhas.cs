namespace Filtros.Net.Recepcao;

/// <summary>Resultado de uma leitura do <see cref="LeitorLinhas"/>.</summary>
public enum ResultadoLeitura
{
    /// <summary>Uma linha completa (sem o "\n").</summary>
    Linha,

    /// <summary>Uma linha maior que o limite foi descartada inteira (TR req. 1.1).</summary>
    LinhaGrande,

    /// <summary>O outro lado fechou a conexão.</summary>
    Fim,
}

/// <summary>
/// Separa as linhas NDJSON de um fluxo de bytes (TR-04 v1.2, Evento 1, passo a: ReadLine com limite de 64 KiB).
/// Uma linha acima do limite é descartada até o próximo "\n" sem acumular memória, e a leitura segue na linha
/// seguinte, sem fechar a conexão. Um "\r" no fim da linha é removido. Usado por uma única thread.
/// </summary>
public sealed class LeitorLinhas
{
    private readonly Stream _fluxo;
    private readonly int _limite;
    private readonly byte[] _buffer;
    private int _inicio;
    private int _fim;
    private bool _descartando;

    public LeitorLinhas(Stream fluxo, int limiteBytes)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limiteBytes, 1);
        _fluxo = fluxo;
        _limite = limiteBytes;
        _buffer = new byte[Math.Max(limiteBytes + 1, 4096) + 4096];
    }

    /// <summary>Bytes lidos do fluxo desde a criação.</summary>
    public long BytesLidos { get; private set; }

    /// <summary>
    /// Bloqueia até ter uma linha, uma linha grande descartada ou o fim do fluxo. A <paramref name="linha"/> só vale
    /// até a próxima chamada. Exceções de E/S do fluxo (socket fechado pelo watchdog) são propagadas.
    /// </summary>
    public ResultadoLeitura Proxima(out ReadOnlySpan<byte> linha)
    {
        while (true)
        {
            var pendente = _buffer.AsSpan(_inicio, _fim - _inicio);
            var nl = pendente.IndexOf((byte)'\n');

            if (nl >= 0)
            {
                _inicio += nl + 1;
                if (_descartando)
                {
                    _descartando = false;
                    linha = default;
                    return ResultadoLeitura.LinhaGrande;
                }

                var conteudo = pendente[..nl];
                if (!conteudo.IsEmpty && conteudo[^1] == (byte)'\r')
                {
                    conteudo = conteudo[..^1];
                }

                if (conteudo.Length > _limite)
                {
                    linha = default;
                    return ResultadoLeitura.LinhaGrande;
                }

                linha = conteudo;
                return ResultadoLeitura.Linha;
            }

            // Sem "\n" no que está pendente.
            if (_descartando || pendente.Length > _limite)
            {
                _descartando = true;
                _inicio = _fim = 0; // joga fora o pedaço da linha grande
            }
            else if (_inicio > 0)
            {
                pendente.CopyTo(_buffer); // compacta
                _fim = pendente.Length;
                _inicio = 0;
            }

            var lidos = _fluxo.Read(_buffer, _fim, _buffer.Length - _fim);
            if (lidos == 0)
            {
                linha = default;
                return ResultadoLeitura.Fim;
            }

            _fim += lidos;
            BytesLidos += lidos;
        }
    }
}
