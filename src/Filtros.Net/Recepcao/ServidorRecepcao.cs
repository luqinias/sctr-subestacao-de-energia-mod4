using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Filtros.Core.Registro;

namespace Filtros.Net.Recepcao;

/// <summary>Estado do servidor na porta 5400 (painel ❶ do TR).</summary>
public enum EstadoServidor
{
    Parado,
    Escutando,
    Erro,
    Encerrado,
}

/// <summary>
/// Servidor TCP do Módulo 4 na porta 5400 (TR-04 v1.2, req. 2.1, 1.3, 1.6 e 1.8). Threads:
/// <list type="bullet">
/// <item><b>Aceitadora</b> (1): abre a porta (nova tentativa a cada 500 ms se ocupada), aceita conexões e cria
/// um receptor por conexão.</item>
/// <item><b>Receptor</b> (1 por conexão, até 22): lê linhas NDJSON e executa o Evento 1.</item>
/// <item><b>Watchdog</b> (1): a cada 500 ms marca conexões e emissores ATRASADOS (2 s) ou PERDIDOS (3 s) e
/// fecha o socket da conexão perdida, o que destrava o receptor (Evento 5).</item>
/// </list>
/// </summary>
public sealed class ServidorRecepcao : IDisposable
{
    private readonly ConfiguracaoRecepcao _config;
    private readonly ProcessadorRecepcao _processador;
    private readonly RegistroEmissores _emissores;
    private readonly RegistroLog _log;
    private readonly CancellationTokenSource _cancelamento = new();
    private readonly object _lockConexoes = new();
    private readonly List<Conexao> _conexoes = [];
    private Thread? _aceitadora;
    private Thread? _watchdog;
    private TcpListener? _listener;
    private int _proximoIdConexao;
    private int _estado;
    private int _portaEfetiva;

    public ServidorRecepcao(ConfiguracaoRecepcao config, ProcessadorRecepcao processador, RegistroEmissores emissores, RegistroLog log)
    {
        _config = config;
        _processador = processador;
        _emissores = emissores;
        _log = log;
    }

    public EstadoServidor Estado => (EstadoServidor)Volatile.Read(ref _estado);

    /// <summary>Porta em uso (útil quando a configuração pede 0).</summary>
    public int PortaEfetiva => Volatile.Read(ref _portaEfetiva);

    /// <summary>Mensagem do último erro ao abrir a porta, para a interface.</summary>
    public string? UltimoErro { get; private set; }

    /// <summary>Cópia da lista de conexões (inclui as encerradas recentemente).</summary>
    public IReadOnlyList<Conexao> Conexoes
    {
        get
        {
            lock (_lockConexoes)
            {
                return _conexoes.ToArray();
            }
        }
    }

    public void Inicia()
    {
        if (_aceitadora is not null)
        {
            throw new InvalidOperationException("O servidor já foi iniciado.");
        }

        _aceitadora = new Thread(LacoAceitadora) { IsBackground = true, Name = "Aceitadora 5400" };
        _watchdog = new Thread(LacoWatchdog) { IsBackground = true, Name = "Watchdog" };
        _aceitadora.Start();
        _watchdog.Start();
    }

    /// <summary>
    /// Encerramento ordenado (TR req. 1.8): para a aceitação, fecha os sockets e faz Join em todas as threads.
    /// Devolve falso se alguma thread não terminou no prazo.
    /// </summary>
    public bool Para(TimeSpan prazo)
    {
        _cancelamento.Cancel();
        _listener?.Stop(); // destrava o AcceptTcpClient
        foreach (var c in Conexoes)
        {
            c.FechaSocket(); // destrava as leituras
        }

        var limite = Stopwatch.StartNew();
        var ok = true;
        foreach (var t in new[] { _aceitadora, _watchdog }.Concat(Conexoes.Select(c => c.Thread)))
        {
            if (t is null)
            {
                continue;
            }

            var resta = prazo - limite.Elapsed;
            ok &= t.Join(resta > TimeSpan.Zero ? resta : TimeSpan.Zero);
        }

        // FSM Servidor: ESCUTANDO | ERRO → ENCERRADO (encerramento ordenado, Join das threads)
        Volatile.Write(ref _estado, (int)EstadoServidor.Encerrado);
        return ok;
    }

