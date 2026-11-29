using System.Globalization;
using Filtros.Core;
using Filtros.Net;
using Filtros.Net.Recepcao;
using Filtros.Net.Saida;

namespace Filtros.App;

internal static class Program
{
    private const string Uso =
        "Uso: Filtros.exe [--porta 5400] [--m3 host[:5300]] [--ntp servidor|off]\n\n" +
        "  --porta  porta em que o Módulo 4 escuta os emissores (padrão 5400)\n" +
        "  --m3     endereço do Módulo 3 (padrão 127.0.0.1:5300)\n" +
        "  --ntp    servidor NTP para o aviso de relógio (padrão time.windows.com; off desliga)";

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
        string? ntp = "time.windows.com";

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
                default:
                    throw new ArgumentException($"Argumento desconhecido: {args[i]}");
            }
        }

        return new ConfiguracaoModulo4
        {
            Recepcao = new ConfiguracaoRecepcao { Porta = porta },
            EmissorM3 = new ConfiguracaoEmissorM3 { Host = hostM3, Porta = portaM3 },
            ServidorNtp = ntp,
        };
    }

    private static int Porta(string texto) =>
        int.TryParse(texto, NumberStyles.None, CultureInfo.InvariantCulture, out var p) && p is > 0 and < 65536
            ? p
            : throw new ArgumentException($"Porta inválida: {texto}");
}
