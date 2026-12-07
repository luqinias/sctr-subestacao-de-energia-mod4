using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Filtros.Core.Concorrencia;
using Filtros.Core.Condicoes;
using Filtros.Core.Registro;
using Filtros.Net.Condicoes;

namespace Filtros.Net.Notificacao;

/// <summary>Parâmetros das notificações ao operador (adicional A14).</summary>
public sealed record ConfiguracaoNotificacao
{
    public required IReadOnlyList<ICanalNotificacao> Canais { get; init; }

    /// <summary>Disparos da mesma regra dentro desta janela viram um resumo (o primeiro sai na hora).</summary>
    public TimeSpan JanelaAgrupamento { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>Limite de mensagens por minuto (todas as categorias); o excesso é contado no próximo resumo.</summary>
    public int MaximoPorMinuto { get; init; } = 8;

    /// <summary>Também avisa as normalizações das regras temporais.</summary>
    public bool AvisaNormalizacao { get; init; } = true;

    /// <summary>Identificação no início de cada mensagem.</summary>
    public string Prefixo { get; init; } = "[SCTR · Módulo 4]";
}

/// <summary>
/// Avisa o operador fora da tela (WhatsApp, Telegram), numa thread própria: quem gera o evento só enfileira (fila
/// limitada de 256, descarta o mais antigo), então rede lenta ou fora do ar nunca atrasa a recepção nem as condições.
/// <list type="bullet">
/// <item>regras: o primeiro disparo de uma regra sai na hora; os seguintes, dentro de 10 s, viram um resumo
/// ("+57 disparos nos IEDs 3, 7"); normalizações das regras temporais também;</item>
/// <item>sistema: regra cadastrada, removida, pausada ou em FALHA; enlace com o Módulo 3 caído ou restabelecido;
/// conexão de emissor PERDIDA; início e fim do módulo (lidos do log, sem acoplar as outras classes);</item>
/// <item>no máximo 8 mensagens por minuto; o que passar disso é contado e informado na próxima.</item>
/// </list>
/// </summary>
public sealed partial class Notificador : IDisposable
{
    private readonly ConfiguracaoNotificacao _config;
    private readonly RegistroLog _log;
    private readonly FilaLimitada<Item> _fila = new(256);
    private readonly CancellationTokenSource _cancelamento = new();
    private readonly Dictionary<int, Agrupamento> _grupos = [];
    private readonly Queue<long> _enviosRecentes = new();
    private readonly Func<long> _relogio;
    private Thread? _thread;
    private long _enviadas;
    private long _falhas;
    private long _suprimidas;
    private int _suprimidasDesdeUltima;
    private string? _ultimoErro;

    public Notificador(ConfiguracaoNotificacao config, RegistroLog log, Func<long>? relogioTicks = null)
    {
        _config = config;
        _log = log;
        _relogio = relogioTicks ?? Stopwatch.GetTimestamp;
        _log.Registrado += DoLog;
    }

    public string Canais => string.Join(" + ", _config.Canais.Select(c => c.Nome));

    public long Enviadas => Interlocked.Read(ref _enviadas);

    public long Falhas => Interlocked.Read(ref _falhas);

    /// <summary>Mensagens não enviadas pelo limite por minuto.</summary>
    public long Suprimidas => Interlocked.Read(ref _suprimidas);

    /// <summary>Último erro de envio (null se o último envio deu certo).</summary>
    public string? UltimoErro => Volatile.Read(ref _ultimoErro);

    public void Inicia()
    {
        _thread = new Thread(Laco) { IsBackground = true, Name = "Notificador", Priority = ThreadPriority.BelowNormal };
        _thread.Start();
    }

    /// <summary>Evento de regra (thread da condição): só enfileira.</summary>
    public void Enfileira(EventoRegra e)
    {
        if (e.Tipo == TipoTransicao.Normalizacao && !_config.AvisaNormalizacao)
        {
            return;
        }

        _fila.Publica(new Item(e, null));
    }

    /// <summary>Mensagem avulsa (menu "Enviar mensagem de teste").</summary>
    public void EnfileiraTexto(string texto) => _fila.Publica(new Item(null, texto));

    public void Para(TimeSpan prazo)
    {
        _log.Registrado -= DoLog;
        _fila.CompletaAdicao();
        _thread?.Join(prazo);
        _cancelamento.Cancel();
    }

    public void Dispose()
    {
        Para(TimeSpan.FromSeconds(3));
        _fila.Dispose();
        _cancelamento.Dispose();
    }

    // ------------------------------------------------------------------ entrada pelo log (eventos do sistema)

    [GeneratedRegex(@"^(Condição \d+ cadastrada|Condição \d+ removida|Condição \d+ pausada|Condição \d+ retomada|Condição \d+ .* em FALHA|Enlace com o Módulo 3|Conexão #\d+ .* PERDIDA|Módulo 4 iniciado|Módulo 4 encerrado)")]
    private static partial Regex Relevante();

    private void DoLog(EntradaLog entrada)
    {
        if (Relevante().IsMatch(entrada.Mensagem))
        {
            _fila.Publica(new Item(null, Sistema(entrada)));
        }
    }

    private static string Sistema(EntradaLog e)
    {
        var icone = e.Nivel switch { NivelLog.Erro => "⛔", NivelLog.Aviso => "⚠️", _ => "ℹ️" };
        var texto = e.Mensagem;
        if (texto.Contains("cadastrada", StringComparison.Ordinal))
        {
            icone = "➕";
            texto = "Nova regra: " + texto;
        }

        return $"{icone} {texto}";
    }