    public void Dispose()
    {
        if (Estado != EstadoServidor.Encerrado)
        {
            Para(TimeSpan.FromSeconds(2));
        }

        _cancelamento.Dispose();
    }

    // ------------------------------------------------------------------ aceitadora

    private void LacoAceitadora()
    {
        var token = _cancelamento.Token;
        if (!AbrePorta(token))
        {
            return;
        }

        while (!token.IsCancellationRequested)
        {
            TcpClient cliente;
            try
            {
                cliente = _listener!.AcceptTcpClient();
            }
            catch (SocketException) when (token.IsCancellationRequested)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (InvalidOperationException)
            {
                break;
            }
            catch (SocketException e)
            {
                _log.Erro($"Falha ao aceitar conexão: {e.Message}");
                continue;
            }

            cliente.NoDelay = true; // TCP_NODELAY (contrato)
            var conexao = new Conexao(Interlocked.Increment(ref _proximoIdConexao), cliente);
            var receptor = new Thread(() => LacoReceptor(conexao))
            {
                IsBackground = true,
                Name = $"Receptor #{conexao.Id}",
            };
            conexao.Thread = receptor;
            lock (_lockConexoes)
            {
                _conexoes.Add(conexao);
            }

            _log.Info($"Conexão #{conexao.Id} aceita de {conexao.EndpointRemoto}");
            receptor.Start();
        }
    }

    /// <summary>Abre a porta; se ocupada, mostra o erro e tenta de novo a cada 500 ms (TR req. 1.6, T14).</summary>
    private bool AbrePorta(CancellationToken token)
    {
        var avisou = false;
        while (!token.IsCancellationRequested)
        {
            var listener = new TcpListener(_config.Endereco, _config.Porta);
            try
            {
                listener.Server.ExclusiveAddressUse = true;
                listener.Start(backlog: 64);
                _listener = listener;
                Volatile.Write(ref _portaEfetiva, ((IPEndPoint)listener.LocalEndpoint).Port);
                UltimoErro = null;
                // FSM Servidor: PARADO | ERRO → ESCUTANDO (porta aberta)
                Volatile.Write(ref _estado, (int)EstadoServidor.Escutando);
                _log.Info($"Servidor escutando em {_config.Endereco}:{PortaEfetiva}");
                return true;
            }
            catch (SocketException e)
            {
                listener.Stop();
                UltimoErro = $"Porta {_config.Porta} indisponível: {e.Message}";
                // FSM Servidor: PARADO → ERRO (porta ocupada; nova tentativa a cada 500 ms)
                Volatile.Write(ref _estado, (int)EstadoServidor.Erro);
                if (!avisou)
                {
                    _log.Erro(UltimoErro + $"; nova tentativa a cada {_config.IntervaloNovaTentativaMs} ms");
                    avisou = true;
                }

                token.WaitHandle.WaitOne(_config.IntervaloNovaTentativaMs);
            }
        }

        return false;
    }

    // ------------------------------------------------------------------ receptor (1 por conexão)

    private void LacoReceptor(Conexao conexao)
    {
        conexao.IdThread = Environment.CurrentManagedThreadId;
        var motivo = "conexão fechada pelo emissor";
        try
        {
            var leitor = new LeitorLinhas(conexao.Cliente.GetStream(), _config.TamanhoMaximoLinhaBytes);
            while (!_cancelamento.IsCancellationRequested)
            {
                var resultado = leitor.Proxima(out var linha);
                var agora = Stopwatch.GetTimestamp(); // t0 do Evento 1
                conexao.AtualizaBytes(leitor.BytesLidos);
                if (resultado == ResultadoLeitura.Fim)
                {
                    break;
                }

                // Qualquer linha completa mantém a conexão viva; o emissor só é renovado por pacote válido.
                conexao.RenovaVivacidade(agora);

                if (resultado == ResultadoLeitura.LinhaGrande)
                {
                    _processador.LinhaGrande(conexao, _config.TamanhoMaximoLinhaBytes);
                    continue;
                }

                _processador.Processa(linha, conexao, agora);
            }
        }
        catch (IOException)
        {
            motivo = conexao.Estado == EstadoConexao.Perdida ? "3 s sem pacotes" : "erro de leitura";
        }
        catch (ObjectDisposedException)
        {
            motivo = conexao.Estado == EstadoConexao.Perdida ? "3 s sem pacotes" : "socket fechado";
        }
#pragma warning disable CA1031 // Uma falha inesperada encerra só esta conexão, nunca o módulo (TR req. 1.1).
        catch (Exception e)
#pragma warning restore CA1031
        {
            motivo = "falha inesperada: " + e.Message;
            _log.Erro($"Receptor da conexão #{conexao.Id}: {e}");
        }

        // FIN/RST ou watchdog: PERDIDA → libera recursos → ENCERRADA (TR Tabela 2.4.2.3).
        conexao.MarcaPerdida();
        conexao.FechaSocket();
        conexao.MarcaEncerrada(Stopwatch.GetTimestamp());
        MarcaEmissoresPerdidos(conexao);
        if (!_cancelamento.IsCancellationRequested)
        {
            _log.Aviso($"Conexão #{conexao.Id} ({conexao.EndpointRemoto}) encerrada: {motivo}");
        }
    }

