using System.Text;
using System.Text.Json;
using System.Text.Unicode;

namespace Filtros.Core.Pacotes;

/// <summary>Resultado da decodificação de uma linha NDJSON.</summary>
public enum StatusDecodificacao
{
    /// <summary>Pacote válido, de tipo tratado.</summary>
    Ok,

    /// <summary>Linha só com espaços: ignorada sem contar.</summary>
    LinhaVazia,

    /// <summary>Bytes que não formam UTF-8 válido: descartar (TR req. 1.1).</summary>
    Utf8Invalido,

    /// <summary>JSON malformado, truncado ou que não é um objeto: descartar (TR req. 1.1).</summary>
    JsonInvalido,

    /// <summary>Campo do cabeçalho comum ausente ou com tipo errado: descartar (TR Evento 1, passo c).</summary>
    CabecalhoInvalido,

    /// <summary>Tipo fora dos 8 tratados: ignorar e contar (TR req. 1.2).</summary>
    TipoDesconhecido,

    /// <summary>Falta campo obrigatório do corpo (sem "(opc.)" no contrato): descartar (TR req. 1.1).</summary>
    CampoObrigatorioAusente,
}

/// <summary>
/// Status e, quando houver, o pacote decodificado e um detalhe para o log. Em <see cref="StatusDecodificacao.TipoDesconhecido"/>
/// e <see cref="StatusDecodificacao.CampoObrigatorioAusente"/> o pacote traz só o cabeçalho (sem campos do corpo),
/// para o receptor registrar o seq do emissor.
/// </summary>
public readonly record struct ResultadoDecodificacao(StatusDecodificacao Status, Pacote? Pacote, string? Detalhe)
{
    /// <summary>Linhas que contam em descartadosInvalidos (TR Tabela 3.4.5.1).</summary>
    public bool Descartar => Status is StatusDecodificacao.Utf8Invalido or StatusDecodificacao.JsonInvalido
        or StatusDecodificacao.CabecalhoInvalido or StatusDecodificacao.CampoObrigatorioAusente;
}

/// <summary>
/// Decodifica uma linha NDJSON em <see cref="Pacote"/>, na ordem do Evento 1 do TR-04 v1.2 (Tabela 3.4.1.1):
/// (c) JSON e cabeçalho comum; (e) tipo tratado e campos obrigatórios do corpo.
/// Campos desconhecidos são ignorados (contrato, seção 8). Não guarda estado: pode ser usado por várias threads.
/// </summary>
public static class DecodificadorPacote
{
    private static readonly JsonReaderOptions Opcoes = new() { MaxDepth = 16 };

