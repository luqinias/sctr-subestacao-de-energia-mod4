using Filtros.Core.Pacotes;

namespace Filtros.Core.Condicoes;

/// <summary>Expressão já validada: imutável, com a forma canônica e os tipos de pacote aplicáveis.</summary>
public sealed class ExpressaoValidada
{
    internal ExpressaoValidada(IReadOnlyList<Termo> termos, IReadOnlyList<string> declarados, IReadOnlyList<string> inferidos, IReadOnlyList<string> aplicaveis)
    {
        Termos = termos;
        TiposDeclarados = declarados;
        TiposInferidos = inferidos;
        TiposAplicaveis = aplicaveis;
        TextoCanonico = string.Join(" && ", termos);
    }

    public IReadOnlyList<Termo> Termos { get; }

    /// <summary>Forma canônica (descricao do 104/1): termos separados por " &amp;&amp; " (TR 3.4.2.2).</summary>
    public string TextoCanonico { get; }

    /// <summary>Tipos informados pelo operador (vazio se não informou).</summary>
    public IReadOnlyList<string> TiposDeclarados { get; }

    /// <summary>Interseção dos tipos que contêm cada campo citado (TR Evento 3, passo 1.c).</summary>
    public IReadOnlyList<string> TiposInferidos { get; }

    /// <summary>Declarados, se houver; senão os inferidos. Nunca vazio (TR Evento 3, passo 1.d).</summary>
    public IReadOnlyList<string> TiposAplicaveis { get; }

    /// <summary>
    /// Avalia os termos em ordem, com curto-circuito do &amp;&amp; (TR Evento 2, passo c):
    /// campo opcional ausente → falso; valor com tipo inesperado → falso e <paramref name="anomalia"/>;
    /// == e != entre números com tolerância de 1e-6; texto por comparação exata.
    /// </summary>
    public bool Avalia(Pacote pacote, out bool anomalia)
    {
        anomalia = false;
        foreach (var termo in Termos)
        {
            if (!pacote.TryObtem(termo.Campo, out var valor))
            {
                return false;
            }

            // Depois da validação, o tipo do literal é o tipo do campo.
            if (valor.Tipo != termo.Literal.Tipo)
            {
                anomalia = true;
                return false;
            }

            if (!Compara(valor, termo.Operador, termo.Literal))
            {
                return false;
            }
        }

        return true;
    }

    private static bool Compara(Valor valor, Operador op, Valor literal)
    {
        if (valor.Tipo == TipoValor.Texto)
        {
            var iguais = string.Equals(valor.Texto, literal.Texto, StringComparison.Ordinal);
            return op == Operador.Igual ? iguais : !iguais;
        }

        var a = valor.Numero;
        var b = literal.Numero;
        var igual = Math.Abs(a - b) <= Contrato.ToleranciaIgualdade;
        return op switch
        {
            Operador.Maior => a > b,
            Operador.Menor => a < b,
            Operador.MaiorOuIgual => a >= b || igual,
            Operador.MenorOuIgual => a <= b || igual,
            Operador.Igual => igual,
            Operador.Diferente => !igual,
            _ => false,
        };
    }
}

/// <summary>Resultado da validação: a expressão válida ou a lista de erros.</summary>
public sealed record ResultadoValidacao(ExpressaoValidada? Expressao, IReadOnlyList<ErroCondicao> Erros)
{
    public bool Valida => Expressao is not null;
}

/// <summary>
/// Validação de uma condição (TR-04 v1.2, Evento 3, passo 1, e regras semânticas da gramática):
/// <list type="number">
/// <item>sintaxe (<see cref="AnalisadorCondicao"/>);</item>
/// <item>para cada termo: campo existente e filtrável, tipo do literal compatível e valor dentro da enumeração;</item>
/// <item>inferência: interseção dos tipos que contêm cada campo; um <c>==</c> sobre campo enumerado restringe aos
/// tipos cuja enumeração contém o literal (vale também para <c>tipo == "99/2"</c>);</item>
/// <item>tipos declarados: todos precisam estar nos inferidos.</item>
/// </list>
/// Não guarda estado; a interface chama a cada alteração do texto.
/// </summary>
public static class ValidadorCondicao
{
    public static ResultadoValidacao Valida(string texto, IReadOnlyCollection<string>? tiposDeclarados = null)
    {
        var (termosDigitados, erroSintaxe) = AnalisadorCondicao.Analisa(texto);
        if (erroSintaxe is not null)
        {
            return new(null, [erroSintaxe]);
        }

        // Nomes de campo sem diferenciar maiúsculas (enunciado: "IA > 300"): "IA" vira "ia" na forma canônica.
        var termos = termosDigitados
            .Select(t => CatalogoCampos.NomeCanonico(t.Campo) is { } nome ? t with { Campo = nome } : t)
            .ToArray();

        // Passo 1.b: um erro por termo, para mostrar todos de uma vez.
        var erros = new List<ErroCondicao>();
        foreach (var termo in termos)
        {
            var erro = ValidaTermo(termo);
            if (erro is not null)
            {
                erros.Add(erro);
            }
        }

        if (erros.Count > 0)
        {
            return new(null, erros);
        }

        // Passo 1.c: inferência por interseção, na ordem do catálogo.
        IEnumerable<string> inferidos = CatalogoCampos.TiposFiltraveis;
        foreach (var termo in termos)
        {
            var tiposDoTermo = TiposDoTermo(termo);
            inferidos = inferidos.Where(tiposDoTermo.Contains).ToArray();
        }

        var listaInferidos = inferidos.ToArray();
        if (listaInferidos.Length == 0)
        {
            return new(null, [new ErroCondicao(CodigoErro.CondicaoInatingivel, -1, ExplicaInatingivel(termos))]);
        }

        // Passo 1.d: tipos declarados.
        var declarados = (tiposDeclarados ?? []).Select(t => t.Trim()).Where(t => t.Length > 0).Distinct().ToArray();
        var fora = declarados.Where(t => !listaInferidos.Contains(t)).ToArray();
        if (fora.Length > 0)
        {
            return new(null, [new ErroCondicao(CodigoErro.TiposContraditorios, -1,
                $"tipo(s) declarado(s) {string.Join(", ", fora)} fora dos tipos em que a condição pode ser verdadeira ({string.Join(", ", listaInferidos)})")]);
        }

        var aplicaveis = declarados.Length > 0
            ? listaInferidos.Where(declarados.Contains).ToArray() // mantém a ordem do catálogo
            : listaInferidos;
        var expressao = new ExpressaoValidada(termos, declarados, listaInferidos, aplicaveis);

        // A forma canônica acrescenta espaços; ela é a descricao do 104/1, limitada a 200 caracteres (TR 3.4.3.2).
        if (expressao.TextoCanonico.Length > Contrato.MaximoCaracteresCondicao)
        {
            return new(null, [new ErroCondicao(CodigoErro.Sintaxe, -1,
                $"a forma canônica ({expressao.TextoCanonico.Length} caracteres, com os espaços em torno dos operadores) passa do limite de {Contrato.MaximoCaracteresCondicao}")]);
        }

        return new(expressao, []);
    }

