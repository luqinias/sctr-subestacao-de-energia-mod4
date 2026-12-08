using System.Buffers;
using System.Diagnostics;
using System.Net.Sockets;
using Filtros.Core;
using Filtros.Core.Concorrencia;
using Filtros.Core.Estatistica;
using Filtros.Core.Registro;
using Filtros.Core.Saida;

namespace Filtros.Net.Saida;

/// <summary>Parâmetros do enlace com o Módulo 3. Os padrões seguem o TR-04 v1.2.</summary>
public sealed record ConfiguracaoEmissorM3
{
    /// <summary>Endereço do Módulo 3 (na demonstração, o computador do supervisório).</summary>
    public string Host { get; init; } = "127.0.0.1";

    public int Porta { get; init; } = Contrato.PortaModulo3;

    public int IntervaloReconexaoMs { get; init; } = Contrato.IntervaloReconexaoMs;

    public int IntervaloHeartbeatMs { get; init; } = Contrato.IntervaloHeartbeatMs;

    public int IntervaloRelatorioMs { get; init; } = Contrato.IntervaloRelatorioMs;

    /// <summary>
    /// Tempo máximo de uma tentativa de conexão. No Windows, uma conexão recusada só falha depois de ~2 s (o SYN é
    /// repetido); com o limite igual ao intervalo, as tentativas começam a cada 500 ms como pede o contrato.
    /// </summary>
    public int TempoLimiteConexaoMs { get; init; } = Contrato.IntervaloReconexaoMs;

    /// <summary>Tempo máximo de um envio bloqueado (Módulo 3 parado sem fechar a conexão).</summary>
    public int TempoLimiteEnvioMs { get; init; } = 2000;
}

/// <summary>Estado do enlace com o Módulo 3 (TR Tabela 3.1.2).</summary>
public enum EstadoEnlace
{
    Desconectado,
    Conectando,
    Conectado,
}

/// <summary>
/// Thread Emissor M3 (TR-04 v1.2, Eventos 4 e 7 e Tabela 3.1.1): única escritora do socket de saída e do seq de
/// saída, compartilhado pelo 104/1, pelo 104/2 e pelo 1/1.
/// <list type="bullet">
/// <item>104/1: retira da fila de saída (1024) e envia;</item>
/// <item>1/1: a cada 1 s (agora − último ≥ 1000 ms, sem rajada depois de reconectar);</item>
/// <item>104/2: o k-ésimo relatório vence em t0 + k × 500 ms; se atrasar, o próximo é agora + 500 ms (o atraso
/// não se acumula). Sem enlace, o período só é contado em relatoriosDescartados;</item>
/// <item>com o enlace caído, tenta reconectar a cada 500 ms; a recepção e as condições seguem (req. 1.5).</item>
/// </list>
/// </summary>
public sealed class EmissorModulo3 : IDisposable
{
    private readonly ConfiguracaoEmissorM3 _config;
    private readonly FilaLimitada<Notificacao104> _fila;
    private readonly Contadores _contadores;
    private readonly RegistroLog _log;
    private readonly HistogramaLatencia _latenciaEnvio;
    private readonly Func<DadosRelatorio> _fonteRelatorio;
    private readonly CancellationTokenSource _cancelamento = new();
    private readonly ArrayBufferWriter<byte> _buffer = new(8 * 1024);
    private readonly long _intervaloHeartbeat;
    private readonly long _intervaloRelatorio;
    private readonly long _toleranciaRelatorio = Stopwatch.Frequency * 50 / 1000;
    private Thread? _thread;
    private Socket? _socket;
    private int _estado;
    private long _seqSaida;
    private long _conexoes;
    private long _tentativas;
    private long _conectadoDesdeTicks;
    private long _retidosNaQueda;

