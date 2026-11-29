using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace Filtros.Tests.Saida;

/// <summary>Pacote recebido pelo mock, com o instante de chegada (Stopwatch, em ms).</summary>
internal sealed record Recebido(double ChegadaMs, JsonElement Pacote)
{
    public string Tipo => Pacote.GetProperty("tipo").GetString()!;

    public long Seq => Pacote.GetProperty("seq").GetInt64();
}

/// <summary>Módulo 3 falso para os testes: escuta em uma porta local, guarda cada linha e pode cair e voltar.</summary>
internal sealed class MockModulo3 : IDisposable
{
    private readonly Stopwatch _relogio = Stopwatch.StartNew();
    private TcpListener? _listener;
    private CancellationTokenSource _ciclo = new();
    private Thread? _aceitadora;

    public MockModulo3(int porta = 0)
    {
        Abre(porta);
    }

    public int Porta { get; private set; }

    public ConcurrentQueue<Recebido> Recebidos { get; } = new();

    public int Conexoes;

    public double AgoraMs => _relogio.Elapsed.TotalMilliseconds;

    public IReadOnlyList<Recebido> DoTipo(string tipo) => Recebidos.Where(r => r.Tipo == tipo).ToArray();

    /// <summary>Derruba o servidor e as conexões (teste T8).</summary>
    public void Derruba()
    {
        _ciclo.Cancel();
        _listener?.Stop();
        _aceitadora?.Join(2000);
    }

    /// <summary>Volta a escutar na mesma porta.</summary>
    public void Volta() => Abre(Porta);

    public void Dispose() => Derruba();

    private void Abre(int porta)
    {
        _ciclo = new CancellationTokenSource();
        _listener = new TcpListener(IPAddress.Loopback, porta);
        _listener.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        _listener.Start();
        Porta = ((IPEndPoint)_listener.LocalEndpoint).Port;
        var listener = _listener;
        var token = _ciclo.Token;
        _aceitadora = new Thread(() => Aceita(listener, token)) { IsBackground = true };
        _aceitadora.Start();
    }

    private void Aceita(TcpListener listener, CancellationToken token)
    {
        var leitores = new List<Thread>();
        while (!token.IsCancellationRequested)
        {
            TcpClient cliente;
            try
            {
                cliente = listener.AcceptTcpClient();
            }
            catch (SocketException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }

            Interlocked.Increment(ref Conexoes);
            var t = new Thread(() => Le(cliente, token)) { IsBackground = true };
            t.Start();
            leitores.Add(t);
        }

        foreach (var t in leitores)
        {
            t.Join(2000);
        }
    }

    private void Le(TcpClient cliente, CancellationToken token)
    {
        using (cliente)
        using (token.Register(cliente.Dispose))
        {
            try
            {
                using var leitor = new StreamReader(cliente.GetStream(), Encoding.UTF8);
                while (!token.IsCancellationRequested && leitor.ReadLine() is { } linha)
                {
                    using var doc = JsonDocument.Parse(linha);
                    Recebidos.Enqueue(new Recebido(AgoraMs, doc.RootElement.Clone()));
                }
            }
            catch (IOException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
        }
    }
}