    private static ErroCondicao? ValidaTermo(Termo termo)
    {
        var tipos = CatalogoCampos.TiposComCampoFiltravel(termo.Campo);
        if (tipos.Count == 0)
        {
            return new ErroCondicao(CodigoErro.CampoDesconhecido, termo.Posicao, ExplicaCampoDesconhecido(termo.Campo));
        }

        var definicoes = tipos.Select(t => CatalogoCampos.Campo(t, termo.Campo)!).ToArray();
        var tipoCampo = definicoes[0].Tipo; // o catálogo usa o mesmo tipo de valor para o campo em todos os tipos
        if (tipoCampo == TipoValor.Numero && termo.Literal.Tipo != TipoValor.Numero)
        {
            return new ErroCondicao(CodigoErro.TipoIncompativel, termo.Posicao,
                $"o campo {termo.Campo} é numérico; use um número sem aspas");
        }

        if (tipoCampo == TipoValor.Texto)
        {
            if (termo.Literal.Tipo != TipoValor.Texto)
            {
                return new ErroCondicao(CodigoErro.TipoIncompativel, termo.Posicao,
                    $"o campo {termo.Campo} é texto; use um valor entre aspas duplas");
            }

            if (termo.Operador is not (Operador.Igual or Operador.Diferente))
            {
                return new ErroCondicao(CodigoErro.TipoIncompativel, termo.Posicao,
                    $"o campo {termo.Campo} é texto e só aceita == ou !=");
            }

            var enumeracoes = definicoes.Where(d => d.Enumeracao is not null).ToArray();
            if (enumeracoes.Length > 0 && !enumeracoes.Any(d => d.Enumeracao!.Contains(termo.Literal.Texto!)))
            {
                var aceitos = enumeracoes.SelectMany(d => d.Enumeracao!).Distinct().Order(StringComparer.Ordinal);
                return new ErroCondicao(CodigoErro.ValorForaDaEnumeracao, termo.Posicao,
                    $"\"{termo.Literal.Texto}\" não é valor de {termo.Campo}; valores aceitos: {string.Join(", ", aceitos)}");
            }
        }

        return null;
    }

    /// <summary>Tipos em que o termo pode ser verdadeiro.</summary>
    private static IReadOnlyList<string> TiposDoTermo(Termo termo)
    {
        var tipos = CatalogoCampos.TiposComCampoFiltravel(termo.Campo);
        if (termo.Operador != Operador.Igual || termo.Literal.Tipo != TipoValor.Texto)
        {
            return tipos;
        }

        // == sobre campo enumerado: só os tipos cuja enumeração contém o literal (ex.: modo == "MANUTENCAO").
        return tipos.Where(t =>
        {
            var enumeracao = CatalogoCampos.Campo(t, termo.Campo)!.Enumeracao;
            return enumeracao is null || enumeracao.Contains(termo.Literal.Texto!);
        }).ToArray();
    }

    private static string ExplicaCampoDesconhecido(string campo)
    {
        var listas = CatalogoCampos.Tipos.SelectMany(CatalogoCampos.CamposDoTipo).Where(c => c.Nome == campo).ToArray();
        return listas.Length > 0
            ? $"o campo {campo} existe, mas não é filtrável na v1.0 (listas e intervaloMs ficam fora do filtro)"
            : $"campo {campo} não existe no catálogo dos pacotes recebidos";
    }

    private static string ExplicaInatingivel(IReadOnlyList<Termo> termos)
    {
        var partes = termos.Select(t => $"{t} → {string.Join(", ", TiposDoTermo(t))}");
        return "nenhum tipo de pacote satisfaz todos os termos ao mesmo tempo (" + string.Join("; ", partes) + ")";
    }
}
