using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Filtros.Core.Condicoes;
using Filtros.Core.Registro;
using Filtros.Net;
using Filtros.Net.Desempenho;
using Filtros.Net.Recepcao;
using Filtros.Net.Saida;
using Filtros.Net.Tempo;

namespace Filtros.Tests;

/// <summary>Peças que a interface usa: NTP (req. 3.6), speedup (T15) e o instantâneo do Evento 6.</summary>
public class InterfaceSuporteTests
{
    [Fact]
    public void Formula_do_desvio_sntp()
    {
        var t1 = new DateTime(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);
        // Servidor 250 ms adiantado, 20 ms de ida e 20 ms de volta, 1 ms de processamento.
        var t2 = t1.AddMilliseconds(20 + 250);
        var t3 = t2.AddMilliseconds(1);
        var t4 = t1.AddMilliseconds(41);

        Assert.Equal(250, VerificadorNtp.DesvioServidorMenosLocalMs(t1, t2, t3, t4), 3);
    }

    [Theory]
    [InlineData(0, EstadoNtp.Sincronizado)]
    [InlineData(-30, EstadoNtp.Sincronizado)]
    [InlineData(500, EstadoNtp.Dessincronizado)]
    public void Verificador_contra_servidor_ntp_local(int adiantamentoServidorMs, EstadoNtp esperado)
    {
        using var servidor = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var porta = ((IPEndPoint)servidor.Client.LocalEndPoint!).Port;
        var thread = new Thread(() =>
        {
            IPEndPoint? cliente = null;
            var pedido = servidor.Receive(ref cliente);
            var resposta = new byte[48];
            resposta[0] = 0x1C; // versão 3, modo servidor
            var agora = DateTime.UtcNow.AddMilliseconds(adiantamentoServidorMs);
            EscreveTempo(resposta.AsSpan(32), agora);
            EscreveTempo(resposta.AsSpan(40), agora);
            pedido.AsSpan(40, 8).CopyTo(resposta.AsSpan(24));
            servidor.Send(resposta, resposta.Length, cliente);
        }) { IsBackground = true };
        thread.Start();

        using var v = new VerificadorNtp($"127.0.0.1:{porta}", new RegistroLog());
        var estado = v.ConsultaAgora();

        Assert.Equal(esperado, estado);
        Assert.InRange(-v.DesvioMs, adiantamentoServidorMs - 20, adiantamentoServidorMs + 20); // DesvioMs: local − servidor
        Assert.True(thread.Join(2000));
    }

    [Fact]
    public void Servidor_ntp_que_nao_responde()
    {
        using var mudo = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)); // recebe e não responde
        var porta = ((IPEndPoint)mudo.Client.LocalEndPoint!).Port;
        using var v = new VerificadorNtp($"127.0.0.1:{porta}", new RegistroLog());

        Assert.Equal(EstadoNtp.SemResposta, v.ConsultaAgora());
    }

    [Fact]
    public void Verificador_sem_servidor_fica_desligado()
    {
        using var v = new VerificadorNtp(null, new RegistroLog());
        v.Inicia();

        Assert.Equal(EstadoNtp.Desligado, v.Estado);
    }

    [Fact]
    public void Speedup_mede_os_dois_modos()
    {
        var expressoes = BancadaSpeedup.CondicoesPadrao.Select(t => ValidadorCondicao.Valida(t).Expressao!).ToList();

        var r = BancadaSpeedup.Mede(expressoes, quantidadePacotes: 20_000);

        Assert.Equal(10, r.Condicoes);
        Assert.Equal(20_000, r.Pacotes);
        Assert.True(r.UmaThread > TimeSpan.Zero && r.NThreads > TimeSpan.Zero);
        Assert.True(r.Speedup > 0);
    }

    [Fact]
    public void Instantaneo_do_modulo_para_a_interface()
    {
        using var m = new Modulo4(new ConfiguracaoModulo4
        {
            Recepcao = new ConfiguracaoRecepcao { Endereco = IPAddress.Loopback, Porta = 0 },
            EmissorM3 = new ConfiguracaoEmissorM3 { Porta = 1 }, // ninguém escuta: enlace desconectado
        });
        m.Inicia();
        m.Gerencia.Cadastra("ia > 15 && idMU == 3");
        var relogio = Stopwatch.StartNew();
        while (m.Servidor.Estado != EstadoServidor.Escutando && relogio.ElapsedMilliseconds < 2000)
        {
            Thread.Sleep(10);
        }

        var s = m.Instantaneo();

        Assert.Equal(EstadoServidor.Escutando, s.Servidor);
        Assert.NotEqual(EstadoEnlace.Conectado, s.Enlace);
        Assert.Equal(EstadoNtp.Desligado, s.Ntp);
        Assert.Equal("ia > 15 && idMU == 3", s.Condicoes.Single().Descricao);
        Assert.Equal(1024, s.FilaSaidaCapacidade);
    }

    private static readonly DateTime EpocaNtp = new(1900, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private static void EscreveTempo(Span<byte> b, DateTime t)
    {
        var total = (t - EpocaNtp).Ticks;
        BinaryPrimitives.WriteUInt32BigEndian(b, (uint)(total / TimeSpan.TicksPerSecond));
        BinaryPrimitives.WriteUInt32BigEndian(b[4..], (uint)(total % TimeSpan.TicksPerSecond * 4294967296.0 / TimeSpan.TicksPerSecond));
    }

    private static DateTime LeTempo(ReadOnlySpan<byte> b) =>
        EpocaNtp.AddTicks((long)BinaryPrimitives.ReadUInt32BigEndian(b) * TimeSpan.TicksPerSecond
                          + (long)(BinaryPrimitives.ReadUInt32BigEndian(b[4..]) * (double)TimeSpan.TicksPerSecond / 4294967296.0));
}