    public EmissorModulo3(
        ConfiguracaoEmissorM3 config,
        FilaLimitada<Notificacao104> filaSaida,
        Contadores contadores,
        RegistroLog log,
        HistogramaLatencia latenciaEnvio,
        Func<DadosRelatorio> fonteRelatorio)
    {
        _config = config;
        _fila = filaSaida;
        _contadores = contadores;
        _log = log;
        _latenciaEnvio = latenciaEnvio;
        _fonteRelatorio = fonteRelatorio;
        _intervaloHeartbeat = Stopwatch.Frequency * config.IntervaloHeartbeatMs / 1000;
        _intervaloRelatorio = Stopwatch.Frequency * config.IntervaloRelatorioMs / 1000;
    }

    public EstadoEnlace Estado => (EstadoEnlace)Volatile.Read(ref _estado);

    /// <summary>Último seq de saída usado.</summary>
    public long SeqSaida => Interlocked.Read(ref _seqSaida);

    /// <summary>Quantas vezes o enlace foi estabelecido.</summary>
    public long Conexoes => Interlocked.Read(ref _conexoes);

    /// <summary>104/1 enviados depois de esperar a volta do enlace (fora do p99 do envio).</summary>
    public long RetidosNaQueda => Interlocked.Read(ref _retidosNaQueda);

    /// <summary>Tentativas de conexão sem sucesso.</summary>
    public long TentativasFalhas => Interlocked.Read(ref _tentativas);

    public string Destino => $"{_config.Host}:{_config.Porta}";

    /// <summary>
    /// Opcional: recebe uma cópia de cada linha enviada inteira (com o "\n"), na thread Emissor M3. Deve só
    /// enfileirar (o <see cref="Persistencia.GravadorLog"/> com --registrar-saida). Definir antes de <see cref="Inicia"/>.
    /// </summary>
    public Action<byte[]>? AoEnviar { get; set; }

    public void Inicia()
    {
        if (_thread is not null)
        {
            throw new InvalidOperationException("O emissor já foi iniciado.");
        }

        _thread = new Thread(Laco) { IsBackground = true, Name = "Emissor M3" };
        _thread.Start();
    }

    public bool Para(TimeSpan prazo)
    {
        _cancelamento.Cancel();
        var ok = _thread?.Join(prazo) ?? true;
        Desconecta(null);
        return ok;
    }

    public void Dispose()
    {
        Para(TimeSpan.FromSeconds(2));
        _cancelamento.Dispose();
    }

    // ------------------------------------------------------------------ thread (Eventos 4 e 7)