    // ------------------------------------------------------------------ thread

    private void Laco()
    {
        var token = _cancelamento.Token;
        while (true)
        {
            var espera = ProximoResumo() is { } t
                ? TimeSpan.FromSeconds(Math.Max(0, (t - _relogio()) / (double)Stopwatch.Frequency))
                : TimeSpan.FromSeconds(1);
            bool chegou;
            Item item = default;
            try
            {
                chegou = _fila.TentaRetirar(out item, espera, token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            if (chegou)
            {
                Trata(item);
            }
            else if (_fila.Completa)
            {
                EnviaResumosVencidos(forcar: true);
                return;
            }

            EnviaResumosVencidos(forcar: false);
        }
    }

    private void Trata(Item item)
    {
        if (item.Texto is { } texto)
        {
            Envia(texto);
            return;
        }

        var e = item.Evento!;
        if (e.Silenciada)
        {
            return; // shelving: a regra segue avaliando, mas não avisa o operador
        }

        if (e.Tipo == TipoTransicao.Normalizacao)
        {
            Envia($"✅ Regra {e.IdCondicao} (P{e.Prioridade}) normalizou: {e.Descricao}\n{e.Origem}, após {e.DuracaoMs / 1000:0.0} s");
            return;
        }

        var agora = _relogio();
        if (_grupos.TryGetValue(e.IdCondicao, out var g) && agora < g.Fim)
        {
            g.Quantidade++;
            g.IEDs.Add(e.ChaveIED);
            return;
        }

        // Primeiro disparo da regra (ou o primeiro depois de uma janela quieta): sai na hora.
        _grupos[e.IdCondicao] = new Agrupamento(e.Descricao, agora + (long)(_config.JanelaAgrupamento.TotalSeconds * Stopwatch.Frequency));
        Envia($"{Icone(e.Prioridade)} P{e.Prioridade} · Regra {e.IdCondicao} DISPAROU: {e.Descricao}\nIED {e.ChaveIED} · {e.Origem} · {e.Instante:HH:mm:ss}");
    }

    private static string Icone(int prioridade) => prioridade switch { 1 => "🔴", 2 => "🟠", _ => "🟡" };

    private long? ProximoResumo() => _grupos.Count == 0 ? null : _grupos.Values.Min(g => g.Fim);

    private void EnviaResumosVencidos(bool forcar)
    {
        var agora = _relogio();
        foreach (var (id, g) in _grupos.Where(kv => forcar || kv.Value.Fim <= agora).ToArray())
        {
            _grupos.Remove(id);
            if (g.Quantidade > 0)
            {
                var ieds = string.Join(", ", g.IEDs.OrderBy(x => x, StringComparer.Ordinal).Take(10));
                Envia(string.Create(CultureInfo.InvariantCulture,
                    $"🟠 Regra {id} continuou disparando: +{g.Quantidade} disparo(s) em {_config.JanelaAgrupamento.TotalSeconds:0} s\n{g.Descricao}\nIEDs: {ieds}"));
            }
        }
    }

    /// <summary>Aplica o limite por minuto e envia por todos os canais.</summary>
    private void Envia(string texto)
    {
        var agora = _relogio();
        while (_enviosRecentes.Count > 0 && agora - _enviosRecentes.Peek() > 60 * Stopwatch.Frequency)
        {
            _enviosRecentes.Dequeue();
        }

        if (_enviosRecentes.Count >= _config.MaximoPorMinuto)
        {
            _suprimidasDesdeUltima++;
            Interlocked.Increment(ref _suprimidas);
            return;
        }

        _enviosRecentes.Enqueue(agora);
        var mensagem = new StringBuilder(_config.Prefixo).Append(' ').Append(texto);
        if (_suprimidasDesdeUltima > 0)
        {
            mensagem.Append(CultureInfo.InvariantCulture, $"\n(+{_suprimidasDesdeUltima} aviso(s) não enviados pelo limite de {_config.MaximoPorMinuto}/min; veja a tela do Módulo 4)");
            _suprimidasDesdeUltima = 0;
        }

        foreach (var canal in _config.Canais)
        {
            string? erro;
            try
            {
                erro = canal.Envia(mensagem.ToString(), _cancelamento.Token);
            }
#pragma warning disable CA1031 // Rede fora do ar, DNS, timeout: registra e segue; o módulo não depende do aviso.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                erro = ex.Message;
            }

            if (erro is null)
            {
                Interlocked.Increment(ref _enviadas);
                if (Volatile.Read(ref _ultimoErro) is not null)
                {
                    _log.Info($"Notificação: {canal.Nome} voltou a enviar");
                }

                Volatile.Write(ref _ultimoErro, null);
            }
            else
            {
                Interlocked.Increment(ref _falhas);
                if (Volatile.Read(ref _ultimoErro) is null)
                {
                    _log.Aviso($"Notificação: {canal.Nome} não enviou: {erro}"); // só na mudança, para não encher o log
                }

                Volatile.Write(ref _ultimoErro, $"{canal.Nome}: {erro}");
            }
        }
    }

    private readonly record struct Item(EventoRegra? Evento, string? Texto);

    private sealed class Agrupamento(string descricao, long fim)
    {
        public string Descricao { get; } = descricao;

        public long Fim { get; } = fim;

        public int Quantidade { get; set; }

        public HashSet<string> IEDs { get; } = new(StringComparer.Ordinal);
    }
}
