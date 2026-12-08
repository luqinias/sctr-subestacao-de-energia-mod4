using System.Net;
using System.Net.Sockets;

namespace Filtros.Net.Notificacao;

/// <summary>
/// HttpClient dos canais de aviso. Conecta primeiro por IPv4 e só depois tenta IPv6: em redes onde o IPv6 até a API
/// não responde, o .NET tentaria o IPv6 primeiro e estouraria o tempo limite antes de chegar ao IPv4.
/// </summary>
internal static class ClienteHttp
{
    public static HttpClient Cria() => new(new SocketsHttpHandler
    {
        ConnectTimeout = TimeSpan.FromSeconds(4),
        ConnectCallback = ConectaPreferindoIpv4,
    })
    {
        Timeout = TimeSpan.FromSeconds(8),
    };

    private static async ValueTask<Stream> ConectaPreferindoIpv4(SocketsHttpConnectionContext contexto, CancellationToken cancelamento)
    {
        var enderecos = await Dns.GetHostAddressesAsync(contexto.DnsEndPoint.Host, cancelamento);
        Exception? ultimoErro = null;
        foreach (var endereco in enderecos.OrderBy(e => e.AddressFamily == AddressFamily.InterNetwork ? 0 : 1))
        {
            var socket = new Socket(endereco.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(new IPEndPoint(endereco, contexto.DnsEndPoint.Port), cancelamento);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (Exception erro) when (erro is SocketException or OperationCanceledException && !cancelamento.IsCancellationRequested)
            {
                ultimoErro = erro;
                socket.Dispose();
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }

        throw ultimoErro ?? new SocketException((int)SocketError.HostNotFound);
    }
}
