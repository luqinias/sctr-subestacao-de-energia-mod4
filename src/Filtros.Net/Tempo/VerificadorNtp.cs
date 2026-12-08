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
/// <para>
/// Só mede e avisa: quem acerta o relógio é o serviço de horário do sistema (<c>w32time</c> no Windows,
/// configurado uma vez por <c>w32tm /config</c>). Cada consulta faz até <see cref="AmostrasPorConsulta"/> pedidos e
/// usa o de menor atraso de ida e volta, como o próprio NTP: com o limite de 10 ms (decisão do grupo, 02/12/2026),
/// uma amostra única pela internet oscila com a rota e o aviso piscaria sem motivo.
/// </para>
/// </summary>
public sealed class VerificadorNtp : IDisposable
{
    /// <summary>Servidor comum a todos os módulos (decisão do grupo, 02/12/2026).</summary>
    public const string ServidorPadrao = "a.ntp.br";

    /// <summary>Desvio máximo aceito: o mesmo limite em que o Módulo 3 avisa na coluna "Δ relógio".</summary>
    public const double LimitePadraoMs = 10;

    public const int AmostrasPorConsulta = 4;

    private const int TempoLimitePrimeiraMs = 2000;
    private const int TempoLimiteDemaisMs = 500;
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
    public VerificadorNtp(string? servidor, RegistroLog log, TimeSpan? periodo = null, double limiteMs = LimitePadraoMs)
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
                    EstadoNtp.Dessincronizado => $"Relógio fora de sincronia com {_servidor}: desvio de {DesvioMs:0.#} ms (limite {_limiteMs:0.#} ms); latências fim a fim imprecisas",
                    _ => $"Servidor NTP {_servidor} sem resposta; não é possível confirmar a sincronia do relógio",
                });
                anterior = novo;
            }
        }
        while (!token.WaitHandle.WaitOne(_periodo));
    }

    private EstadoNtp Consulta()
    {
        UdpClient udp;
        try
        {
            udp = new UdpClient();
            var partes = _servidor!.Split(':', 2);
            udp.Connect(partes[0], partes.Length == 2 ? int.Parse(partes[1], System.Globalization.CultureInfo.InvariantCulture) : 123);
        }
        catch (SocketException)
        {
            return EstadoNtp.SemResposta;
        }

        using (udp)
        {
            // Melhor amostra = menor atraso de ida e volta (menos fila e assimetria de rota no desvio medido).
            double? melhorDesvio = null;
            var melhorAtraso = double.MaxValue;
            for (var i = 0; i < AmostrasPorConsulta; i++)
            {
                udp.Client.ReceiveTimeout = i == 0 ? TempoLimitePrimeiraMs : TempoLimiteDemaisMs;
                var amostra = UmaAmostra(udp);
                if (amostra is null)
                {
                    if (i == 0)
                    {
                        return EstadoNtp.SemResposta; // nem a primeira respondeu: não insiste
                    }

                    continue;
                }

                var (desvio, atraso) = amostra.Value;
                if (atraso < melhorAtraso)
                {
                    melhorAtraso = atraso;
                    melhorDesvio = desvio;
                }
            }

            if (melhorDesvio is not { } desvioLocal)
            {
                // FSM NTP: qualquer → SEM_RESPOSTA (o servidor não respondeu às 4 amostras)
                return EstadoNtp.SemResposta;
            }

            Interlocked.Exchange(ref _desvioMicros, (long)(desvioLocal * 1000));
            // FSM NTP: DESCONHECIDO | qualquer → SINCRONIZADO (|desvio| ≤ 10 ms) | DESSINCRONIZADO (> 10 ms)
            return Math.Abs(desvioLocal) <= _limiteMs ? EstadoNtp.Sincronizado : EstadoNtp.Dessincronizado;
        }
    }

    /// <summary>
    /// Um pedido SNTP. Devolve o desvio do relógio local e o atraso de ida e volta ((t4 − t1) − (t3 − t2)), ou null
    /// se não houve resposta. Respostas atrasadas de um pedido anterior são reconhecidas pelo carimbo de origem
    /// (o servidor devolve o t1 do pedido) e ignoradas.
    /// </summary>
    private static (double DesvioLocalMs, double AtrasoMs)? UmaAmostra(UdpClient udp)
    {
        try
        {
            var pedido = new byte[48];
            pedido[0] = 0x1B; // LI 0, versão 3, modo cliente
            var t1 = DateTime.UtcNow;
            EscreveTempo(pedido.AsSpan(40), t1);
            udp.Send(pedido, pedido.Length);
            while (true)
            {
                System.Net.IPEndPoint? remoto = null;
                var resposta = udp.Receive(ref remoto);
                var t4 = DateTime.UtcNow;
                if (resposta.Length < 48 || !resposta.AsSpan(24, 8).SequenceEqual(pedido.AsSpan(40, 8)))
                {
                    continue; // curta ou de outro pedido: espera a deste (o ReceiveTimeout limita a espera)
                }

                var t2 = LeTempo(resposta.AsSpan(32));
                var t3 = LeTempo(resposta.AsSpan(40));
                var atraso = ((t4 - t1) - (t3 - t2)).TotalMilliseconds;
                return (-DesvioServidorMenosLocalMs(t1, t2, t3, t4), Math.Max(0, atraso));
            }
        }
        catch (SocketException)
        {
            return null;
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
