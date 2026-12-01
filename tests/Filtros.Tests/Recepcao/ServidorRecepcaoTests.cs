using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Filtros.Core.Estatistica;
using Filtros.Core.Registro;
using Filtros.Net.Recepcao;

namespace Filtros.Tests.Recepcao;

/// <summary>Recepção com sockets reais em uma porta livre (TR-04 v1.2, testes T1, T3, T9, T13 e T14).</summary>
public sealed class ServidorRecepcaoTests : IDisposable
{
    private readonly Contadores _contadores = new();
    private readonly RegistroEmissores _emissores = new();
    private readonly RegistroLog _log = new(capacidade: 100_000);
    private readonly ServidorRecepcao _servidor;

    public ServidorRecepcaoTests()
    {
        var config = new ConfiguracaoRecepcao { Endereco = IPAddress.Loopback, Porta = 0 };
        var proc = new ProcessadorRecepcao(_contadores, _emissores, _log);
        _servidor = new ServidorRecepcao(config, proc, _emissores, _log);
        _servidor.Inicia();
        Espera(() => _servidor.Estado == EstadoServidor.Escutando, 2000);
    }

    public void Dispose() => _servidor.Dispose();

    [Fact]
    public async Task T1_22_conexoes_simultaneas_sem_perda()
    {
        const int conexoes = 22;
        const int porConexao = 2000;
        var clientes = await Task.WhenAll(Enumerable.Range(1, conexoes).Select(async id =>
        {
            var c = await Conecta();
            var texto = new StringBuilder();
            for (var seq = 1; seq <= porConexao; seq++)
            {
                texto.Append(LinhasContrato.P991(id, seq)).Append('\n');
            }

            await c.GetStream().WriteAsync(Encoding.UTF8.GetBytes(texto.ToString()));
            return c;
        }));

        Espera(() => _contadores.Instantaneo().RecebidosTotal == conexoes * porConexao, 10_000);
        var lista = _servidor.Conexoes;
        Assert.Equal(conexoes, lista.Count(c => c.Estado == EstadoConexao.Ativa));
        Assert.Equal(conexoes, lista.Select(c => c.IdThread).Distinct().Count()); // uma thread por conexão
        Assert.All(_emissores.Todos, e => Assert.Equal(0, e.PacotesPerdidos));
        foreach (var c in clientes)
        {
            c.Dispose();
        }
    }

    [Fact]
    public async Task T3_lixo_na_conexao_nao_a_derruba()
    {
        using var c = await Conecta();
        var s = c.GetStream();
        await Envia(s, LinhasContrato.P991(1, 1));
        await s.WriteAsync(Encoding.UTF8.GetBytes("{\"tipo\":\"99/1\",\"ver\n"));
        await s.WriteAsync(new byte[] { 0x7B, 0xFF, 0xFE, 0x7D, 0x0A }); // UTF-8 inválido
        await s.WriteAsync(Encoding.UTF8.GetBytes(new string('x', 70 * 1024) + "\n"));
        await Envia(s, LinhasContrato.P991(1, 2));

        Espera(() => _contadores.Instantaneo().RecebidosTotal == 2, 3000);
        Assert.Equal(3, _contadores.Instantaneo().DescartadosInvalidos);
        Assert.Equal(EstadoConexao.Ativa, _servidor.Conexoes.Single().Estado);
        Assert.Equal(3, _servidor.Conexoes.Single().LinhasInvalidas);
    }

    [Fact]
    public async Task T9_emissor_sem_pacotes_e_perdido_em_ate_3_5_s()
    {
        using var c = await Conecta();
        await Envia(c.GetStream(), LinhasContrato.HB("1", 7, 1));
        Espera(() => _contadores.Instantaneo().RecebidosTotal == 1, 2000);
        var relogio = Stopwatch.StartNew();

        Espera(() => _servidor.Conexoes.Single().Estado == EstadoConexao.Atrasada, 3000);
        Assert.InRange(relogio.ElapsedMilliseconds, 1400, 3000);
        Espera(() => _servidor.Conexoes.Single().Estado == EstadoConexao.Encerrada, 3000);
        Assert.InRange(relogio.ElapsedMilliseconds, 2400, 3500);

        var conexao = _servidor.Conexoes.Single();
        Assert.True(conexao.Thread!.Join(1000)); // thread liberada
        Assert.Equal(EstadoEmissor.Perdido, _emissores.Todos.Single().Estado);
    }

