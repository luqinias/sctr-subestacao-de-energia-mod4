using System.Buffers.Binary;
using System.Net.Sockets;
using Filtros.Core.Registro;

namespace Filtros.Net.Tempo;

/// <summary>Situação do relógio local em relação ao servidor NTP (painel ❶ do TR).</summary>
public enum EstadoNtp
{
    /// <summary>Ainda não consultou.</summary>
    Desconhecido,

    /// <summary>Desvio dentro do limite.</summary>
    Sincronizado,

    /// <summary>Desvio acima do limite: as latências fim a fim (ts do emissor) ficam imprecisas.</summary>
    Dessincronizado,

    /// <summary>O servidor não respondeu (rede de laboratório sem internet, por exemplo).</summary>
    SemResposta,

    /// <summary>Verificação desligada na configuração.</summary>
    Desligado,
}

/// <summary>
/// Aviso de relógio sem NTP (TR-04 v1.2, req. 3.6). Uma thread consulta um servidor SNTP (RFC 4330) a cada
/// período e calcula o desvio do relógio local; acima do limite, a interface mostra o aviso. Medir o desvio é
/// mais direto que interpretar a saída do <c>w32tm</c>, que muda com o idioma do Windows.
/// </summary>
public sealed class VerificadorNtp : IDisposable
{
    private static readonly DateTime EpocaNtp = new(1900, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private readonly string? _servidor;
    private readonly TimeSpan _periodo;
    private readonly double _limiteMs;
    private readonly RegistroLog _log;
    private readonly CancellationTokenSource _cancelamento = new();
    private Thread? _thread;
    private int _estado;
    private long _desvioMicros;

    /// <param name="servidor">Servidor NTP ("host" ou "host:porta"; padrão da porta 123); null ou vazio desliga.</param>
    public VerificadorNtp(string? servidor, RegistroLog log, TimeSpan? periodo = null, double limiteMs = 100)
    {
        _servidor = string.IsNullOrWhiteSpace(servidor) ? null : servidor;
        _log = log;
        _periodo = periodo ?? TimeSpan.FromSeconds(60);
        _limiteMs = limiteMs;
        _estado = (int)(_servidor is null ? EstadoNtp.Desligado : EstadoNtp.Desconhecido);
    }

    public EstadoNtp Estado => (EstadoNtp)Volatile.Read(ref _estado);

    /// <summary>Desvio do relógio local (positivo: o local está adiantado), na última consulta respondida.</summary>
    public double DesvioMs => Interlocked.Read(ref _desvioMicros) / 1000.0;

    public string Servidor => _servidor ?? "-";

    public void Inicia()
    {
        if (_servidor is null || _thread is not null)
        {
            return;
        }

        _thread = new Thread(Laco) { IsBackground = true, Name = "Verificador NTP" };
        _thread.Start();
    }

    public void Para()
    {
        _cancelamento.Cancel();
        _thread?.Join(TimeSpan.FromSeconds(3));
    }

    public void Dispose()
    {
        Para();
        _cancelamento.Dispose();
    }

    /// <summary>
    /// Desvio pelo método do SNTP: ((t2 − t1) + (t3 − t4)) / 2, com t1 e t4 locais (envio e chegada) e t2 e t3
    /// do servidor (recepção e resposta). Positivo: o servidor está adiantado em relação ao relógio local.
    /// </summary>
    public static double DesvioServidorMenosLocalMs(DateTime t1, DateTime t2, DateTime t3, DateTime t4) =>
        ((t2 - t1) + (t3 - t4)).TotalMilliseconds / 2;

    /// <summary>Faz uma consulta agora e atualiza o estado (usado pela thread e pelos testes).</summary>
    public EstadoNtp ConsultaAgora()
    {
        if (_servidor is null)
        {
            return EstadoNtp.Desligado;
        }

        var novo = Consulta();
        Volatile.Write(ref _estado, (int)novo);
        return novo;
    }

    private void Laco()
    {
        var token = _cancelamento.Token;
        var anterior = EstadoNtp.Desconhecido;
        do
        {
            var novo = ConsultaAgora();
            if (novo != anterior)
            {
                _log.Registra(novo == EstadoNtp.Sincronizado ? NivelLog.Info : NivelLog.Aviso, novo switch
                {
                    EstadoNtp.Sincronizado => $"Relógio sincronizado com {_servidor} (desvio {DesvioMs:0.#} ms)",
                    EstadoNtp.Dessincronizado => $"Relógio fora de sincronia com {_servidor}: desvio de {DesvioMs:0} ms; latências fim a fim imprecisas",
                    _ => $"Servidor NTP {_servidor} sem resposta; não é possível confirmar a sincronia do relógio",
                });
                anterior = novo;
            }
        }
        while (!token.WaitHandle.WaitOne(_periodo));
    }

    private EstadoNtp Consulta()
    {
        try
        {
            using var udp = new UdpClient();
            udp.Client.ReceiveTimeout = 2000;
            var partes = _servidor!.Split(':', 2);
            udp.Connect(partes[0], partes.Length == 2 ? int.Parse(partes[1], System.Globalization.CultureInfo.InvariantCulture) : 123);
            var pedido = new byte[48];
            pedido[0] = 0x1B; // LI 0, versão 3, modo cliente
            var t1 = DateTime.UtcNow;
            EscreveTempo(pedido.AsSpan(40), t1);
            udp.Send(pedido, pedido.Length);
            System.Net.IPEndPoint? remoto = null;
            var resposta = udp.Receive(ref remoto);
            var t4 = DateTime.UtcNow;
            if (resposta.Length < 48)
            {
                return EstadoNtp.SemResposta;
            }

            var t2 = LeTempo(resposta.AsSpan(32));
            var t3 = LeTempo(resposta.AsSpan(40));
            var desvioLocal = -DesvioServidorMenosLocalMs(t1, t2, t3, t4);
            Interlocked.Exchange(ref _desvioMicros, (long)(desvioLocal * 1000));
            return Math.Abs(desvioLocal) <= _limiteMs ? EstadoNtp.Sincronizado : EstadoNtp.Dessincronizado;
        }
        catch (SocketException)
        {
            return EstadoNtp.SemResposta;
        }
    }

    private static DateTime LeTempo(ReadOnlySpan<byte> b)
    {
        var segundos = BinaryPrimitives.ReadUInt32BigEndian(b);
        var fracao = BinaryPrimitives.ReadUInt32BigEndian(b[4..]);
        return EpocaNtp.AddTicks((long)segundos * TimeSpan.TicksPerSecond + (long)(fracao * (double)TimeSpan.TicksPerSecond / 4294967296.0));
    }

    private static void EscreveTempo(Span<byte> b, DateTime t)
    {
        var total = (t - EpocaNtp).Ticks;
        BinaryPrimitives.WriteUInt32BigEndian(b, (uint)(total / TimeSpan.TicksPerSecond));
        BinaryPrimitives.WriteUInt32BigEndian(b[4..], (uint)(total % TimeSpan.TicksPerSecond * 4294967296.0 / TimeSpan.TicksPerSecond));
    }
}
