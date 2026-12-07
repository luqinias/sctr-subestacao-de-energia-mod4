using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Filtros.Core.Condicoes;
using Filtros.Core.Registro;
using Filtros.Net.Condicoes;
using Filtros.Net.Notificacao;

namespace Filtros.Tests.Notificacao;

/// <summary>Avisos ao operador (adicional A14).</summary>
public class NotificadorTests
{
    [Fact]
    public void Primeiro_disparo_sai_na_hora_e_os_seguintes_viram_resumo()
    {
        var canal = new CanalFalso();
        using var n = Notificador(canal, janela: TimeSpan.FromMilliseconds(300));
        n.Inicia();

        n.Enfileira(Disparo(3, "1"));
        n.Enfileira(Disparo(3, "7"));
        n.Enfileira(Disparo(3, "7"));

        Espera(() => canal.Mensagens.Count >= 2);
        Assert.Contains("Regra 3 DISPAROU", canal.Mensagens[0]);
        Assert.Contains("+2 disparo(s)", canal.Mensagens[1]);
        Assert.Contains("IEDs: 7", canal.Mensagens[1]);
    }

    [Fact]
    public void Normalizacao_e_avisada()
    {
        var canal = new CanalFalso();
        using var n = Notificador(canal);
        n.Inicia();

        n.Enfileira(new EventoRegra(2, "ia > 300 normaliza ia < 280", TipoTransicao.Normalizacao, "emissor 1#4 (IED 4)", "4", 3200, true, DateTimeOffset.Now));

        Espera(() => canal.Mensagens.Count == 1);
        Assert.Contains("Regra 2 (P2) normalizou", canal.Mensagens[0]);
        Assert.Contains("após 3.2 s", canal.Mensagens[0].Replace(',', '.'));
    }

    [Fact]
    public void Limite_por_minuto_conta_o_excesso_e_avisa_na_proxima()
    {
        var canal = new CanalFalso();
        var relogio = 0L;
        using var n = new Notificador(new ConfiguracaoNotificacao { Canais = [canal], MaximoPorMinuto = 2 }, new RegistroLog(), () => relogio);
        n.Inicia();
        for (var i = 0; i < 5; i++)
        {
            n.EnfileiraTexto($"aviso {i}");
        }

        Espera(() => n.Suprimidas == 3);
        Assert.Equal(2, canal.Mensagens.Count);

        relogio = 61 * Stopwatch.Frequency; // passou um minuto
        n.EnfileiraTexto("depois");
        Espera(() => canal.Mensagens.Count == 3);
        Assert.Contains("+3 aviso(s) não enviados", canal.Mensagens[2]);
    }

    [Fact]
    public void Eventos_do_sistema_vem_do_log()
    {
        var canal = new CanalFalso();
        var log = new RegistroLog();
        using var n = new Notificador(new ConfiguracaoNotificacao { Canais = [canal] }, log);
        n.Inicia();

        log.Info("Conexão #3 aceita de 127.0.0.1:5000"); // rotina: não avisa
        log.Info("Condição 4 cadastrada: ia > 300 (tipos 99/1, 99/2; intervalo mínimo 100 ms)");
        log.Aviso("Enlace com o Módulo 3 caiu: erro de escrita (TimedOut); reconectando a cada 500 ms");
        log.Erro("Condição 4 (ia > 300) em FALHA: teste. As demais condições seguem.");

        Espera(() => canal.Mensagens.Count == 3);
        Assert.Contains("➕ Nova regra: Condição 4 cadastrada", canal.Mensagens[0]);
        Assert.Contains("⚠️ Enlace com o Módulo 3 caiu", canal.Mensagens[1]);
        Assert.Contains("⛔ Condição 4", canal.Mensagens[2]);
        Assert.All(canal.Mensagens, m => Assert.StartsWith("[SCTR · Módulo 4]", m));
    }

    [Fact]
    public void Canal_fora_do_ar_nao_derruba_e_registra_uma_vez()
    {
        var canal = new CanalFalso { Erro = "HTTP 401: token expirado" };
        var log = new RegistroLog();
        using var n = new Notificador(new ConfiguracaoNotificacao { Canais = [canal] }, log);
        n.Inicia();

        n.EnfileiraTexto("a");
        n.EnfileiraTexto("b");

        Espera(() => n.Falhas == 2);
        Assert.Equal("Falso: HTTP 401: token expirado", n.UltimoErro);
        Assert.Single(log.Drena(), e => e.Mensagem.StartsWith("Notificação: Falso não enviou", StringComparison.Ordinal));
    }

