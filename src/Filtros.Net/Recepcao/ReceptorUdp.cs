using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Filtros.Core.Registro;

namespace Filtros.Net.Recepcao;

/// <summary>
/// Contingência UDP (TR-04 v1.2, req. 2.16, P3; Tabela 2.5.1): se o grupo comutar o transporte para UDP
/// broadcast, o módulo também escuta datagramas na porta 5400, um JSON por datagrama. Cada datagrama passa pelo
/// mesmo Evento 1 do TCP (validação, emissor, seq, duplicatas, contadores e distribuição); a vivacidade fica por
/// emissor, pois não há conexão. Uma thread só, desligada por padrão.
/// </summary>
public sealed class ReceptorUdp : IDisposable
{
    private readonly int _porta;
    private readonly ProcessadorRecepcao _processador;
    private readonly RegistroLog _log;
    private readonly int _limite;
    private UdpClient? _udp;
    private Thread? _thread;
    private volatile bool _parando;
    private long _datagramas;

    public ReceptorUdp(int porta, ProcessadorRecepcao processador, RegistroLog log, int limiteBytes)
    {
        _porta = porta;
        _processador = processador;
        _log = log;
        _limite = limiteBytes;
    }

    public long Datagramas => Interlocked.Read(ref _datagramas);

    /// <summary>Porta em uso (útil quando se pede 0 nos testes).</summary>
    public int PortaEfetiva { get; private set; }

    public bool Ativo => _udp is not null;

    public void Inicia()
    {
        try
        {
            var udp = new UdpClient(AddressFamily.InterNetwork);
            udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            udp.EnableBroadcast = true;
            udp.Client.Bind(new IPEndPoint(IPAddress.Any, _porta));
            _udp = udp;
            PortaEfetiva = ((IPEndPoint)udp.Client.LocalEndPoint!).Port;
        }
        catch (SocketException e)
        {
            _log.Erro($"Contingência UDP: não foi possível escutar a porta {_porta}: {e.Message}");
            return;
        }

        _thread = new Thread(Laco) { IsBackground = true, Name = "Receptor UDP" };
        _thread.Start();
        _log.Info($"Contingência UDP ativa na porta {PortaEfetiva} (um JSON por datagrama)");
    }

    public void Para()
    {
        _parando = true;
        _udp?.Dispose(); // destrava o Receive
        _thread?.Join(TimeSpan.FromSeconds(2));
    }

    public void Dispose() => Para();

    private void Laco()
    {
        var remoto = new IPEndPoint(IPAddress.Any, 0);
        while (!_parando)
        {
            byte[] datagrama;
            try
            {
                datagrama = _udp!.Receive(ref remoto);
            }
            catch (SocketException) when (_parando)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (SocketException e)
            {
                // No Windows, um ICMP "porta inalcançável" de um envio anterior aparece aqui; a escuta continua.
                _log.Aviso($"Contingência UDP: {e.SocketErrorCode}");
                continue;
            }

            var agora = Stopwatch.GetTimestamp();
            Interlocked.Increment(ref _datagramas);
            var conteudo = datagrama.AsSpan().TrimEnd("\r\n"u8);
            if (conteudo.Length > _limite)
            {
                _processador.LinhaGrande(null, _limite);
                continue;
            }

            _processador.Processa(conteudo, null, agora);
        }
    }
}
