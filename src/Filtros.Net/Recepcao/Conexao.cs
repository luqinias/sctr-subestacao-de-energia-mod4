using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace Filtros.Net.Recepcao;

/// <summary>Estado de uma conexão (TR-04 v1.2, Tabela 2.4.2.3).</summary>
public enum EstadoConexao
{
    Conectada,
    Identificada,
    Ativa,
    Atrasada,
    Perdida,
    Encerrada,
}

/// <summary>
/// Canal TCP aceito na porta 5400, com a sua thread receptora (TR Tabela 3.1.2). A liveness (2 s e 3 s) é por
/// conexão; os emissores que ela traz ficam em <see cref="RegistroEmissores"/> (TR research R8).
/// </summary>
public sealed class Conexao
{
    private readonly object _lockEmissores = new();
    private readonly HashSet<Emissor> _emissores = [];
    private readonly Socket _socket;
    private long _ultimoVistoTicks;
    private long _encerradaTicks;
    private int _estado;
    private long _bytesRecebidos;
    private long _linhasInvalidas;
    private long _pacotesRecebidos;
    private int _fechada;

    internal Conexao(int id, TcpClient cliente)
    {
        Id = id;
        Cliente = cliente;
        _socket = cliente.Client;
        // FSM Conexão: (início) → CONECTADA (aceita na porta 5400; _estado começa em 0 = Conectada)
        EndpointRemoto = _socket.RemoteEndPoint as IPEndPoint;
        _ultimoVistoTicks = Stopwatch.GetTimestamp();
    }

    public int Id { get; }

    public IPEndPoint? EndpointRemoto { get; }

    internal TcpClient Cliente { get; }

    internal Thread? Thread { get; set; }

    /// <summary>ManagedThreadId da thread receptora (mostrado na interface).</summary>
    public int IdThread { get; internal set; }

    public EstadoConexao Estado => (EstadoConexao)Volatile.Read(ref _estado);

    public long UltimoVistoTicks => Volatile.Read(ref _ultimoVistoTicks);

    public long EncerradaTicks => Volatile.Read(ref _encerradaTicks);

    public long BytesRecebidos => Interlocked.Read(ref _bytesRecebidos);

    public long LinhasInvalidas => Interlocked.Read(ref _linhasInvalidas);

    public long PacotesRecebidos => Interlocked.Read(ref _pacotesRecebidos);

    /// <summary>Emissores vistos nesta conexão (no contrato v1.1, um por conexão).</summary>
    public IReadOnlyList<Emissor> Emissores
    {
        get
        {
            lock (_lockEmissores)
            {
                return _emissores.ToArray();
            }
        }
    }

    internal void RegistraPacoteValido(Emissor emissor, long agoraTicks)
    {
        Interlocked.Increment(ref _pacotesRecebidos);
        RegistraEmissor(emissor, agoraTicks);
    }

    /// <summary>
    /// Pacote com cabeçalho válido deste emissor (válido, ou de tipo desconhecido, ou com corpo incompleto): a
    /// conexão passa a trazer o emissor e fica viva. Não conta em <see cref="PacotesRecebidos"/>.
    /// </summary>
    internal void RegistraEmissor(Emissor emissor, long agoraTicks)
    {
        Volatile.Write(ref _ultimoVistoTicks, agoraTicks);
        lock (_lockEmissores)
        {
            _emissores.Add(emissor);
        }

        // CONECTADA → IDENTIFICADA → ATIVA no primeiro pacote válido; ATRASADA volta a ATIVA quando chega pacote.
        var atual = Estado;
        if (atual is EstadoConexao.Conectada or EstadoConexao.Identificada or EstadoConexao.Atrasada)
        {
            // FSM Conexão: CONECTADA → IDENTIFICADA → ATIVA (1º pacote válido) | ATRASADA → ATIVA (voltou a chegar pacote)
            TrocaEstado(atual, EstadoConexao.Ativa);
        }
    }

    internal void RegistraLinhaInvalida() => Interlocked.Increment(ref _linhasInvalidas);

    /// <summary>
    /// Chegou uma linha completa (válida ou não): a conexão está viva e o watchdog não a fecha. A vivacidade do
    /// emissor continua dependendo de pacote válido (<see cref="RegistraPacoteValido"/>), e o estado ATRASADA só
    /// volta a ATIVA com pacote válido. Sem isso, um emissor que manda só linhas inválidas por 3 s perderia a
    /// conexão, contrariando o req. 1.1 (descartar sem derrubar a conexão).
    /// </summary>
    internal void RenovaVivacidade(long agoraTicks) => Volatile.Write(ref _ultimoVistoTicks, agoraTicks);

    internal void AtualizaBytes(long total) => Interlocked.Exchange(ref _bytesRecebidos, total);

    /// <summary>Troca de estado só se o atual for o esperado (receptor e watchdog podem disputar).</summary>
    internal bool TrocaEstado(EstadoConexao de, EstadoConexao para) =>
        Interlocked.CompareExchange(ref _estado, (int)para, (int)de) == (int)de;

    /// <summary>Marca PERDIDA (se ainda não estava encerrando) e devolve verdadeiro só na primeira vez.</summary>
    internal bool MarcaPerdida()
    {
        while (true)
        {
            var atual = Estado;
            if (atual is EstadoConexao.Perdida or EstadoConexao.Encerrada)
            {
                return false;
            }

            // FSM Conexão: CONECTADA | ATIVA | ATRASADA → PERDIDA (3 s sem linha, FIN/RST ou erro de leitura)
            if (TrocaEstado(atual, EstadoConexao.Perdida))
            {
                return true;
            }
        }
    }

    internal void MarcaEncerrada(long agoraTicks)
    {
        Volatile.Write(ref _encerradaTicks, agoraTicks);
        // FSM Conexão: PERDIDA → ENCERRADA (socket fechado, thread liberada)
        Volatile.Write(ref _estado, (int)EstadoConexao.Encerrada);
    }

    /// <summary>
    /// Fecha o socket e destrava a leitura bloqueante da thread receptora. Pode ser chamado pelo receptor, pelo
    /// watchdog e pelo encerramento ao mesmo tempo: só a primeira chamada fecha.
    /// </summary>
    internal void FechaSocket()
    {
        if (Interlocked.Exchange(ref _fechada, 1) != 0)
        {
            return;
        }

        try
        {
            _socket.Shutdown(SocketShutdown.Both);
        }
        catch (SocketException)
        {
            // já fechado pelo outro lado
        }
        catch (ObjectDisposedException)
        {
            // já descartado
        }

        Cliente.Dispose();
    }
}
