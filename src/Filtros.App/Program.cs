using System.Globalization;
using Filtros.Core;
using Filtros.Net;
using Filtros.Net.Notificacao;
using Filtros.Net.Persistencia;
using Filtros.Net.Recepcao;
using Filtros.Net.Saida;
using Filtros.Net.Tempo;

namespace Filtros.App;

internal static class Program
{
    private const string Uso =
        "Uso: Filtros.exe [--porta 5400] [--m3 host[:5300]] [--ntp servidor|off] [--condicoes arquivo|off] [--udp]\n" +
        "                 [--logs pasta|off] [--registrar-saida] [--avisos off]\n\n" +
        "  --porta      porta em que o Módulo 4 escuta os emissores (padrão 5400)\n" +
        "  --m3         endereço do Módulo 3 (padrão 127.0.0.1:5300)\n" +
        "  --ntp        servidor NTP para o aviso de relógio (padrão a.ntp.br; aviso acima de 10 ms; off desliga)\n" +
        "  --condicoes  arquivo das condições gravadas (padrão %LOCALAPPDATA%\\Modulo4\\condicoes.json; off desliga)\n" +
        "  --udp        também escuta datagramas UDP na porta de recepção (contingência do contrato)\n" +
        "  --logs       pasta do log em disco (padrão %LOCALAPPDATA%\\Modulo4\\logs; off desliga)\n" +
        "  --registrar-saida  grava também, em NDJSON, tudo o que é enviado ao Módulo 3\n" +
        "  --avisos off desliga os avisos por WhatsApp/Telegram (configurados por variáveis de ambiente M4_*)";

    /// <summary>Ponto de entrada do Módulo 4 (TR-04 v1.2, Tabela 2.4.2.1, E1: carrega a configuração).</summary>
    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        ConfiguracaoModulo4 config;
        try
        {
            config = LeArgumentos(args);
        }
        catch (ArgumentException e)
        {
            // FSM Aplicação: E1 → E2 (argumento inválido: mostra o erro e encerra o processo)
            MessageBox.Show(e.Message + "\n\n" + Uso, "Módulo 4 – argumentos inválidos", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }

        using var modulo = new Modulo4(config);
        modulo.Inicia();
        Application.Run(new JanelaPrincipal(modulo));
        return 0;
    }

    private static ConfiguracaoModulo4 LeArgumentos(string[] args)
    {
        var porta = Contrato.PortaModulo4;
        var hostM3 = "127.0.0.1";
        var portaM3 = Contrato.PortaModulo3;
        string? ntp = VerificadorNtp.ServidorPadrao;
        string? condicoes = ArquivoCondicoes.CaminhoPadrao;
        var udp = false;
        string? pastaLogs = ConfiguracaoGravadorLog.PastaPadrao;
        var registrarSaida = false;
        var avisos = true;

        for (var i = 0; i < args.Length; i++)
        {
            string Valor() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"Falta o valor de {args[i]}.");
            switch (args[i].ToLowerInvariant())
            {
                case "--porta":
                    porta = Porta(Valor());
                    break;
                case "--m3":
                    var partes = Valor().Split(':', 2);
                    hostM3 = partes[0];
                    if (partes.Length == 2)
                    {
                        portaM3 = Porta(partes[1]);
                    }

                    break;
                case "--ntp":
                    var servidor = Valor();
                    ntp = servidor.Equals("off", StringComparison.OrdinalIgnoreCase) ? null : servidor;
                    break;
                case "--condicoes":
                    var arquivo = Valor();
                    condicoes = arquivo.Equals("off", StringComparison.OrdinalIgnoreCase) ? null : arquivo;
                    break;
                case "--udp":
                    udp = true;
                    break;
                case "--logs":
                    var pasta = Valor();
                    pastaLogs = pasta.Equals("off", StringComparison.OrdinalIgnoreCase) ? null : pasta;
                    break;
                case "--registrar-saida":
                    registrarSaida = true;
                    break;
                case "--avisos":
                    avisos = !Valor().Equals("off", StringComparison.OrdinalIgnoreCase);
                    break;
                default:
                    throw new ArgumentException($"Argumento desconhecido: {args[i]}");
            }
        }

        if (registrarSaida && pastaLogs is null)
        {
            throw new ArgumentException("--registrar-saida precisa do log em disco (não use junto com --logs off).");
        }

        return new ConfiguracaoModulo4
        {
            Recepcao = new ConfiguracaoRecepcao { Porta = porta },
            EmissorM3 = new ConfiguracaoEmissorM3 { Host = hostM3, Porta = portaM3 },
            ServidorNtp = ntp,
            ArquivoCondicoes = condicoes,
            Udp = udp,
            Notificacao = avisos ? ConfiguracaoAmbiente.Le() : null,
            Logs = pastaLogs is null ? null : new ConfiguracaoGravadorLog
            {
                Pasta = pastaLogs,
                RegistrarSaida = registrarSaida,
                Cabecalho =
                [
                    $"Argumentos:  {(args.Length == 0 ? "(nenhum)" : string.Join(' ', args))}",
                    string.Create(CultureInfo.InvariantCulture,
                        $"Rede:        recepção na porta {porta}{(udp ? " (TCP e UDP)" : " (TCP)")} · Módulo 3 em {hostM3}:{portaM3}"),
                    $"Relógio:     NTP {ntp ?? "desligado"} · condições em {condicoes ?? "(não gravadas)"}",
                ],
            },
        };
    }

    private static int Porta(string texto) =>
        int.TryParse(texto, NumberStyles.None, CultureInfo.InvariantCulture, out var p) && p is > 0 and < 65536
            ? p
            : throw new ArgumentException($"Porta inválida: {texto}");
}
