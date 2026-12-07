using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Filtros.Net.Notificacao;

/// <summary>Um canal externo de aviso ao operador.</summary>
public interface ICanalNotificacao
{
    /// <summary>Nome para a interface e o log (ex.: "WhatsApp").</summary>
    string Nome { get; }

    /// <summary>Envia o texto a todos os destinatários do canal; devolve o erro, ou null se deu certo.</summary>
    string? Envia(string texto, CancellationToken cancelamento);
}

/// <summary>
/// WhatsApp pela Cloud API oficial da Meta (<c>POST /{phone-number-id}/messages</c>). Com o número de teste da Meta,
/// texto livre só é entregue a quem mandou mensagem para o número nas últimas 24 h; fora dessa janela só vale um
/// template aprovado (<see cref="Template"/>; o <c>hello_world</c> já vem aprovado, mas não leva o texto).
/// As credenciais vêm de variáveis de ambiente e nunca são gravadas nem registradas no log.
/// </summary>
public sealed class CanalWhatsApp : ICanalNotificacao
{
    private readonly HttpClient _http;
    private readonly string _url;
    private readonly IReadOnlyList<string> _destinatarios;

    public CanalWhatsApp(string token, string idNumero, IReadOnlyList<string> destinatarios, string? template = null,
        string idioma = "pt_BR", string versaoApi = "v22.0", string urlBase = "https://graph.facebook.com", HttpClient? http = null)
    {
        _http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        _url = $"{urlBase.TrimEnd('/')}/{versaoApi}/{idNumero}/messages";
        _destinatarios = destinatarios;
        Template = string.IsNullOrWhiteSpace(template) ? null : template;
        Idioma = idioma;
    }

    public string Nome => "WhatsApp";

    /// <summary>Template aprovado; null = texto livre (exige a janela de 24 h aberta pelo destinatário).</summary>
    public string? Template { get; }

    public string Idioma { get; }

    public string? Envia(string texto, CancellationToken cancelamento)
    {
        foreach (var para in _destinatarios)
        {
            using var resposta = _http.PostAsJsonAsync(_url, Corpo(para, texto), cancelamento).GetAwaiter().GetResult();
            if (!resposta.IsSuccessStatusCode)
            {
                var detalhe = resposta.Content.ReadAsStringAsync(cancelamento).GetAwaiter().GetResult();
                return $"HTTP {(int)resposta.StatusCode} para {Mascara(para)}: {ResumoErro(detalhe)}";
            }
        }

        return null;
    }

    /// <summary>Corpo da requisição (público para os testes conferirem o formato da Cloud API).</summary>
    public JsonObject Corpo(string para, string texto)
    {
        var corpo = new JsonObject
        {
            ["messaging_product"] = "whatsapp",
            ["recipient_type"] = "individual",
            ["to"] = para,
        };
        if (Template is null)
        {
            corpo["type"] = "text";
            corpo["text"] = new JsonObject { ["preview_url"] = false, ["body"] = texto };
            return corpo;
        }

        var template = new JsonObject
        {
            ["name"] = Template,
            ["language"] = new JsonObject { ["code"] = Template == "hello_world" ? "en_US" : Idioma },
        };
        if (Template != "hello_world")
        {
            // Template com um parâmetro {{1}} no corpo: o texto do aviso (a Meta não aceita quebra de linha nele).
            template["components"] = new JsonArray(new JsonObject
            {
                ["type"] = "body",
                ["parameters"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = texto.Replace('\n', ' ') }),
            });
        }

        corpo["type"] = "template";
        corpo["template"] = template;
        return corpo;
    }

    /// <summary>Só os 4 últimos dígitos do telefone aparecem no log.</summary>
    public static string Mascara(string telefone) => telefone.Length <= 4 ? "****" : "…" + telefone[^4..];

    private static string ResumoErro(string json)
    {
        try
        {
            var erro = JsonNode.Parse(json)?["error"];
            return erro is null ? json : $"{erro["message"]} (código {erro["code"]})";
        }
        catch (JsonException)
        {
            return json.Length > 200 ? json[..200] : json;
        }
    }
}

/// <summary>Telegram (Bot API, <c>sendMessage</c>): gratuito, sem template; canal reserva para a apresentação.</summary>
public sealed class CanalTelegram : ICanalNotificacao
{
    private readonly HttpClient _http;
    private readonly string _url;
    private readonly IReadOnlyList<string> _chats;

    public CanalTelegram(string token, IReadOnlyList<string> chats, string urlBase = "https://api.telegram.org", HttpClient? http = null)
    {
        _http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        _url = $"{urlBase.TrimEnd('/')}/bot{token}/sendMessage";
        _chats = chats;
    }

    public string Nome => "Telegram";

    public string? Envia(string texto, CancellationToken cancelamento)
    {
        foreach (var chat in _chats)
        {
            using var resposta = _http.PostAsJsonAsync(_url, new { chat_id = chat, text = texto }, cancelamento).GetAwaiter().GetResult();
            if (!resposta.IsSuccessStatusCode)
            {
                return $"HTTP {(int)resposta.StatusCode}: {resposta.Content.ReadAsStringAsync(cancelamento).GetAwaiter().GetResult()}";
            }
        }

        return null;
    }
}
