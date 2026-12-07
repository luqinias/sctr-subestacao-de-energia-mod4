namespace Filtros.Net.Notificacao;

/// <summary>
/// Monta os canais de aviso a partir de variáveis de ambiente, para que tokens e telefones nunca fiquem no
/// repositório, nos argumentos (que vão para o cabeçalho do log) nem no log:
/// <list type="bullet">
/// <item>WhatsApp: <c>M4_WHATSAPP_TOKEN</c>, <c>M4_WHATSAPP_NUMERO_ID</c>, <c>M4_WHATSAPP_PARA</c> (um ou mais,
/// separados por vírgula, com DDI e DDD, só dígitos) e, opcionais, <c>M4_WHATSAPP_TEMPLATE</c>,
/// <c>M4_WHATSAPP_IDIOMA</c> (pt_BR) e <c>M4_WHATSAPP_API</c> (v22.0);</item>
/// <item>Telegram: <c>M4_TELEGRAM_TOKEN</c> e <c>M4_TELEGRAM_CHAT</c> (um ou mais, por vírgula).</item>
/// </list>
/// </summary>
public static class ConfiguracaoAmbiente
{
    /// <summary>Configuração com os canais encontrados, ou null se nenhum está configurado.</summary>
    public static ConfiguracaoNotificacao? Le(Func<string, string?>? variavel = null)
    {
        variavel ??= Environment.GetEnvironmentVariable;
        string? V(string nome) => variavel(nome) is { Length: > 0 } v ? v.Trim() : null;
        static string[] Lista(string? texto) =>
            texto is null ? [] : texto.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var canais = new List<ICanalNotificacao>();
        if (V("M4_WHATSAPP_TOKEN") is { } token && V("M4_WHATSAPP_NUMERO_ID") is { } numero && Lista(V("M4_WHATSAPP_PARA")) is { Length: > 0 } para)
        {
            canais.Add(new CanalWhatsApp(token, numero, para.Select(p => new string(p.Where(char.IsAsciiDigit).ToArray())).ToArray(),
                V("M4_WHATSAPP_TEMPLATE"), V("M4_WHATSAPP_IDIOMA") ?? "pt_BR", V("M4_WHATSAPP_API") ?? "v22.0"));
        }

        if (V("M4_TELEGRAM_TOKEN") is { } bot && Lista(V("M4_TELEGRAM_CHAT")) is { Length: > 0 } chats)
        {
            canais.Add(new CanalTelegram(bot, chats));
        }

        return canais.Count == 0 ? null : new ConfiguracaoNotificacao { Canais = canais };
    }
}