    [Fact]
    public async Task WhatsApp_envia_no_formato_da_cloud_api()
    {
        var porta = PortaLivre();
        using var servidor = new HttpListener();
        servidor.Prefixes.Add($"http://localhost:{porta}/");
        servidor.Start();
        var recebido = Task.Run(() =>
        {
            var ctx = servidor.GetContext();
            using var leitor = new StreamReader(ctx.Request.InputStream);
            var corpo = leitor.ReadToEnd();
            var resultado = (ctx.Request.Url!.AbsolutePath, ctx.Request.Headers["Authorization"], corpo);
            ctx.Response.StatusCode = 200;
            ctx.Response.Close();
            return resultado;
        });

        var canal = new CanalWhatsApp("TOKEN-TESTE", "123456", ["5534999990000"], urlBase: $"http://localhost:{porta}");
        Assert.Null(canal.Envia("🟠 Regra 1 DISPAROU", CancellationToken.None));

        var (caminho, autorizacao, json) = await recebido;
        Assert.Equal("/v22.0/123456/messages", caminho);
        Assert.Equal("Bearer TOKEN-TESTE", autorizacao);
        var raiz = JsonDocument.Parse(json).RootElement;
        Assert.Equal("whatsapp", raiz.GetProperty("messaging_product").GetString());
        Assert.Equal("5534999990000", raiz.GetProperty("to").GetString());
        Assert.Equal("text", raiz.GetProperty("type").GetString());
        Assert.Equal("🟠 Regra 1 DISPAROU", raiz.GetProperty("text").GetProperty("body").GetString());
    }

    [Fact]
    public void WhatsApp_com_template_leva_o_texto_como_parametro()
    {
        var canal = new CanalWhatsApp("t", "1", ["55"], template: "aviso_m4");
        var corpo = canal.Corpo("5534999990000", "linha 1\nlinha 2");

        Assert.Equal("template", corpo["type"]!.GetValue<string>());
        Assert.Equal("aviso_m4", corpo["template"]!["name"]!.GetValue<string>());
        Assert.Equal("pt_BR", corpo["template"]!["language"]!["code"]!.GetValue<string>());
        Assert.Equal("linha 1 linha 2", corpo["template"]!["components"]![0]!["parameters"]![0]!["text"]!.GetValue<string>());
        Assert.Equal("…0000", CanalWhatsApp.Mascara("5534999990000"));
    }

    [Fact]
    public void Configuracao_pelas_variaveis_de_ambiente()
    {
        Assert.Null(ConfiguracaoAmbiente.Le(_ => null));

        var variaveis = new Dictionary<string, string>
        {
            ["M4_WHATSAPP_TOKEN"] = "x",
            ["M4_WHATSAPP_NUMERO_ID"] = "123",
            ["M4_WHATSAPP_PARA"] = "+55 (34) 99999-0000, 5534888880000",
            ["M4_TELEGRAM_TOKEN"] = "y",
            ["M4_TELEGRAM_CHAT"] = "42",
        };
        var c = ConfiguracaoAmbiente.Le(variaveis.GetValueOrDefault)!;

        Assert.Equal(["WhatsApp", "Telegram"], c.Canais.Select(k => k.Nome));
        var whatsapp = (CanalWhatsApp)c.Canais[0];
        Assert.Equal("5534999990000", whatsapp.Corpo("5534999990000", "t")["to"]!.GetValue<string>());
    }

    private static Notificador Notificador(ICanalNotificacao canal, TimeSpan? janela = null) =>
        new(new ConfiguracaoNotificacao { Canais = [canal], JanelaAgrupamento = janela ?? TimeSpan.FromSeconds(10) }, new RegistroLog());

    private static EventoRegra Disparo(int id, string ied) =>
        new(id, "ia > 300 por 200ms", TipoTransicao.Disparo, $"emissor 1#{ied} (IED {ied})", ied, 0, true, DateTimeOffset.Now);

    private static int PortaLivre()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var porta = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return porta;
    }

    private static void Espera(Func<bool> condicao)
    {
        var relogio = Stopwatch.StartNew();
        while (!condicao())
        {
            Assert.True(relogio.ElapsedMilliseconds < 5000, "Condição não atendida em 5 s.");
            Thread.Sleep(10);
        }
    }

    private sealed class CanalFalso : ICanalNotificacao
    {
        public List<string> Mensagens { get; } = [];

        public string? Erro { get; init; }

        public string Nome => "Falso";

        public string? Envia(string texto, CancellationToken cancelamento)
        {
            lock (Mensagens)
            {
                if (Erro is null)
                {
                    Mensagens.Add(texto);
                }
            }

            return Erro;
        }
    }
}
