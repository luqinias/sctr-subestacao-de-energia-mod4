using System.Globalization;
using Filtros.Core.Pacotes;

namespace Filtros.Core.Condicoes;

/// <summary>
/// Analisador léxico e sintático da linguagem de condições v1.0 (TR-04 v1.2, Tabela 3.4.2.2), por descida
/// recursiva:
/// <code>
/// condicao := termo ( "&amp;&amp;" termo )*
/// termo    := campo operador literal
/// operador := "&gt;" | "&lt;" | "&gt;=" | "&lt;=" | "==" | "!=" | "="   ("=" é sinônimo de "==")
/// literal  := numero | texto
/// numero   := ["-"] digitos ["." digitos]
/// texto    := '"' caracteres sem aspas '"'
/// </code>
/// Para no primeiro erro de sintaxe e devolve a posição dele. Só verifica a forma; o significado dos campos é
/// verificado pelo <see cref="ValidadorCondicao"/>.
/// </summary>
public sealed class AnalisadorCondicao
{
    private readonly string _texto;
    private int _pos;

    private AnalisadorCondicao(string texto)
    {
        _texto = texto;
    }

    /// <summary>Analisa o texto; devolve os termos ou um erro de sintaxe.</summary>
    public static (IReadOnlyList<Termo> Termos, ErroCondicao? Erro) Analisa(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);
        if (texto.Length > Contrato.MaximoCaracteresCondicao)
        {
            return ([], Sintaxe(Contrato.MaximoCaracteresCondicao,
                $"a condição tem {texto.Length} caracteres; o limite é {Contrato.MaximoCaracteresCondicao}"));
        }

