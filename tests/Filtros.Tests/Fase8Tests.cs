using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Filtros.Net;
using Filtros.Net.Condicoes;
using Filtros.Net.Recepcao;
using Filtros.Net.Saida;
using Filtros.Tests.Recepcao;

namespace Filtros.Tests;

/// <summary>Persistência e contingência UDP (TR-04 v1.2, req. 2.15 e 2.16; teste T13).</summary>
public sealed class Fase8Tests : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "modulo4-testes-" + Guid.NewGuid().ToString("N"));

    private string Arquivo => Path.Combine(_pasta, "condicoes.json");

    public void Dispose()
    {
        if (Directory.Exists(_pasta))
        {
            Directory.Delete(_pasta, recursive: true);
        }
    }

    [Fact]
    public void T13_condicoes_voltam_ativas_com_ids_novos_sem_colisao()
    {
        using (var m = NovoModulo())
        {
            m.Inicia();
            m.Gerencia.Cadastra("ia > 15 && idMU == 3");
            m.Gerencia.Cadastra("estado == \"ABERTA\"", ["102/1"], intervaloMinimoMs: 250);
            m.Gerencia.Cadastra("IA > 300");
            m.Gerencia.Remove(1);
            Assert.True(m.Para(TimeSpan.FromSeconds(2)));
        }

        using var reiniciado = NovoModulo();
        reiniciado.Inicia();

        var c = reiniciado.Gerencia.Condicoes;
        Assert.Equal(["estado == \"ABERTA\"", "ia > 300"], c.Select(x => x.Descricao));
        Assert.Equal([4, 5], c.Select(x => x.Id));                 // depois do maior já usado (3)
        Assert.All(c, x => Assert.Equal(EstadoCondicao.Ativa, x.Estado));
        Assert.Equal(["102/1"], c[0].Expressao.TiposAplicaveis);    // tipos declarados preservados
        Assert.Equal(250, c[0].IntervaloMinimoMs);
        Assert.Equal(6, reiniciado.Gerencia.Cadastra("ib > 1").Condicao!.Id);
    }

    [Fact]
    public void Remocao_e_gravada_na_hora_sem_esperar_o_encerramento()
    {
        using var m = NovoModulo();
        m.Inicia();
        m.Gerencia.Cadastra("ia > 15");
        m.Gerencia.Cadastra("ib > 15");
        m.Gerencia.Remove(1);

        var gravado = m.Arquivo!.Le()!;

        Assert.Equal(["ib > 15"], gravado.Condicoes.Select(x => x.Texto));
        Assert.Equal(2, gravado.UltimoId);
    }

    [Fact]
    public void Arquivo_corrompido_nao_impede_a_partida()
    {
        Directory.CreateDirectory(_pasta);
        File.WriteAllText(Arquivo, "{ isto não é json");

        using var m = NovoModulo();
        m.Inicia();

        Assert.Empty(m.Gerencia.Condicoes);
        Assert.Contains(m.Log.Drena(), e => e.Mensagem.Contains("ilegível", StringComparison.Ordinal));
        Assert.Equal(1, m.Gerencia.Cadastra("ia > 1").Condicao!.Id);
    }

    [Fact]
    public void T13_datagrama_udp_passa_pelo_mesmo_evento_1()
    {
        using var m = NovoModulo(udp: true);
        m.Inicia();
        var condicao = m.Gerencia.Cadastra("ia > 15 && idMU == 3", intervaloMinimoMs: 0).Condicao!;
        using var udp = new UdpClient();
        udp.Connect(IPAddress.Loopback, m.Udp!.PortaEfetiva);

        Envia(udp, LinhasContrato.P991(3, 10, ia: 20));
        Envia(udp, LinhasContrato.P991(3, 10, ia: 20));                 // repetido
        Envia(udp, LinhasContrato.P991(3, 11, ia: 20) + "\n");          // com o "\n" do NDJSON
        Envia(udp, """{"tipo":"99/1","versao":1""");                    // truncado

        Espera(() => m.Udp.Datagramas == 4 && condicao.Avaliados == 2);
        var s = m.Contadores.Instantaneo();
        Assert.Equal(2, s.RecebidosTotal);
        Assert.Equal(1, s.Duplicados);
        Assert.Equal(1, s.DescartadosInvalidos);
        Assert.Equal(2, s.OcorrenciasTotal);
        Assert.Equal(EstadoEmissor.Ativo, m.Emissores.Todos.Single().Estado);
    }

    private Modulo4 NovoModulo(bool udp = false) => new(new ConfiguracaoModulo4
    {
        Recepcao = new ConfiguracaoRecepcao { Endereco = IPAddress.Loopback, Porta = 0 },
        EmissorM3 = new ConfiguracaoEmissorM3 { Porta = 1 },
        ArquivoCondicoes = Arquivo,
        Udp = udp,
    });

    private static void Envia(UdpClient udp, string linha)
    {
        var dados = Encoding.UTF8.GetBytes(linha);
        udp.Send(dados, dados.Length);
    }

    private static void Espera(Func<bool> condicao, int limiteMs = 3000)
    {
        var relogio = Stopwatch.StartNew();
        while (!condicao())
        {
            Assert.True(relogio.ElapsedMilliseconds < limiteMs, $"Condição não atendida em {limiteMs} ms.");
            Thread.Sleep(5);
        }
    }
}
