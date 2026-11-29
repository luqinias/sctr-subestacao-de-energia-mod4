namespace Filtros.Core.Pacotes;

/// <summary>Tipo de um valor JSON, do ponto de vista do filtro.</summary>
public enum TipoValor
{
    /// <summary>Número JSON (int, long ou float no contrato).</summary>
    Numero,

    /// <summary>Texto JSON.</summary>
    Texto,

    /// <summary>Lista JSON (harmônicas, fases): presente, mas não filtrável na v1.0 (TR 1.3, restrição 3).</summary>
    Lista,

    /// <summary>Qualquer outro valor (objeto, booleano ou null): sempre "tipo inesperado" para o filtro.</summary>
    Outro,
}

/// <summary>Valor de um campo de pacote recebido.</summary>
public readonly record struct Valor(TipoValor Tipo, double Numero, string? Texto)
{
    public static Valor DeNumero(double numero) => new(TipoValor.Numero, numero, null);

    public static Valor DeTexto(string texto) => new(TipoValor.Texto, 0, texto);

    public static readonly Valor Lista = new(TipoValor.Lista, 0, null);

    public static readonly Valor Outro = new(TipoValor.Outro, 0, null);

    public override string ToString() => Tipo switch
    {
        TipoValor.Numero => Numero.ToString(System.Globalization.CultureInfo.InvariantCulture),
        TipoValor.Texto => $"\"{Texto}\"",
        TipoValor.Lista => "[...]",
        _ => "?",
    };
}
