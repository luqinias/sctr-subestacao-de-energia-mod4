using System.Diagnostics;
using Filtros.Core.Condicoes;
using Filtros.Core.Pacotes;
using Filtros.Core.Registro;
using Filtros.Net.Condicoes;
using Filtros.Net.Monitoramento;
using Filtros.Net.Recepcao;
using Filtros.Tests.Recepcao;

namespace Filtros.Tests.Monitoramento;

/// <summary>Visão por módulo (A13) e registrador de perturbações (A16).</summary>
public sealed class MonitoramentoTests : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "modulo4-testes-registro", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_pasta, recursive: true);
        }
        catch (IOException)
        {
            // inclui DirectoryNotFoundException (nada foi gravado)
        }
    }

    [Fact]
    public void Monitor_organiza_por_modulo_e_mede_a_resposta_do_comando()
    {
        var m = new MonitorModulos(DestinoVazio.Instancia);
        var t = Stopwatch.GetTimestamp();
        foreach (var linha in LinhasContrato.UmDeCadaTipo().Where(l => !l.Contains("\"1/1\"", StringComparison.Ordinal)))
        {
            m.Publica(P(linha), t);
        }

        m.Publica(P(LinhasContrato.P10211(303, "3-12")), t + Stopwatch.Frequency / 50); // resposta ao comando manual em 20 ms

        var s = m.Instantaneo();
        var mu = Assert.Single(s.Medicoes);
        Assert.Equal("3", mu.IdMU);
        Assert.Equal(180.2, mu.Ia); // o 99/2 veio depois do 99/1
        Assert.Equal(1, mu.Eventos99_2);
        var protecao = Assert.Single(s.Protecao);
        Assert.Equal("50", protecao.Funcao);
        Assert.NotNull(protecao.Fim); // o 101/2 encerrou
        var chave = Assert.Single(s.Chaves);
        Assert.Equal(3, chave.IdChave);
        var manual = s.Comandos.Single(c => c.Modulo == "3");
        Assert.Equal("EXECUTADO", manual.Resultado);
        Assert.InRange(manual.RespostaMs!.Value, 19, 21);
        Assert.Equal(9, s.Pacotes.Count); // 8 tipos (sem o heartbeat) + a resposta
    }

    [Fact]
    public void Registrador_grava_antes_e_depois_de_um_disparo_P1()
    {
        using var r = new RegistradorPerturbacoes(new ConfiguracaoRegistrador
        {
            Pasta = _pasta, Antes = TimeSpan.FromMilliseconds(300), Depois = TimeSpan.FromMilliseconds(300),
        }, new RegistroLog());
        r.Inicia();

        r.Registra(P(LinhasContrato.P991(1, 1, ia: 10)), Stopwatch.GetTimestamp());
        r.AoEvento(Disparo(prioridade: 2)); // P2 não grava
        Assert.False(r.Gravando);
        r.AoEvento(Disparo(prioridade: 1));
        Assert.True(r.Gravando);
        r.Registra(P(LinhasContrato.P991(1, 2, ia: 400)), Stopwatch.GetTimestamp());

        Espera(() => r.Gravacoes == 1);
        var linhas = File.ReadAllLines(r.UltimoArquivo!);
        Assert.Equal(2, linhas.Length);
        Assert.Contains("_cond5.ndjson", r.UltimoArquivo, StringComparison.Ordinal);
        Assert.Contains("\"_t\":-", linhas[0], StringComparison.Ordinal); // antes do disparo
        // A linha gravada continua sendo um pacote válido para o Módulo 4 (o "_t" é campo desconhecido, ignorado).
        var p = DecodificadorPacote.Decodifica(linhas[1]).Pacote!;
        Assert.Equal(400, p.Campos["ia"].Numero);

        r.AoEvento(Disparo(prioridade: 1)); // dentro do intervalo mínimo de 30 s: não grava de novo
        Assert.False(r.Gravando);
        Assert.True(r.GravaAgora()); // o pedido manual não tem esse limite
    }

    private static EventoRegra Disparo(int prioridade) =>
        new(5, "ia > 300", TipoTransicao.Disparo, "1#1", "1", 0, false, DateTimeOffset.Now, prioridade);

    private static Pacote P(string linha) => DecodificadorPacote.Decodifica(linha).Pacote!;

    private static void Espera(Func<bool> condicao)
    {
        var relogio = Stopwatch.StartNew();
        while (!condicao())
        {
            Assert.True(relogio.ElapsedMilliseconds < 5000, "Condição não atendida em 5 s.");
            Thread.Sleep(20);
        }
    }
}
