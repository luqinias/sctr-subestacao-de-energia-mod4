using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Filtros.Net;
using Filtros.Net.Recepcao;
using Filtros.Net.Saida;
using Filtros.Tests.Recepcao;
using Filtros.Tests.Saida;

namespace Filtros.Tests;

/// <summary>Módulo montado, de ponta a ponta: emissores → 5400 → condições → 5300 (TR-04 v1.2, cenários 2 e 3; T12 e T16).</summary>
public sealed class Modulo4Tests : IDisposable
{
    private readonly MockModulo3 _mock = new();
    private readonly Modulo4 _modulo;

    public Modulo4Tests()
    {
        _modulo = new Modulo4(new ConfiguracaoModulo4
        {
            Recepcao = new ConfiguracaoRecepcao { Endereco = IPAddress.Loopback, Porta = 0 },
            EmissorM3 = new ConfiguracaoEmissorM3 { Porta = _mock.Porta },
        });
        _modulo.Inicia();
        Espera(() => _modulo.Servidor.Estado == EstadoServidor.Escutando && _modulo.EmissorM3.Estado == EstadoEnlace.Conectado);
    }

    public void Dispose()
    {
        _modulo.Dispose();
        _mock.Dispose();
    }

    [Fact]
    public async Task Cenario_2_condicao_atendida_chega_ao_modulo_3()
    {
        var c = _modulo.Gerencia.Cadastra("ia > 15 && idMU == 3").Condicao!;
        using var mu = await Conecta();

        await Envia(mu, LinhasContrato.P991(3, 4530, ia: 18));

        Espera(() => _mock.DoTipo("104/1").Count == 1);
        var p = _mock.DoTipo("104/1")[0].Pacote;
        Assert.Equal(c.Id, p.GetProperty("idCondicao").GetInt32());
        Assert.Equal("ia > 15 && idMU == 3", p.GetProperty("descricao").GetString());
        Assert.Equal("99/1", p.GetProperty("tipoDisparo").GetString());
        Assert.Equal("1", p.GetProperty("moduloDisparo").GetString());
        Assert.Equal(3, p.GetProperty("idOrigemDisparo").GetInt32());
        Assert.Equal(4530, p.GetProperty("seqDisparo").GetInt64());
        Assert.NotNull(_modulo.LatenciaEnvio.PercentilMs(99));
    }

    [Fact]
    public async Task T12_e_T16_contadores_e_relatorio_coerentes_sob_carga()
    {
        _modulo.Gerencia.Cadastra("ia > 15", intervaloMinimoMs: 100);
        _modulo.Gerencia.Cadastra("ia > 15 && idMU == 3", intervaloMinimoMs: 0);
        _modulo.Gerencia.Cadastra("estado == \"ABERTA\"");

        // 10 MUs (ia 20 nos ímpares, 10 nos pares) e 2 chaves, 500 pacotes cada, em paralelo.
        await Task.WhenAll(Enumerable.Range(1, 12).Select(async id =>
        {
            using var c = await Conecta();
            var texto = new StringBuilder();
            for (var seq = 1; seq <= 500; seq++)
            {
                texto.Append(id <= 10
                    ? LinhasContrato.P991(id, seq, ia: id % 2 == 1 ? 20 : 10)
                    : $$"""{"tipo":"102/1","versao":1,"modulo":"6","idOrigem":{{id}},"seq":{{seq}},"ts":1,"idChave":{{id}},"idAtivo":"A","idMU":{{id}},"estado":"ABERTA","modo":"NORMAL"}""").Append('\n');
            }

            await c.GetStream().WriteAsync(Encoding.UTF8.GetBytes(texto.ToString()));
            Espera(() => _modulo.Contadores.Instantaneo().RecebidosTotal >= 12 * 500);
        }));

        // Cálculo offline: cond 1 = 5 MUs ímpares × 500; cond 2 = MU 3 × 500; cond 3 = 2 chaves × 500.
        Espera(() => _modulo.Contadores.Instantaneo().OcorrenciasTotal == 2500 + 500 + 1000);
        Espera(() => _modulo.FilaSaida.Quantidade == 0);
        var s = _modulo.Contadores.Instantaneo();
        Assert.Equal(6000, s.RecebidosTotal);
        Assert.Equal(2500, s.OcorrenciasPorCondicao[1]);
        Assert.Equal(500, s.OcorrenciasPorCondicao[2]);
        Assert.Equal(1000, s.OcorrenciasPorCondicao[3]);
        Assert.Equal(s.OcorrenciasTotal, s.OcorrenciasPorIED.Values.Sum());                                    // invariante (i)
        Assert.Equal(s.OcorrenciasTotal, s.Enviados104 + s.Suprimidos104 + s.DescartadosFilaSaida);         // invariante (ii)

        // O próximo 104/2 traz os mesmos totais.
        var ultimo = _mock.DoTipo("104/2").Count;
        Espera(() => _mock.DoTipo("104/2").Count > ultimo);
        var rel = _mock.DoTipo("104/2")[^1].Pacote;
        Assert.Equal(6000, rel.GetProperty("pacotesRecebidos").GetInt64());
        Assert.Equal(4000, rel.GetProperty("totalOcorrencias").GetInt64());
        Assert.Equal(4000, rel.GetProperty("porIED").EnumerateArray().Sum(i => i.GetProperty("ocorrencias").GetInt64()));
        Assert.Equal(3, rel.GetProperty("condicoes").GetArrayLength());
    }

    [Fact]
    public void Encerramento_ordenado_do_modulo()
    {
        _modulo.Gerencia.Cadastra("ia > 15");
        var relogio = Stopwatch.StartNew();

        Assert.True(_modulo.Para(TimeSpan.FromSeconds(2)));
        Assert.True(relogio.Elapsed < TimeSpan.FromSeconds(2));
    }

    private async Task<TcpClient> Conecta()
    {
        var c = new TcpClient { NoDelay = true };
        await c.ConnectAsync(IPAddress.Loopback, _modulo.Servidor.PortaEfetiva);
        return c;
    }

    private static Task Envia(TcpClient c, string linha) => c.GetStream().WriteAsync(Encoding.UTF8.GetBytes(linha + "\n")).AsTask();

    private static void Espera(Func<bool> condicao, int limiteMs = 5000)
    {
        var relogio = Stopwatch.StartNew();
        while (!condicao())
        {
            Assert.True(relogio.ElapsedMilliseconds < limiteMs, $"Condição não atendida em {limiteMs} ms.");
            Thread.Sleep(5);
        }
    }
}
