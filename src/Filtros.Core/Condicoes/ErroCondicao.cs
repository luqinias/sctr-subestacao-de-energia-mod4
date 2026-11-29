namespace Filtros.Core.Condicoes;

/// <summary>Códigos de erro da validação de condições (TR-04 v1.2, Evento 3 e Tabela 3.4.2.3).</summary>
public enum CodigoErro
{
    /// <summary>A gramática falhou (inclui os limites de 8 termos e 200 caracteres).</summary>
    Sintaxe,

    /// <summary>O campo não existe no catálogo ou não é filtrável.</summary>
    CampoDesconhecido,

    /// <summary>Literal de tipo diferente do campo, ou texto com operador diferente de == e !=.</summary>
    TipoIncompativel,

    /// <summary>Campo enumerado com valor fora da enumeração de todos os tipos que o contêm.</summary>
    ValorForaDaEnumeracao,

    /// <summary>Nenhum tipo de pacote contém todos os campos citados.</summary>
    CondicaoInatingivel,

    /// <summary>Tipo declarado pelo operador fora dos tipos inferidos.</summary>
    TiposContraditorios,
}

/// <summary>Erro com código, posição (índice a partir de 0 no texto; -1 se não se aplica) e motivo.</summary>
public sealed record ErroCondicao(CodigoErro Codigo, int Posicao, string Motivo)
{
    /// <summary>Código no formato do TR, ex.: CAMPO_DESCONHECIDO.</summary>
    public string CodigoTR => Codigo switch
    {
        CodigoErro.Sintaxe => "SINTAXE",
        CodigoErro.CampoDesconhecido => "CAMPO_DESCONHECIDO",
        CodigoErro.TipoIncompativel => "TIPO_INCOMPATIVEL",
        CodigoErro.ValorForaDaEnumeracao => "VALOR_FORA_DA_ENUMERACAO",
        CodigoErro.CondicaoInatingivel => "CONDICAO_INATINGIVEL",
        CodigoErro.TiposContraditorios => "TIPOS_CONTRADITORIOS",
        _ => Codigo.ToString(),
    };

    /// <summary>Texto para a interface: código, coluna (a partir de 1) e motivo.</summary>
    public override string ToString() =>
        Posicao >= 0 ? $"{CodigoTR} (coluna {Posicao + 1}): {Motivo}" : $"{CodigoTR}: {Motivo}";
}
