using System.Buffers;
using System.Text.Encodings.Web;
using System.Text.Json;
using Filtros.Core.Estatistica;

namespace Filtros.Core.Saida;

/// <summary>Ocorrência que gerou um 104/1, com o instante de chegada do pacote (para o p99 do envio, req. 3.2).</summary>
public sealed record Notificacao104(
    int IdCondicao,
    string Descricao,
    string TipoDisparo,
    string ModuloDisparo,
    int IdOrigemDisparo,
    long SeqDisparo,
    long ChegadaTicks);

/// <summary>Condição existente no instante do relatório 104/2 (estado ATIVA, PAUSADA ou FALHA).</summary>
public sealed record CondicaoRelatorio(int IdCondicao, string Descricao, string Estado);

/// <summary>Dados do relatório periódico 104/2 (TR-04 v1.2, Tabela 3.4.6.2).</summary>
public sealed record DadosRelatorio(
    InstantaneoContadores Contadores,
    IReadOnlyList<CondicaoRelatorio> Condicoes,
    int EmissoresAtivos,
    int EmissoresPerdidos);

/// <summary>
/// Serializa os pacotes que o Módulo 4 envia ao Módulo 3 (porta 5300), um JSON plano por linha, com o cabeçalho
/// comum do Módulo 4 (<c>modulo "4"</c>, <c>idOrigem 1</c>, seq único). Formatos: 104/1 (TR Tabela 3.4.3.2),
/// 1/1 (Tabela 3.4.4.2) e 104/2 (Tabela 3.4.6.2).
/// </summary>
public static class PacotesSaida
{
    public const string Tipo104_1 = "104/1";
    public const string Tipo104_2 = "104/2";
    public const string TipoHeartbeat = "1/1";

    // Sem o escape para HTML (> < & viram \u003E...): a descricao fica legível no Módulo 3. Aspas e caracteres de
    // controle continuam escapados, então nenhuma quebra de linha vaza para o NDJSON.
    private static readonly JsonWriterOptions Opcoes = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static void Escreve104_1(IBufferWriter<byte> destino, long seq, long ts, Notificacao104 n)
    {
        using var w = new Utf8JsonWriter(destino, Opcoes);
        Cabecalho(w, Tipo104_1, seq, ts);
        w.WriteNumber("idCondicao", n.IdCondicao);
        w.WriteString("descricao", n.Descricao);
        w.WriteString("tipoDisparo", n.TipoDisparo);
        w.WriteString("moduloDisparo", n.ModuloDisparo);
        w.WriteNumber("idOrigemDisparo", n.IdOrigemDisparo);
        w.WriteNumber("seqDisparo", n.SeqDisparo);
        w.WriteEndObject();
        w.Flush();
        FimDeLinha(destino);
    }

    public static void EscreveHeartbeat(IBufferWriter<byte> destino, long seq, long ts)
    {
        using var w = new Utf8JsonWriter(destino, Opcoes);
        Cabecalho(w, TipoHeartbeat, seq, ts);
        w.WriteNumber("intervaloMs", Contrato.IntervaloHeartbeatMs);
        w.WriteEndObject();
        w.Flush();
        FimDeLinha(destino);
    }

    /// <summary>
    /// 104/2: totais desde o início do programa. Condições removidas saem da lista, mas as ocorrências delas
    /// continuam em totalOcorrencias e porIED (TR Tabela 3.4.6.2).
    /// </summary>
    public static void Escreve104_2(IBufferWriter<byte> destino, long seq, long ts, DadosRelatorio dados)
    {
        var c = dados.Contadores;
        using var w = new Utf8JsonWriter(destino, Opcoes);
        Cabecalho(w, Tipo104_2, seq, ts);
        w.WriteNumber("intervaloMs", Contrato.IntervaloRelatorioMs);
        w.WriteNumber("pacotesRecebidos", c.RecebidosTotal);
        w.WriteNumber("totalOcorrencias", c.OcorrenciasTotal);
        w.WriteNumber("emissoresAtivos", dados.EmissoresAtivos);
        w.WriteNumber("emissoresPerdidos", dados.EmissoresPerdidos);

        w.WriteStartArray("porIED");
        foreach (var (ied, n) in c.OcorrenciasPorIED.OrderBy(k => k.Key, StringComparer.Ordinal))
        {
            ItemIED(w, ied, n);
        }

        w.WriteEndArray();

        w.WriteStartArray("condicoes");
        foreach (var cond in dados.Condicoes.OrderBy(x => x.IdCondicao))
        {
            w.WriteStartObject();
            w.WriteNumber("idCondicao", cond.IdCondicao);
            w.WriteString("descricao", cond.Descricao);
            w.WriteString("estado", cond.Estado);
            w.WriteNumber("ocorrencias", c.OcorrenciasPorCondicao.GetValueOrDefault(cond.IdCondicao));
            w.WriteStartArray("porIED");
            foreach (var ((_, ied), n) in c.OcorrenciasPorCondicaoIED
                         .Where(k => k.Key.IdCondicao == cond.IdCondicao)
                         .OrderBy(k => k.Key.ChaveIED, StringComparer.Ordinal))
            {
                ItemIED(w, ied, n);
            }

            w.WriteEndArray();
            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteEndObject();
        w.Flush();
        FimDeLinha(destino);
    }

    /// <summary>Instante atual em epoch ms UTC (campo ts do cabeçalho).</summary>
    public static long AgoraEpochMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    private static void Cabecalho(Utf8JsonWriter w, string tipo, long seq, long ts)
    {
        w.WriteStartObject();
        w.WriteString("tipo", tipo);
        w.WriteNumber("versao", Contrato.VersaoSuportada);
        w.WriteString("modulo", Contrato.ModuloProprio);
        w.WriteNumber("idOrigem", Contrato.IdOrigemProprio);
        w.WriteNumber("seq", seq);
        w.WriteNumber("ts", ts);
    }

    private static void ItemIED(Utf8JsonWriter w, string ied, long ocorrencias)
    {
        w.WriteStartObject();
        w.WriteString("chaveIED", ied);
        w.WriteNumber("ocorrencias", ocorrencias);
        w.WriteEndObject();
    }

    private static void FimDeLinha(IBufferWriter<byte> destino)
    {
        destino.GetSpan(1)[0] = (byte)'\n';
        destino.Advance(1);
    }
}
