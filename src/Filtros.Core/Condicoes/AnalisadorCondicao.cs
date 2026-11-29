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

    // condicao := termo ( "&&" termo )*
    private List<Termo> Condicao()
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