    [Fact]
    public async Task T3_so_linhas_invalidas_por_mais_de_3_s_nao_fecham_a_conexao()
    {
        // Como o invalidos.py do kit do Módulo 3: um válido e depois só lixo, a cada 0,5 s, por 4 s.
        using var c = await Conecta();
        await Envia(c.GetStream(), LinhasContrato.P991(9, 1));
        Espera(() => _contadores.Instantaneo().RecebidosTotal == 1, 2000);
        for (var i = 0; i < 8; i++)
        {
            await Task.Delay(500);
            await Envia(c.GetStream(), "ola mundo");
        }

        var conexao = _servidor.Conexoes.Single();
        Assert.NotEqual(EstadoConexao.Perdida, conexao.Estado);
        Assert.NotEqual(EstadoConexao.Encerrada, conexao.Estado);
        Assert.Equal(EstadoEmissor.Perdido, _emissores.Todos.Single().Estado); // emissor: só pacote válido conta

        await Envia(c.GetStream(), LinhasContrato.P991(9, 2));
        Espera(() => _contadores.Instantaneo().RecebidosTotal == 2, 2000);
        Assert.Equal(8, _contadores.Instantaneo().DescartadosInvalidos);
    }

    [Fact]
    public async Task Conexao_fechada_pelo_emissor_libera_a_thread()
    {
        var c = await Conecta();
        await Envia(c.GetStream(), LinhasContrato.HB("6", 3, 1));
        Espera(() => _contadores.Instantaneo().RecebidosTotal == 1, 2000);

        c.Dispose();

        Espera(() => _servidor.Conexoes.Single().Estado == EstadoConexao.Encerrada, 2000);
        Assert.True(_servidor.Conexoes.Single().Thread!.Join(1000));
        Assert.Equal(EstadoEmissor.Perdido, _emissores.Todos.Single().Estado);
    }

    [Fact]
    public async Task Heartbeat_mantem_a_conexao_viva()
    {
        using var c = await Conecta();
        for (var seq = 1; seq <= 5; seq++)
        {
            await Envia(c.GetStream(), LinhasContrato.HB("2", 1, seq));
            await Task.Delay(1000);
        }

        Assert.Equal(EstadoConexao.Ativa, _servidor.Conexoes.Single().Estado);
        Assert.Equal(EstadoEmissor.Ativo, _emissores.Todos.Single().Estado);
    }

    [Fact]
    public async Task T13_encerramento_ordenado_sob_carga()
    {
        var clientes = await Task.WhenAll(Enumerable.Range(1, 10).Select(_ => Conecta()));
        using var parar = new CancellationTokenSource();
        var envios = clientes.Select((c, i) => Task.Run(async () =>
        {
            long seq = 0;
            try
            {
                while (!parar.IsCancellationRequested)
                {
                    await Envia(c.GetStream(), LinhasContrato.P991(i + 1, ++seq));
                }
            }
            catch (IOException)
            {
                // o servidor fechou a conexão
            }
        })).ToArray();
        await Task.Delay(500);

        var relogio = Stopwatch.StartNew();
        Assert.True(_servidor.Para(TimeSpan.FromSeconds(2)));
        Assert.True(relogio.Elapsed < TimeSpan.FromSeconds(2));
        Assert.Equal(EstadoServidor.Encerrado, _servidor.Estado);

        parar.Cancel();
        await Task.WhenAll(envios);
        foreach (var c in clientes)
        {
            c.Dispose();
        }
    }

    [Fact]
    public void T14_porta_ocupada_tenta_de_novo_e_abre_quando_libera()
    {
        var ocupante = new TcpListener(IPAddress.Loopback, 0);
        ocupante.Start();
        var porta = ((IPEndPoint)ocupante.LocalEndpoint).Port;
        var log = new RegistroLog();
        var config = new ConfiguracaoRecepcao { Endereco = IPAddress.Loopback, Porta = porta };
        using var servidor = new ServidorRecepcao(config, new ProcessadorRecepcao(new Contadores(), new RegistroEmissores(), log), new RegistroEmissores(), log);

        servidor.Inicia();
        Espera(() => servidor.Estado == EstadoServidor.Erro, 2000);
        Assert.NotNull(servidor.UltimoErro);
        Thread.Sleep(1200); // várias tentativas, um único erro no log

        ocupante.Stop();

        Espera(() => servidor.Estado == EstadoServidor.Escutando, 2000);
        Assert.Equal(porta, servidor.PortaEfetiva);
        Assert.Single(log.Drena(), e => e.Nivel == NivelLog.Erro);
    }

    private async Task<TcpClient> Conecta()
    {
        var c = new TcpClient { NoDelay = true };
        await c.ConnectAsync(IPAddress.Loopback, _servidor.PortaEfetiva);
        return c;
    }

    private static Task Envia(NetworkStream s, string linha) => s.WriteAsync(Encoding.UTF8.GetBytes(linha + "\n")).AsTask();

    private static void Espera(Func<bool> condicao, int limiteMs)
    {
        var relogio = Stopwatch.StartNew();
        while (!condicao())
        {
            if (relogio.ElapsedMilliseconds > limiteMs)
            {
                throw new TimeoutException($"Condição não atendida em {limiteMs} ms.");
            }

            Thread.Sleep(10);
        }
    }
}
