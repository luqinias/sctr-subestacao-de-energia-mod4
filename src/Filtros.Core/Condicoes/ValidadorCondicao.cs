using Filtros.Core.Pacotes;

namespace Filtros.Core.Condicoes;

/// <summary>Expressão já validada: imutável, com a forma canônica e os tipos de pacote aplicáveis.</summary>
public sealed class ExpressaoValidada
{
    internal ExpressaoValidada(IReadOnlyList<Termo> termos, IReadOnlyList<string> declarados, IReadOnlyList<string> inferidos, IReadOnlyList<string> aplicaveis, RegraTemporal? temporal = null)
    {
        Termos = termos;
        TiposDeclarados = declarados;
        TiposInferidos = inferidos;
        TiposAplicaveis = aplicaveis;
        Temporal = temporal;
        var baseCanonica = string.Join(" && ", termos);
        TextoCanonico = temporal?.Canonica(baseCanonica) ?? baseCanonica;
    }

    /// <summary>Parte temporal da regra (adicional A12), ou null numa regra simples.</summary>
    public RegraTemporal? Temporal { get; }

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
    public bool Avalia(Pacote pacote, out bool anomalia) => AvaliaTermos(Termos, pacote, out anomalia);

    /// <summary>Avalia uma lista de termos (a condição-base ou a de normalização); lista vazia é verdadeira.</summary>
    public static bool AvaliaTermos(IReadOnlyList<Termo> termos, Pacote pacote, out bool anomalia)
    {
        anomalia = false;
        foreach (var termo in termos)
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

    /// <summary>Comparação numérica com a tolerância do contrato (usada também pela contagem e pelos agregados).</summary>
    public static bool ComparaNumeros(double a, Operador op, double b)
    {
        var igual = Math.Abs(a - b) <= Contrato.ToleranciaIgualdade;
        return op switch
        {
            Operador.Maior => a > b && !igual,
            Operador.Menor => a < b && !igual,
            Operador.MaiorOuIgual => a >= b || igual,
            Operador.MenorOuIgual => a <= b || igual,
            Operador.Igual => igual,
            Operador.Diferente => !igual,
            _ => false,
        };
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
        var (regra, erroSintaxe) = AnalisadorCondicao.AnalisaRegra(texto);
        if (erroSintaxe is not null)
        {
            return new(null, [erroSintaxe]);
        }

        var declarados = (tiposDeclarados ?? []).Select(t => t.Trim()).Where(t => t.Length > 0).Distinct().ToArray();
        var resultado = regra!.Forma switch
        {
            FormaTemporal.Agregado => ValidaAgregado(regra, declarados),
            FormaTemporal.Ausencia or FormaTemporal.Sequencia => ValidaApos(regra, declarados),
            _ => ValidaComBase(regra, declarados),
        };

        // A forma canônica acrescenta espaços; ela é a descricao do 104/1, limitada a 200 caracteres (TR 3.4.3.2).
        if (resultado.Expressao is { } e && e.TextoCanonico.Length > Contrato.MaximoCaracteresCondicao)
        {
            return new(null, [new ErroCondicao(CodigoErro.Sintaxe, -1,
                $"a forma canônica ({e.TextoCanonico.Length} caracteres, com os espaços em torno dos operadores) passa do limite de {Contrato.MaximoCaracteresCondicao}")]);
        }

        return resultado;
    }

    /// <summary>Regra simples, persistência/histerese e contagem: todas têm uma condição-base com termos.</summary>
    private static ResultadoValidacao ValidaComBase(RegraAnalisada regra, string[] declarados)
    {
        var (termos, inferidos, erros) = ValidaCondicao(regra.Base);
        if (erros.Count > 0)
        {
            return new(null, erros);
        }

        var (aplicaveis, erroDeclarados) = Aplicaveis(inferidos, declarados);
        if (erroDeclarados is not null)
        {
            return new(null, [erroDeclarados]);
        }

        Termo[]? normaliza = null;
        if (regra.Normaliza is not null)
        {
            var (termosN, inferidosN, errosN) = ValidaCondicao(regra.Normaliza);
            if (errosN.Count > 0)
            {
                return new(null, errosN);
            }

            if (!inferidosN.Any(aplicaveis.Contains))
            {
                return new(null, [new ErroCondicao(CodigoErro.CondicaoInatingivel, regra.Normaliza[0].Posicao,
                    $"a normalização só vale em {string.Join(", ", inferidosN)}, e a regra recebe {string.Join(", ", aplicaveis)}: ela nunca normalizaria")]);
            }

            normaliza = termosN;
        }

        var temporal = regra.Forma is { } forma
            ? new RegraTemporal(forma, regra.JanelaMs, normaliza, regra.OperadorLimite, regra.Limite)
            : null;
        return new(new ExpressaoValidada(termos, declarados, inferidos, aplicaveis, temporal), []);
    }

    /// <summary><c>media|max|min(campo) op X em T</c>: o campo precisa ser numérico e filtrável.</summary>
    private static ResultadoValidacao ValidaAgregado(RegraAnalisada regra, string[] declarados)
    {
        var campo = CatalogoCampos.NomeCanonico(regra.CampoAgregado!) ?? regra.CampoAgregado!;
        var tipos = CatalogoCampos.TiposComCampoFiltravel(campo);
        if (tipos.Count == 0)
        {
            return new(null, [new ErroCondicao(CodigoErro.CampoDesconhecido, regra.PosicaoCampo, ExplicaCampoDesconhecido(campo))]);
        }

        if (CatalogoCampos.Campo(tipos[0], campo)!.Tipo != TipoValor.Numero)
        {
            return new(null, [new ErroCondicao(CodigoErro.TipoIncompativel, regra.PosicaoCampo,
                $"{RegraTemporal.NomeFuncao(regra.Funcao)}(...) precisa de um campo numérico; {campo} é texto")]);
        }

        var (aplicaveis, erroDeclarados) = Aplicaveis(tipos, declarados);
        if (erroDeclarados is not null)
        {
            return new(null, [erroDeclarados]);
        }

        var temporal = new RegraTemporal(FormaTemporal.Agregado, regra.JanelaMs, null, regra.OperadorLimite, regra.Limite,
            regra.Funcao, campo);
        return new(new ExpressaoValidada([], declarados, tipos, aplicaveis, temporal), []);
    }

    /// <summary><c>apos A [onde cond] sem|com B em T por campo</c>: o campo liga o pacote A ao B.</summary>
    private static ResultadoValidacao ValidaApos(RegraAnalisada regra, string[] declarados)
    {
        var tipoA = regra.TipoA!;
        var tipoB = regra.TipoB!;
        foreach (var (tipo, pos) in new[] { (tipoA, regra.PosicaoTipoA), (tipoB, regra.PosicaoTipoB) })
        {
            if (!CatalogoCampos.TiposFiltraveis.Contains(tipo))
            {
                return new(null, [new ErroCondicao(CodigoErro.Sintaxe, pos,
                    $"o Módulo 4 não recebe pacotes {tipo}; tipos aceitos: {string.Join(", ", CatalogoCampos.TiposFiltraveis)}")]);
            }
        }

        if (tipoA == tipoB)
        {
            return new(null, [new ErroCondicao(CodigoErro.Sintaxe, regra.PosicaoTipoB, "use dois tipos de pacote diferentes")]);
        }

        Termo[] onde = [];
        if (regra.Base.Count > 0)
        {
            var (termos, inferidos, erros) = ValidaCondicao(regra.Base);
            if (erros.Count > 0)
            {
                return new(null, erros);
            }

            if (!inferidos.Contains(tipoA))
            {
                return new(null, [new ErroCondicao(CodigoErro.CondicaoInatingivel, regra.Base[0].Posicao,
                    $"o filtro onde só vale em {string.Join(", ", inferidos)}, não em {tipoA}")]);
            }

            onde = termos;
        }

        var campo = CatalogoCampos.NomeCanonico(regra.CampoCorrelacao!) ?? regra.CampoCorrelacao!;
        if (CatalogoCampos.Campo(tipoA, campo) is null || CatalogoCampos.Campo(tipoB, campo) is null)
        {
            return new(null, [new ErroCondicao(CodigoErro.CampoDesconhecido, regra.PosicaoCampo,
                $"o campo {campo} precisa existir em {tipoA} e em {tipoB} para ligar os dois pacotes")]);
        }

        string[] tipos = [tipoA, tipoB];
        var fora = declarados.Where(t => !tipos.Contains(t)).ToArray();
        if (fora.Length > 0)
        {
            return new(null, [new ErroCondicao(CodigoErro.TiposContraditorios, -1,
                $"tipo(s) declarado(s) {string.Join(", ", fora)} fora dos tipos da regra ({tipoA}, {tipoB})")]);
        }

        var temporal = new RegraTemporal(regra.Forma!.Value, regra.JanelaMs, TipoA: tipoA, TipoB: tipoB, CampoCorrelacao: campo);
        return new(new ExpressaoValidada(onde, declarados, tipos, tipos, temporal), []);
    }

    /// <summary>
    /// Passos 1.b e 1.c do Evento 3 sobre uma lista de termos: nomes canônicos, um erro por termo (para mostrar todos de
    /// uma vez) e a interseção dos tipos que contêm cada campo.
    /// </summary>
    private static (Termo[] Termos, string[] Inferidos, List<ErroCondicao> Erros) ValidaCondicao(IReadOnlyList<Termo> digitados)
    {
        // Nomes de campo sem diferenciar maiúsculas (enunciado: "IA > 300"): "IA" vira "ia" na forma canônica.
        var termos = digitados
            .Select(t => CatalogoCampos.NomeCanonico(t.Campo) is { } nome ? t with { Campo = nome } : t)
            .ToArray();
        var erros = new List<ErroCondicao>();
        foreach (var termo in termos)
        {
            if (ValidaTermo(termo) is { } erro)
            {
                erros.Add(erro);
            }
        }

        if (erros.Count > 0)
        {
            return (termos, [], erros);
        }

        IEnumerable<string> inferidos = CatalogoCampos.TiposFiltraveis;
        foreach (var termo in termos)
        {
            var tiposDoTermo = TiposDoTermo(termo);
            inferidos = inferidos.Where(tiposDoTermo.Contains).ToArray();
        }

        var lista = inferidos.ToArray();
        if (lista.Length == 0)
        {
            erros.Add(new ErroCondicao(CodigoErro.CondicaoInatingivel, -1, ExplicaInatingivel(termos)));
        }

        return (termos, lista, erros);
    }

    /// <summary>Passo 1.d: tipos declarados precisam estar nos inferidos; sem declarados, valem os inferidos.</summary>
    private static (string[] Aplicaveis, ErroCondicao? Erro) Aplicaveis(IReadOnlyList<string> inferidos, string[] declarados)
    {
        var fora = declarados.Where(t => !inferidos.Contains(t)).ToArray();
        if (fora.Length > 0)
        {
            return ([], new ErroCondicao(CodigoErro.TiposContraditorios, -1,
                $"tipo(s) declarado(s) {string.Join(", ", fora)} fora dos tipos em que a condição pode ser verdadeira ({string.Join(", ", inferidos)})"));
        }

        return (declarados.Length > 0 ? inferidos.Where(declarados.Contains).ToArray() : inferidos.ToArray(), null);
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
