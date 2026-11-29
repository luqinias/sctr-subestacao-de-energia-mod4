using System.Diagnostics;
using Filtros.Core.Concorrencia;
using Filtros.Core.Estatistica;
using Filtros.Core.Registro;
using Filtros.Core.Saida;
using Filtros.Net.Saida;

namespace Filtros.Tests.Saida;

/// <summary>Thread Emissor M3 (TR-04 v1.2, Eventos 4 e 7; testes T8, T11 e T16).</summary>
public sealed class EmissorModulo3Tests : IDisposable
{
    private readonly MockModulo3 _mock = new();
    private readonly Contadores _contadores = new();
    private readonly RegistroLog _log = new(capacidade: 10_000);
    private readonly FilaLimitada<Notificacao104> _fila = new(1024);
    private readonly EmissorModulo3 _emissor;

    public EmissorModulo3Tests()
    {
        var config = new ConfiguracaoEmissorM3 { Porta = _mock.Porta };
        _emissor = new EmissorModulo3(config, _fila, _contadores, _log, new HistogramaLatencia(),
            () => new DadosRelatorio(_contadores.Instantaneo(), [], 0, 0));
        _emissor.Inicia();
    }

    public void Dispose()
    {
        _emissor.Dispose();
        _mock.Dispose();
        _fila.Dispose();
    }

    [Fact]
    public void T8_e_T16_heartbeat_a_cada_1_s_e_104_2_a_cada_500_ms()
    {
        Thread.Sleep(3600);

        var hb = _mock.DoTipo("1/1");
        var rel = _mock.DoTipo("104/2");
        Assert.InRange(hb.Count, 3, 5);
        Assert.InRange(rel.Count, 6, 8);
        Assert.All(Intervalos(hb), i => Assert.True(i is >= 900 and <= 1100, $"intervalo do 1/1: {i:0} ms"));     // 1 s ± 100 ms
        Assert.All(Intervalos(rel), i => Assert.True(i is >= 450 and <= 550, $"intervalo do 104/2: {i:0} ms"));  // 500 ms ± 50 ms
        Assert.Equal(EstadoEnlace.Conectado, _emissor.Estado);
    }

    [Fact]
    public void T11_104_1_e_seq_unico_e_crescente()
    {
        Espera(() => _emissor.Estado == EstadoEnlace.Conectado);
        for (var i = 1; i <= 20; i++)
        {
            _fila.Publica(new Notificacao104(1, "ia > 15", "99/2", "1", 3, 4500 + i, Stopwatch.GetTimestamp()));
        }

        Espera(() => _mock.DoTipo("104/1").Count == 20);
        Thread.Sleep(1100);

        var todos = _mock.Recebidos.ToArray();
        Assert.Equal(Enumerable.Range(1, todos.Length).Select(i => (long)i), todos.Select(r => r.Seq)); // 104/1, 104/2 e 1/1
        var p = _mock.DoTipo("104/1")[0].Pacote;
        Assert.Equal("4", p.GetProperty("modulo").GetString());
        Assert.Equal(1, p.GetProperty("idOrigem").GetInt32());
        Assert.Equal(4501, p.GetProperty("seqDisparo").GetInt64());
        Assert.Equal(20, _contadores.Instantaneo().Enviados104);
    }

    [Fact]
    public void T8_queda_do_modulo_3_e_reconexao_sem_rajada_de_relatorios()
    {
        Espera(() => _emissor.Estado == EstadoEnlace.Conectado);
        Thread.Sleep(1200);

        _mock.Derruba();
        Espera(() => _emissor.Estado != EstadoEnlace.Conectado, 2000, "detectar a queda");
        var antes = _mock.Recebidos.Count;
        Thread.Sleep(2000); // fora do ar: relatórios só contados, 104/1 retidos na fila
        _fila.Publica(new Notificacao104(1, "ia > 15", "99/2", "1", 3, 1, Stopwatch.GetTimestamp()));
        var descartados = _contadores.Instantaneo().RelatoriosDescartados;
        Assert.True(descartados >= 3, $"relatórios descartados fora do ar: {descartados}");

        var volta = _mock.AgoraMs;
        _mock.Volta();
        Espera(() => _emissor.Estado == EstadoEnlace.Conectado, 2000, "reconectar");
        Espera(() => _mock.DoTipo("104/1").Count == 1, 2000, "receber o 104/1 retido"); // sai depois da reconexão
        var reconexaoMs = _mock.Recebidos.Skip(antes).First().ChegadaMs - volta;
        Assert.True(reconexaoMs <= 1000, $"reconectou em {reconexaoMs:0} ms"); // SC-006: até 1 s

        Thread.Sleep(1600);
        var depois = _mock.DoTipo("104/2").Where(r => r.ChegadaMs > volta).ToArray();
        Assert.All(Intervalos(depois), i => Assert.True(i >= 400, $"relatórios em rajada: {i:0} ms")); // sem acúmulo
        // Uma tentativa pode cair na fila de aceite no instante da queda; o que importa é ter reconectado.
        Assert.True(_mock.Conexoes >= 2, $"conexões: {_mock.Conexoes}");
    }

    private static IEnumerable<double> Intervalos(IReadOnlyList<Recebido> r) =>
        r.Zip(r.Skip(1), (a, b) => b.ChegadaMs - a.ChegadaMs);

    private static void Espera(Func<bool> condicao, int limiteMs = 3000, string oQue = "condição")
    {
        var relogio = Stopwatch.StartNew();
        while (!condicao())
        {
            Assert.True(relogio.ElapsedMilliseconds < limiteMs, $"Não conseguiu {oQue} em {limiteMs} ms.");
            Thread.Sleep(5);
        }
    }
}
