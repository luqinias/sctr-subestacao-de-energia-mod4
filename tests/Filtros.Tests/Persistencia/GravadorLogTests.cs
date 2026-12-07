using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using Filtros.Core.Registro;
using Filtros.Net;
using Filtros.Net.Persistencia;
using Filtros.Net.Recepcao;
using Filtros.Net.Saida;
using Filtros.Tests.Saida;

namespace Filtros.Tests.Persistencia;

/// <summary>Log em disco (melhoria fora do enunciado; AJUSTES_TR_FINAL item 25).</summary>
public sealed class GravadorLogTests : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "modulo4-testes-log", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_pasta, recursive: true);
        }
        catch (IOException)
        {
            // arquivo ainda aberto por um teste que falhou: o temporário fica
        }
    }

    [Fact]
    public void Grava_cabecalho_entradas_e_resumo_final()
    {
        var log = new RegistroLog();
        using var g = new GravadorLog(Config() with { Cabecalho = ["Argumentos:  --porta 5401"] }, log, () => "recebidos=7");
        log.Info("antes de iniciar"); // entre a criação e o Inicia (Modulo4 lendo condições) também vai para o arquivo
        g.Inicia();
        log.Aviso("um aviso");
        log.Erro("um erro");

        Assert.True(g.Para(TimeSpan.FromSeconds(3)));

        var texto = File.ReadAllText(g.CaminhoLog!);
        Assert.Contains("Módulo 4", texto);
        Assert.Contains($"PID {Environment.ProcessId}", texto);
        Assert.Contains("Versão:", texto);
        Assert.Contains("Argumentos:  --porta 5401", texto);
        Assert.Contains("INFO   antes de iniciar", texto);
        Assert.Contains("AVISO  um aviso", texto);
        Assert.Contains("ERRO   um erro", texto);
        Assert.Contains("Resumo final: recebidos=7", texto);
        Assert.Matches(@"modulo4_\d{4}-\d{2}-\d{2}_\d{6}_pid\d+\.log$", g.CaminhoLog);
    }

    [Fact]
    public void Repetidas_viram_uma_linha_e_o_excesso_por_segundo_e_contado()
    {
        var instante = new DateTime(2026, 12, 7, 14, 0, 0, DateTimeKind.Local);
        var log = new RegistroLog(relogio: () => instante); // tudo no mesmo segundo
        using var g = new GravadorLog(Config() with { MaximoLinhasPorSegundo = 10 }, log);
        g.Inicia();
        for (var i = 0; i < 5; i++)
        {
            log.Aviso("Linha inválida descartada na conexão #3");
        }

        for (var i = 0; i < 30; i++)
        {
            log.Info($"mensagem {i}");
        }

        log.Erro("erro sempre gravado");
        Assert.True(g.Para(TimeSpan.FromSeconds(3)));

        var linhas = File.ReadAllLines(g.CaminhoLog!);
        Assert.Single(linhas, l => l.Contains("Linha inválida descartada", StringComparison.Ordinal));
        Assert.Contains(linhas, l => l.Contains("(repetida mais 4 vez(es))", StringComparison.Ordinal));
        // "Log gravado em…" + 1 aviso + 8 "mensagem" = limite de 10 no segundo; as outras 22 são só contadas.
        Assert.Equal(8, linhas.Count(l => l.Contains("INFO   mensagem", StringComparison.Ordinal)));
        Assert.Contains(linhas, l => l.Contains("22 linha(s) de log não gravada(s)", StringComparison.Ordinal));
        Assert.Contains(linhas, l => l.Contains("erro sempre gravado", StringComparison.Ordinal));
        Assert.Equal(22, g.Suprimidas);
    }

    [Fact]
    public void Registrar_saida_grava_as_linhas_como_enviadas()
    {
        var log = new RegistroLog();
        using var g = new GravadorLog(Config() with { RegistrarSaida = true }, log);
        g.Inicia();
        var a = "{\"tipo\":\"1/1\",\"seq\":1}\n"u8.ToArray();
        var b = "{\"tipo\":\"104/2\",\"seq\":2,\"porIED\":[]}\n"u8.ToArray();
        g.RegistraEnviado(a);
        g.RegistraEnviado(b);
        Assert.True(g.Para(TimeSpan.FromSeconds(3)));

        Assert.EndsWith("_saida.ndjson", g.CaminhoSaida, StringComparison.Ordinal);
        Assert.Equal([.. a, .. b], File.ReadAllBytes(g.CaminhoSaida!));
    }

    [Fact]
    public void Sem_registrar_saida_nao_cria_o_ndjson()
    {
        using var g = new GravadorLog(Config(), new RegistroLog());
        g.Inicia();
        g.RegistraEnviado("{}\n"u8.ToArray());
        Assert.True(g.Para(TimeSpan.FromSeconds(3)));

        Assert.Null(g.CaminhoSaida);
        Assert.Empty(Directory.GetFiles(_pasta, "*.ndjson"));
    }

    [Fact]
    public void Arquivo_troca_de_parte_sem_dividir_linhas()
    {
        Directory.CreateDirectory(_pasta);
        using (var a = new ArquivoRotativo(_pasta, "modulo4_teste", ".log", tamanhoMaximoBytes: 1000))
        {
            for (var i = 0; i < 50; i++)
            {
                a.EscreveLinha(new string('x', 99)); // 100 bytes com o "\n"
            }
        }

        var partes = Directory.GetFiles(_pasta, "modulo4_teste*.log");
        Assert.Equal(5, partes.Length); // 5000 bytes em partes de 1000
        Assert.All(partes, p => Assert.True(new FileInfo(p).Length <= 1000));
        Assert.All(partes.SelectMany(File.ReadAllLines), l => Assert.Equal(99, l.Length));
    }

    [Fact]
    public void Limpeza_por_idade_e_por_tamanho_total()
    {
        Directory.CreateDirectory(_pasta);
        var agora = DateTime.UtcNow;
        string Cria(string nome, int kb, double horasAtras)
        {
            var caminho = Path.Combine(_pasta, nome);
            File.WriteAllBytes(caminho, new byte[kb * 1024]);
            File.SetLastWriteTimeUtc(caminho, agora.AddHours(-horasAtras));
            return caminho;
        }

        var velho = Cria("modulo4_velho.log", 1, 24 * 20);    // passou dos 14 dias
        var antigo = Cria("modulo4_antigo.ndjson", 60, 10);   // apagado para caber em 100 KB
        var recente = Cria("modulo4_recente.log", 30, 5);
        var emUso = Cria("modulo4_atual.log", 30, 0);
        var outro = Cria("outro_programa.log", 500, 24 * 30); // não é do Módulo 4: fica

        var apagados = LimpezaLogs.Limpa(_pasta, agora, TimeSpan.FromDays(14), 100 * 1024, [emUso]);

        Assert.Equal(2, apagados);
        Assert.False(File.Exists(velho));
        Assert.False(File.Exists(antigo));
        Assert.True(File.Exists(recente));
        Assert.True(File.Exists(emUso));
        Assert.True(File.Exists(outro));
    }

    [Fact]
    public void Registrar_nao_bloqueia_com_a_fila_cheia()
    {
        var log = new RegistroLog(capacidade: 100_000);
        using var g = new GravadorLog(Config() with { CapacidadeFila = 10 }, log); // não iniciado: ninguém consome
        var relogio = Stopwatch.StartNew();
        for (var i = 0; i < 10_000; i++)
        {
            log.Info("x");
        }

        Assert.True(relogio.ElapsedMilliseconds < 1000);
        Assert.Equal(10_000 - 10, g.PerdidasNaFila);
    }

    [Fact]
    public async Task Modulo_com_registrar_saida_grava_o_que_o_modulo_3_recebeu()
    {
        using var mock = new MockModulo3();
        using (var m = new Modulo4(new ConfiguracaoModulo4
        {
            Recepcao = new ConfiguracaoRecepcao { Endereco = IPAddress.Loopback, Porta = 0 },
            EmissorM3 = new ConfiguracaoEmissorM3 { Porta = mock.Porta },
            Logs = Config() with { RegistrarSaida = true },
        }))
        {
            m.Inicia();
            var relogio = Stopwatch.StartNew();
            while (mock.DoTipo("104/2").Count < 2 && relogio.ElapsedMilliseconds < 5000)
            {
                await Task.Delay(20);
            }

            Assert.True(m.Para(TimeSpan.FromSeconds(3)));
        }

        var log = Directory.GetFiles(_pasta, "*.log").Single();
        var saida = Directory.GetFiles(_pasta, "*_saida.ndjson").Single();
        var gravados = File.ReadAllLines(saida).Select(l => JsonDocument.Parse(l).RootElement).ToArray();
        var recebidos = mock.Recebidos.Select(r => r.Seq).ToArray();
        Assert.True(recebidos.Length >= 3);
        Assert.Equal(recebidos, gravados.Select(p => p.GetProperty("seq").GetInt64()).Take(recebidos.Length));
        var texto = File.ReadAllText(log, Encoding.UTF8);
        Assert.Contains("Resumo final: recebidos=0", texto);
        Assert.Contains("Módulo 4 encerrado", texto);
    }

    private ConfiguracaoGravadorLog Config() => new() { Pasta = _pasta };
}