    private void Laco()
    {
        var token = _cancelamento.Token;
        var proximoRelatorio = Stopwatch.GetTimestamp() + _intervaloRelatorio;
        long ultimoHeartbeat = 0;
        var houveHeartbeat = false;

        while (!token.IsCancellationRequested)
        {
            try
            {
                if (_socket is null)
                {
                    proximoRelatorio = ContaRelatoriosSemEnlace(proximoRelatorio);
                    var inicioTentativa = Stopwatch.GetTimestamp();
                    if (!Conecta(token))
                    {
                        // Uma tentativa a cada 500 ms, contando do início da anterior.
                        var gastoMs = (Stopwatch.GetTimestamp() - inicioTentativa) * 1000 / Stopwatch.Frequency;
                        token.WaitHandle.WaitOne((int)Math.Max(0, _config.IntervaloReconexaoMs - gastoMs));
                        proximoRelatorio = ContaRelatoriosSemEnlace(proximoRelatorio);
                        continue;
                    }

                    houveHeartbeat = false; // envia o 1/1 logo ao conectar
                }

                if (ModuloFechouAConexao())
                {
                    Desconecta("o Módulo 3 fechou a conexão");
                    continue;
                }

                // b. espera um 104/1 até o próximo heartbeat ou relatório (no máximo 100 ms, para notar a queda).
                var agora = Stopwatch.GetTimestamp();
                var proximoHeartbeat = houveHeartbeat ? ultimoHeartbeat + _intervaloHeartbeat : agora;
                var espera = Math.Min(Math.Min(proximoHeartbeat, proximoRelatorio) - agora, Stopwatch.Frequency / 10);
                if (_fila.TentaRetirar(out var notificacao, TimeSpan.FromTicks(Math.Max(0, espera) * TimeSpan.TicksPerSecond / Stopwatch.Frequency), token))
                {
                    Envia104_1(notificacao);
                }

                // d. heartbeat.
                agora = Stopwatch.GetTimestamp();
                if (_socket is not null && (!houveHeartbeat || agora - ultimoHeartbeat >= _intervaloHeartbeat))
                {
                    if (Envia(w => PacotesSaida.EscreveHeartbeat(w, ProximoSeq(), PacotesSaida.AgoraEpochMs())))
                    {
                        _contadores.RegistraEnviadoHeartbeat();
                        ultimoHeartbeat = agora;
                        houveHeartbeat = true;
                    }
                }

                // e. relatório 104/2 (Evento 7).
                if (agora >= proximoRelatorio)
                {
                    proximoRelatorio = ProximoVencimento(proximoRelatorio, agora);
                    if (_socket is null)
                    {
                        _contadores.RegistraRelatorioDescartado();
                    }
                    else
                    {
                        var dados = _fonteRelatorio();
                        if (Envia(w => PacotesSaida.Escreve104_2(w, ProximoSeq(), PacotesSaida.AgoraEpochMs(), dados)))
                        {
                            _contadores.RegistraEnviado104_2();
                        }
                        else
                        {
                            _contadores.RegistraRelatorioDescartado();
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
#pragma warning disable CA1031 // A thread de saída não pode morrer: registra, derruba o enlace e reconecta.
            catch (Exception e)
#pragma warning restore CA1031
            {
                _log.Erro($"Emissor M3: {e.Message}");
                Desconecta(null);
                token.WaitHandle.WaitOne(_config.IntervaloReconexaoMs);
            }
        }
    }

    private void Envia104_1(Notificacao104 n)
    {
        if (Envia(w => PacotesSaida.Escreve104_1(w, ProximoSeq(), PacotesSaida.AgoraEpochMs(), n)))
        {
            _contadores.RegistraEnviado104();
            if (n.ChegadaTicks >= _conectadoDesdeTicks)
            {
                _latenciaEnvio.RegistraTicks(Stopwatch.GetTimestamp() - n.ChegadaTicks);
            }
            else
            {
                // Retido de propósito enquanto o Módulo 3 estava fora: não é latência do módulo (req. 3.2).
                Interlocked.Increment(ref _retidosNaQueda);
            }
        }
        else
        {
            // Não chegou a sair: conta como descarte da saída para manter a invariante (ii) do TR.
            _contadores.RegistraDescartadoFilaSaida();
        }
    }

    /// <summary>
    /// Próximo vencimento sem acumular atraso (TR Evento 7, passo 2.a). Na operação normal segue a grade
    /// t0 + k × 500 ms (sem deriva). Se este relatório saiu mais de 50 ms atrasado (por exemplo, logo depois de
    /// reconectar), a grade recomeça dele: assim dois relatórios nunca saem a menos de 450 ms (T16: 500 ± 50 ms).
    /// </summary>
    private long ProximoVencimento(long vencimento, long agora)
    {
        var atraso = agora - vencimento;
        return atraso > _toleranciaRelatorio ? agora + _intervaloRelatorio : vencimento + _intervaloRelatorio;
    }

    /// <summary>
    /// Sem enlace, cada período de relatório que vence é só contado (TR Evento 7, passo 3); nada é enfileirado,
    /// então ao reconectar não sai rajada de relatórios velhos.
    /// </summary>
    private long ContaRelatoriosSemEnlace(long proximoRelatorio)
    {
        var agora = Stopwatch.GetTimestamp();
        while (agora >= proximoRelatorio)
        {
            _contadores.RegistraRelatorioDescartado();
            proximoRelatorio += _intervaloRelatorio;
        }

        return proximoRelatorio;
    }

    private long ProximoSeq() => Interlocked.Increment(ref _seqSaida);

    /// <summary>Serializa e envia uma linha; em erro de escrita, derruba o enlace (TR Evento 4, passo c).</summary>
    private bool Envia(Action<IBufferWriter<byte>> escreve)
    {
        var socket = _socket;
        if (socket is null)
        {
            return false;
        }

        _buffer.ResetWrittenCount();
        escreve(_buffer);
        try
        {
            var dados = _buffer.WrittenSpan;
            while (!dados.IsEmpty)
            {
                var n = socket.Send(dados);
                dados = dados[n..];
            }

            AoEnviar?.Invoke(_buffer.WrittenSpan.ToArray());
            return true;
        }
        catch (SocketException e)
        {
            Desconecta($"erro de escrita ({e.SocketErrorCode})");
            return false;
        }
        catch (ObjectDisposedException)
        {
            Desconecta(null);
            return false;
        }
    }

    private bool Conecta(CancellationToken token)
    {
        // FSM Enlace M3: DESCONECTADO → CONECTANDO (tentativa; repete a cada 500 ms)
        Volatile.Write(ref _estado, (int)EstadoEnlace.Conectando);
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true, SendTimeout = _config.TempoLimiteEnvioMs };
        try
        {
            using var limite = CancellationTokenSource.CreateLinkedTokenSource(token);
            limite.CancelAfter(_config.TempoLimiteConexaoMs);
            socket.ConnectAsync(_config.Host, _config.Porta, limite.Token).AsTask().GetAwaiter().GetResult();
            _socket = socket;
            _conectadoDesdeTicks = Stopwatch.GetTimestamp();
            Interlocked.Increment(ref _conexoes);
            // FSM Enlace M3: CONECTANDO → CONECTADO (envia 104/1, 104/2 e 1/1)
            Volatile.Write(ref _estado, (int)EstadoEnlace.Conectado);
            _log.Info($"Enlace com o Módulo 3 ({Destino}) estabelecido");
            return true;
        }
        catch (Exception e) when (e is SocketException or OperationCanceledException)
        {
            socket.Dispose();
            if (Interlocked.Increment(ref _tentativas) == 1 || token.IsCancellationRequested)
            {
                // Um registro só, para não encher o log a cada 500 ms.
                _log.Aviso($"Módulo 3 ({Destino}) indisponível; nova tentativa a cada {_config.IntervaloReconexaoMs} ms");
            }

            // FSM Enlace M3: CONECTANDO → DESCONECTADO (M3 indisponível)
            Volatile.Write(ref _estado, (int)EstadoEnlace.Desconectado);
            token.ThrowIfCancellationRequested();
            return false;
        }
    }

    /// <summary>O Módulo 3 não envia nada; dado para ler com zero bytes disponíveis = conexão fechada.</summary>
    private bool ModuloFechouAConexao()
    {
        var socket = _socket;
        try
        {
            return socket is not null && socket.Poll(0, SelectMode.SelectRead) && socket.Available == 0;
        }
        catch (SocketException)
        {
            return true;
        }
        catch (ObjectDisposedException)
        {
            return true;
        }
    }

    private void Desconecta(string? motivo)
    {
        var socket = Interlocked.Exchange(ref _socket, null);
        if (socket is null)
        {
            return;
        }

        try
        {
            socket.Shutdown(SocketShutdown.Both);
        }
        catch (SocketException)
        {
            // já fechado
        }

        socket.Dispose();
        // FSM Enlace M3: CONECTADO → DESCONECTADO (M3 fechou a conexão ou envio falhou)
        Volatile.Write(ref _estado, (int)EstadoEnlace.Desconectado);
        Interlocked.Exchange(ref _tentativas, 0);
        if (motivo is not null)
        {
            _log.Aviso($"Enlace com o Módulo 3 caiu: {motivo}; reconectando a cada {_config.IntervaloReconexaoMs} ms");
        }
    }
}
