using System.Globalization;
using Filtros.Core.Pacotes;

namespace Filtros.Core.Condicoes;

/// <summary>Operadores de comparação da linguagem v1.0 (TR-04 v1.2, Tabela 3.4.2.2).</summary>
public enum Operador
{
    Maior,
    Menor,
    MaiorOuIgual,
    MenorOuIgual,
    Igual,
    Diferente,
}

/// <summary>Comparação <c>campo operador literal</c>, com a posição no texto para as mensagens de erro.</summary>
/// <param name="Campo">Nome do campo do catálogo.</param>
/// <param name="Operador">Operador de comparação.</param>
/// <param name="Literal">Número ou texto.</param>
/// <param name="Posicao">Índice (a partir de 0) do início do termo no texto digitado.</param>
public sealed record Termo(string Campo, Operador Operador, Valor Literal, int Posicao)
{
    public static string Simbolo(Operador op) => op switch
    {
        Operador.Maior => ">",
        Operador.Menor => "<",
        Operador.MaiorOuIgual => ">=",
        Operador.MenorOuIgual => "<=",
        Operador.Igual => "==",
        Operador.Diferente => "!=",
        _ => throw new ArgumentOutOfRangeException(nameof(op)),
    };

    /// <summary>Forma canônica do termo: um espaço em torno do operador e texto entre aspas (TR 3.4.2.2).</summary>
    public override string ToString()
    {
        var literal = Literal.Tipo == TipoValor.Texto
            ? $"\"{Literal.Texto}\""
            : Literal.Numero.ToString("R", CultureInfo.InvariantCulture);
        return $"{Campo} {Simbolo(Operador)} {literal}";
    }
}