    /// <summary>Decodifica a linha, sem o terminador "\n".</summary>
    public static ResultadoDecodificacao Decodifica(ReadOnlySpan<byte> linha)
    {
        if (!Utf8.IsValid(linha))
        {
            return Falha(StatusDecodificacao.Utf8Invalido, "UTF-8 inválido");
        }

        if (linha.Trim(" \t\r"u8).IsEmpty)
        {
            return new(StatusDecodificacao.LinhaVazia, null, null);
        }

        var campos = new Dictionary<string, Valor>(24, StringComparer.Ordinal);
        try
        {
            var leitor = new Utf8JsonReader(linha, Opcoes);
            if (!leitor.Read() || leitor.TokenType != JsonTokenType.StartObject)
            {
                return Falha(StatusDecodificacao.JsonInvalido, "a linha não é um objeto JSON");
            }

            while (leitor.Read() && leitor.TokenType == JsonTokenType.PropertyName)
            {
                var nome = leitor.GetString()!;
                leitor.Read();
                campos[nome] = LeValor(ref leitor);
            }

            if (leitor.TokenType != JsonTokenType.EndObject || leitor.Read())
            {
                return Falha(StatusDecodificacao.JsonInvalido, "conteúdo depois do objeto JSON");
            }
        }
        catch (JsonException e)
        {
            return Falha(StatusDecodificacao.JsonInvalido, e.Message);
        }
        catch (FormatException e) // número fora da faixa do double (ex.: 1e999)
        {
            return Falha(StatusDecodificacao.JsonInvalido, e.Message);
        }

        // (c) Cabeçalho comum: obrigatório e com o tipo certo em todo pacote.
        if (!Texto(campos, "tipo", out var tipo) || !Inteiro(campos, "versao", out var versao)
            || !Texto(campos, "modulo", out var modulo) || !Inteiro(campos, "idOrigem", out var idOrigem)
            || !Inteiro(campos, "seq", out var seq) || !Inteiro(campos, "ts", out var ts)
            || versao is < int.MinValue or > int.MaxValue || idOrigem is < int.MinValue or > int.MaxValue)
        {
            return Falha(StatusDecodificacao.CabecalhoInvalido, "cabeçalho comum incompleto ou com tipo errado");
        }

        // (e) Só os 8 tipos tratados seguem; os demais são ignorados.
        var definicoes = CatalogoCampos.CamposDoTipo(tipo);
        if (definicoes.Count == 0)
        {
            var desconhecido = new Pacote(tipo, (int)versao, modulo, (int)idOrigem, seq, ts, []);
            return new(StatusDecodificacao.TipoDesconhecido, desconhecido, $"tipo \"{tipo}\" não tratado");
        }

        // (e) Campos obrigatórios do corpo; os desconhecidos ficam de fora do pacote.
        var conhecidos = new Dictionary<string, Valor>(definicoes.Count, StringComparer.Ordinal);
        foreach (var def in definicoes)
        {
            if (campos.TryGetValue(def.Nome, out var valor))
            {
                conhecidos[def.Nome] = valor;
            }
            else if (def.Obrigatorio)
            {
                // Devolve só o cabeçalho: o seq conta para o emissor, mas o pacote não é avaliado (ajuste 23).
                var soCabecalho = new Pacote(tipo, (int)versao, modulo, (int)idOrigem, seq, ts, []);
                return new(StatusDecodificacao.CampoObrigatorioAusente, soCabecalho, $"{tipo} sem o campo obrigatório \"{def.Nome}\"");
            }
        }

        var pacote = new Pacote(tipo, (int)versao, modulo, (int)idOrigem, seq, ts, conhecidos);
        return new(StatusDecodificacao.Ok, pacote, null);
    }

    /// <summary>Atalho para testes e simuladores: decodifica um texto.</summary>
    public static ResultadoDecodificacao Decodifica(string linha) => Decodifica(Encoding.UTF8.GetBytes(linha));

    private static Valor LeValor(ref Utf8JsonReader leitor)
    {
        switch (leitor.TokenType)
        {
            case JsonTokenType.Number:
                var numero = leitor.GetDouble();
                return double.IsFinite(numero)
                    ? Valor.DeNumero(numero)
                    : throw new FormatException("número fora da faixa do double");
            case JsonTokenType.String:
                return Valor.DeTexto(leitor.GetString()!);
            case JsonTokenType.StartArray:
                leitor.Skip();
                return Valor.Lista;
            case JsonTokenType.StartObject:
                leitor.Skip();
                return Valor.Outro;
            default: // true, false, null
                return Valor.Outro;
        }
    }

    private static bool Texto(Dictionary<string, Valor> campos, string nome, out string texto)
    {
        if (campos.TryGetValue(nome, out var v) && v.Tipo == TipoValor.Texto)
        {
            texto = v.Texto!;
            return true;
        }

        texto = string.Empty;
        return false;
    }

    private static bool Inteiro(Dictionary<string, Valor> campos, string nome, out long numero)
    {
        // Os números chegam como double; o cabeçalho exige inteiro exato (ts em ms cabe em 2^53).
        if (campos.TryGetValue(nome, out var v) && v.Tipo == TipoValor.Numero
            && Math.Floor(v.Numero) == v.Numero && Math.Abs(v.Numero) <= 9_007_199_254_740_992d)
        {
            numero = (long)v.Numero;
            return true;
        }

        numero = 0;
        return false;
    }

    private static ResultadoDecodificacao Falha(StatusDecodificacao status, string detalhe) => new(status, null, detalhe);
}