        try
        {
            return (new AnalisadorCondicao(texto).Condicao(), null);
        }
        catch (ErroSintaxe e)
        {
            return ([], e.Erro);
        }
    }

    /// <summary>
    /// Analisa uma regra completa: a condição simples (como em <see cref="Analisa"/>) ou uma das formas temporais
    /// (adicional A12):
    /// <code>
    /// regra    := "conta" "(" condicao ")" op numero "em" duracao
    ///           | ("media" | "max" | "min") "(" campo ")" op numero "em" duracao
    ///           | "apos" tipo [ "onde" condicao ] ("sem" | "com") tipo "em" duracao "por" campo
    ///           | condicao [ "por" duracao ] [ "normaliza" condicao ]
    /// duracao  := numero ("ms" | "s")            (de 1 ms a 60 s)
    /// tipo     := digitos "/" digitos            (ex.: 102/10)
    /// </code>
    /// "após" e "média" também são aceitos. Só verifica a forma; o <see cref="ValidadorCondicao"/> verifica o resto.
    /// </summary>
    public static (RegraAnalisada? Regra, ErroCondicao? Erro) AnalisaRegra(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);
        if (texto.Length > Contrato.MaximoCaracteresCondicao)
        {
            return (null, Sintaxe(Contrato.MaximoCaracteresCondicao,
                $"a condição tem {texto.Length} caracteres; o limite é {Contrato.MaximoCaracteresCondicao}"));
        }

        try
        {
            return (new AnalisadorCondicao(texto).Regra(), null);
        }
        catch (ErroSintaxe e)
        {
            return (null, e.Erro);
        }
    }

    private RegraAnalisada Regra()
    {
        PulaEspacos();
        if (Fim)
        {
            throw Falha(_pos, "a condição está vazia");
        }

        var inicio = _pos;
        if (LePalavra("conta") && ProximoE('('))
        {
            return Contagem();
        }

        _pos = inicio;
        foreach (var (nome, funcao) in Funcoes)
        {
            if (LePalavra(nome) && ProximoE('('))
            {
                return Agregado(funcao);
            }

            _pos = inicio;
        }

        if (LePalavra("apos") || LePalavra("após"))
        {
            return Apos();
        }

        // condicao [por duracao] [normaliza condicao]
        var baseTermos = Condicao(paraEmPalavra: true);
        double janela = 0;
        List<Termo>? normaliza = null;
        PulaEspacos();
        if (LePalavra("por"))
        {
            janela = Duracao();
            PulaEspacos();
        }

        if (LePalavra("normaliza"))
        {
            normaliza = Condicao(paraEmPalavra: true);
            PulaEspacos();
        }

        if (!Fim)
        {
            throw Falha(_pos, $"esperava &&, por, normaliza ou o fim da condição, encontrou {Descreve(_pos)}");
        }

        return new RegraAnalisada
        {
            Base = baseTermos,
            Forma = janela > 0 || normaliza is not null ? FormaTemporal.Persistencia : null,
            JanelaMs = janela,
            Normaliza = normaliza,
        };
    }

    // "conta" "(" condicao ")" op numero "em" duracao
    private RegraAnalisada Contagem()
    {
        Le("(");
        var baseTermos = Condicao(paraEmPalavra: true);
        PulaEspacos();
        if (!Le(")"))
        {
            throw Falha(_pos, $"esperava ) para fechar o conta(...), encontrou {Descreve(_pos)}");
        }

        var (op, limite, posLimite) = Limite();
        var janela = Em();
        FimDaRegra();
        if (limite < 1 || limite != Math.Floor(limite))
        {
            throw Falha(posLimite, "a contagem compara com um número inteiro de pacotes, a partir de 1");
        }

        return new RegraAnalisada
        {
            Base = baseTermos, Forma = FormaTemporal.Contagem, JanelaMs = janela, OperadorLimite = op, Limite = limite,
        };
    }

    // ("media" | "max" | "min") "(" campo ")" op numero "em" duracao
    private RegraAnalisada Agregado(FuncaoAgregado funcao)
    {
        Le("(");
        PulaEspacos();
        var posCampo = _pos;
        var campo = Identificador("o nome de um campo numérico");
        PulaEspacos();
        if (!Le(")"))
        {
            throw Falha(_pos, $"esperava ) depois do campo, encontrou {Descreve(_pos)}");
        }

        var (op, limite, _) = Limite();
        var janela = Em();
        FimDaRegra();
        return new RegraAnalisada
        {
            Forma = FormaTemporal.Agregado, JanelaMs = janela, OperadorLimite = op, Limite = limite,
            Funcao = funcao, CampoAgregado = campo, PosicaoCampo = posCampo,
        };
    }

    // "apos" tipo [ "onde" condicao ] ("sem" | "com") tipo "em" duracao "por" campo
    private RegraAnalisada Apos()
    {
        PulaEspacos();
        var posA = _pos;
        var tipoA = TipoPacote();
        PulaEspacos();
        IReadOnlyList<Termo> onde = [];
        if (LePalavra("onde"))
        {
            onde = Condicao(paraEmPalavra: true);
            PulaEspacos();
        }

        FormaTemporal forma;
        if (LePalavra("sem"))
        {
            forma = FormaTemporal.Ausencia;
        }
        else if (LePalavra("com"))
        {
            forma = FormaTemporal.Sequencia;
        }
        else
        {
            throw Falha(_pos, $"esperava onde, sem (ausência) ou com (sequência), encontrou {Descreve(_pos)}");
        }

        PulaEspacos();
        var posB = _pos;
        var tipoB = TipoPacote();
        var janela = Em();
        PulaEspacos();
        if (!LePalavra("por"))
        {
            throw Falha(_pos, $"esperava por e o campo que liga os dois pacotes (ex.: por idComando), encontrou {Descreve(_pos)}");
        }

        PulaEspacos();
        var posCampo = _pos;
        var campo = Identificador("o campo que liga os dois pacotes (ex.: idComando)");
        FimDaRegra();
        return new RegraAnalisada
        {
            Base = onde, Forma = forma, JanelaMs = janela, TipoA = tipoA, PosicaoTipoA = posA, TipoB = tipoB,
            PosicaoTipoB = posB, CampoCorrelacao = campo, PosicaoCampo = posCampo,
        };
    }

    private (Operador Op, double Valor, int Posicao) Limite()
    {
        PulaEspacos();
        var op = Operador();
        PulaEspacos();
        var pos = _pos;
        var valor = Literal();
        if (valor.Tipo != TipoValor.Numero)
        {
            throw Falha(pos, "esperava um número");
        }

        return (op, valor.Numero, pos);
    }

    private double Em()
    {
        PulaEspacos();
        if (!LePalavra("em"))
        {
            throw Falha(_pos, $"esperava em e a janela de tempo (ex.: em 1s), encontrou {Descreve(_pos)}");
        }

        return Duracao();
    }

    // duracao := numero ("ms" | "s")
    private double Duracao()
    {
        PulaEspacos();
        var inicio = _pos;
        if (!LeDigitos())
        {
            throw Falha(inicio, $"esperava uma duração (ex.: 200ms ou 1s), encontrou {Descreve(inicio)}");
        }

        if (!Fim && Atual == '.')
        {
            _pos++;
            if (!LeDigitos())
            {
                throw Falha(inicio, "duração incompleta depois do ponto decimal");
            }
        }

        var numero = double.Parse(_texto.AsSpan(inicio, _pos - inicio), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        PulaEspacos();
        double ms;
        if (LePalavra("ms"))
        {
            ms = numero;
        }
        else if (LePalavra("s"))
        {
            ms = numero * 1000;
        }
        else
        {
            throw Falha(_pos, $"esperava a unidade da duração (ms ou s), encontrou {Descreve(_pos)}");
        }

        if (ms < RegraTemporal.JanelaMinimaMs || ms > RegraTemporal.JanelaMaximaMs)
        {
            throw Falha(inicio, "a duração deve ficar entre 1 ms e 60 s");
        }

        return ms;
    }

    // tipo := digitos "/" digitos
    private string TipoPacote()
    {
        var inicio = _pos;
        if (!LeDigitos() || !Le("/") || !LeDigitos())
        {
            throw Falha(inicio, $"esperava um tipo de pacote (ex.: 102/10), encontrou {Descreve(inicio)}");
        }

        return _texto[inicio.._pos];
    }

    private string Identificador(string oQue)
    {
        var inicio = _pos;
        if (Fim || !EhInicioIdentificador(Atual))
        {
            throw Falha(_pos, $"esperava {oQue}, encontrou {Descreve(_pos)}");
        }

        while (!Fim && EhParteIdentificador(Atual))
        {
            _pos++;
        }

        return _texto[inicio.._pos];
    }

    private void FimDaRegra()
    {
        PulaEspacos();
        if (!Fim)
        {
            throw Falha(_pos, $"esperava o fim da regra, encontrou {Descreve(_pos)}");
        }
    }

    /// <summary>Lê a palavra se ela estiver inteira na posição atual (sem ser começo de um nome maior).</summary>
    private bool LePalavra(string palavra)
    {
        if (string.Compare(_texto, _pos, palavra, 0, palavra.Length, StringComparison.OrdinalIgnoreCase) != 0)
        {
            return false;
        }

        var fim = _pos + palavra.Length;
        if (fim < _texto.Length && EhParteIdentificador(_texto[fim]))
        {
            return false;
        }

        _pos = fim;
        return true;
    }

    private bool ProximoE(char c)
    {
        PulaEspacos();
        return !Fim && Atual == c;
    }

    private static readonly (string Nome, FuncaoAgregado Funcao)[] Funcoes =
    [
        ("media", FuncaoAgregado.Media), ("média", FuncaoAgregado.Media),
        ("max", FuncaoAgregado.Max), ("min", FuncaoAgregado.Min),
    ];

    // condicao := termo ( "&&" termo )*
    // Com paraEmPalavra, termina antes de uma palavra (por, normaliza, sem, com…) ou de ")" (fim do conta(...)).
    private List<Termo> Condicao(bool paraEmPalavra = false)
    {
        PulaEspacos();
        if (Fim)
        {
            throw Falha(_pos, "a condição está vazia");
        }

        var termos = new List<Termo> { Termo() };
        while (true)
        {
            PulaEspacos();
            if (Fim)
            {
                return termos;
            }

            var inicio = _pos;
            if (Le("&&"))
            {
                PulaEspacos();
                if (termos.Count == Contrato.MaximoTermos)
                {
                    throw Falha(_pos, $"mais de {Contrato.MaximoTermos} termos; o limite é {Contrato.MaximoTermos}");
                }

                termos.Add(Termo());
                continue;
            }

            if (paraEmPalavra && (EhInicioIdentificador(Atual) || Atual == ')'))
            {
                return termos; // a regra continua (por, normaliza, sem, com, ")"…)
            }

            if (Le("||"))
            {
                throw Falha(inicio, "a disjunção || está prevista para a v1.1; use só &&");
            }

            if (Atual is '(' or ')')
            {
                throw Falha(inicio, "parênteses estão previstos para a v1.1");
            }

            if (Atual == '&')
            {
                throw Falha(inicio, "use && (dois &) para ligar os termos");
            }

            throw Falha(inicio, $"esperava && ou o fim da condição, encontrou {Descreve(inicio)}");
        }
    }

    // termo := campo operador literal
    private Termo Termo()
    {
        PulaEspacos();
        var inicio = _pos;
        if (Fim)
        {
            throw Falha(_pos, "esperava um campo depois de &&");
        }

        if (!EhInicioIdentificador(Atual))
        {
            throw Falha(_pos, $"esperava o nome de um campo, encontrou {Descreve(_pos)}");
        }

        while (!Fim && EhParteIdentificador(Atual))
        {
            _pos++;
        }

        var campo = _texto[inicio.._pos];
        PulaEspacos();
        var op = Operador();
        PulaEspacos();
        var literal = Literal();
        return new Termo(campo, op, literal, inicio);
    }

    private Operador Operador()
    {
        var inicio = _pos;
        if (Le(">=")) return Condicoes.Operador.MaiorOuIgual;
        if (Le("<=")) return Condicoes.Operador.MenorOuIgual;
        if (Le("==")) return Condicoes.Operador.Igual;
        if (Le("!=")) return Condicoes.Operador.Diferente;
        if (Le(">")) return Condicoes.Operador.Maior;
        if (Le("<")) return Condicoes.Operador.Menor;
        if (Le("=")) return Condicoes.Operador.Igual; // sinônimo de ==, como no enunciado do professor ("<, = ou >")

        throw Falha(inicio, $"esperava um operador (>, <, >=, <=, == ou =, !=), encontrou {Descreve(inicio)}");
    }

    // literal := numero | texto
    private Valor Literal()
    {
        var inicio = _pos;
        if (Fim)
        {
            throw Falha(_pos, "esperava um número ou um texto entre aspas duplas");
        }

        if (Atual == '"')
        {
            _pos++;
            var fimTexto = _texto.IndexOf('"', _pos);
            if (fimTexto < 0)
            {
                throw Falha(inicio, "texto sem a aspa de fechamento");
            }

            var conteudo = _texto[_pos..fimTexto];
            _pos = fimTexto + 1;
            return Valor.DeTexto(conteudo);
        }

        if (Atual == '\'')
        {
            throw Falha(inicio, "use aspas duplas (\") para texto");
        }

        // numero := ["-"] digitos ["." digitos]
        if (Atual == '-')
        {
            _pos++;
        }

        if (!LeDigitos())
        {
            throw Falha(inicio, EhInicioIdentificador(_texto[inicio])
                ? "texto deve estar entre aspas duplas"
                : $"esperava um número ou um texto entre aspas duplas, encontrou {Descreve(inicio)}");
        }

        if (!Fim && Atual == '.')
        {
            _pos++;
            if (!LeDigitos())
            {
                throw Falha(inicio, "número incompleto depois do ponto decimal");
            }
        }

        if (!Fim && (EhParteIdentificador(Atual) || Atual == '.'))
        {
            throw Falha(inicio, "número malformado (use ponto como separador decimal, ex.: 15.5)");
        }

        return Valor.DeNumero(double.Parse(_texto.AsSpan(inicio, _pos - inicio), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture));
    }

    private bool LeDigitos()
    {
        var inicio = _pos;
        while (!Fim && char.IsAsciiDigit(Atual))
        {
            _pos++;
        }

        return _pos > inicio;
    }

    private bool Fim => _pos >= _texto.Length;

    private char Atual => _texto[_pos];

    private bool Le(string simbolo)
    {
        if (string.CompareOrdinal(_texto, _pos, simbolo, 0, simbolo.Length) == 0)
        {
            _pos += simbolo.Length;
            return true;
        }

        return false;
    }

    private void PulaEspacos()
    {
        while (!Fim && char.IsWhiteSpace(Atual))
        {
            _pos++;
        }
    }

    private string Descreve(int pos) => pos >= _texto.Length ? "o fim do texto" : $"'{_texto[pos]}'";

    private static bool EhInicioIdentificador(char c) => char.IsAsciiLetter(c) || c == '_';

    private static bool EhParteIdentificador(char c) => char.IsAsciiLetterOrDigit(c) || c == '_';

    private static ErroCondicao Sintaxe(int pos, string motivo) => new(CodigoErro.Sintaxe, pos, motivo);

    private static ErroSintaxe Falha(int pos, string motivo) => new(Sintaxe(pos, motivo));

    private sealed class ErroSintaxe(ErroCondicao erro) : Exception(erro.Motivo)
    {
        public ErroCondicao Erro { get; } = erro;
    }
}

/// <summary>Resultado sintático de <see cref="AnalisadorCondicao.AnalisaRegra"/> (ainda sem validar os campos).</summary>
public sealed record RegraAnalisada
{
    /// <summary>Condição-base: a regra simples, a de dentro do conta(...) ou o filtro onde do apos (pode ser vazia).</summary>
    public IReadOnlyList<Termo> Base { get; init; } = [];

    /// <summary>Null = regra simples, sem parte temporal.</summary>
    public FormaTemporal? Forma { get; init; }

    public double JanelaMs { get; init; }

    public IReadOnlyList<Termo>? Normaliza { get; init; }

    public Operador OperadorLimite { get; init; }

    public double Limite { get; init; }

    public FuncaoAgregado Funcao { get; init; }

    public string? CampoAgregado { get; init; }

    public string? TipoA { get; init; }

    public int PosicaoTipoA { get; init; }

    public string? TipoB { get; init; }

    public int PosicaoTipoB { get; init; }

    public string? CampoCorrelacao { get; init; }

    /// <summary>Posição do campo do agregado ou do campo de correlação.</summary>
    public int PosicaoCampo { get; init; }
}