    private static void MarcaEmissoresPerdidos(Conexao conexao)
    {
        foreach (var e in conexao.Emissores)
        {
            // Só se o emissor não reapareceu por outra conexão.
            if (e.IdConexao == conexao.Id)
            {
                // FSM Emissor: ATIVO | ATRASADO → PERDIDO (a conexão que o trazia caiu)
                e.Estado = EstadoEmissor.Perdido;
            }
        }
    }

    // ------------------------------------------------------------------ watchdog (Evento 5)

    private void LacoWatchdog()
    {
        var token = _cancelamento.Token;
        var atrasada = Stopwatch.Frequency * _config.LimiteAtrasadaMs / 1000;
        var perdida = Stopwatch.Frequency * _config.LimitePerdidaMs / 1000;
        var retencao = Stopwatch.Frequency * _config.RetencaoEncerradasMs / 1000;

        while (!token.WaitHandle.WaitOne(_config.PeriodoWatchdogMs))
        {
            try
            {
                VerificaVivacidade(atrasada, perdida, retencao);
            }
#pragma warning disable CA1031 // O watchdog não pode morrer: registra e tenta de novo no próximo período.
            catch (Exception e)
#pragma warning restore CA1031
            {
                _log.Erro($"Watchdog: {e.Message}");
            }
        }
    }

    private void VerificaVivacidade(long atrasada, long perdida, long retencao)
    {
        var agora = Stopwatch.GetTimestamp();
        foreach (var c in Conexoes)
        {
            var estado = c.Estado;
            if (estado == EstadoConexao.Encerrada)
            {
                continue;
            }

            var idade = agora - c.UltimoVistoTicks;
            if (idade >= perdida)
            {
                // FSM Conexão: ATRASADA → PERDIDA (watchdog: 3 s sem linha)
                if (c.MarcaPerdida())
                {
                    _log.Aviso($"Conexão #{c.Id} ({c.EndpointRemoto}) PERDIDA: {_config.LimitePerdidaMs / 1000.0:0.#} s sem pacotes");
                    c.FechaSocket(); // destrava o receptor, que libera a thread
                }
            }
            else if (idade >= atrasada && estado == EstadoConexao.Ativa)
            {
                // FSM Conexão: ATIVA → ATRASADA (watchdog: 2 s sem linha)
                c.TrocaEstado(EstadoConexao.Ativa, EstadoConexao.Atrasada);
            }
        }

        foreach (var e in _emissores.Todos)
        {
            if (e.Estado == EstadoEmissor.Perdido)
            {
                continue;
            }

            var idade = agora - e.UltimoVistoTicks;
            // FSM Emissor: ATIVO → ATRASADO (2 s sem pacote válido) → PERDIDO (3 s)
            e.Estado = idade >= perdida ? EstadoEmissor.Perdido
                : idade >= atrasada ? EstadoEmissor.Atrasado
                : EstadoEmissor.Ativo;
        }

        lock (_lockConexoes)
        {
            _conexoes.RemoveAll(c => c.Estado == EstadoConexao.Encerrada && agora - c.EncerradaTicks >= retencao);
        }
    }
}
