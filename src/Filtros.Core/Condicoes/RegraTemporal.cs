using System.Globalization;

namespace Filtros.Core.Condicoes;

/// <summary>Formas de regra temporal (adicional A12; inspiradas em CEP e nos atributos de alarme da ISA-18.2).</summary>
public enum FormaTemporal
{
    /// <summary><c>cond por T</c> (on-delay) e/ou <c>cond normaliza cond2</c> (histerese): episódio por emissor.</summary>
    Persistencia,

    /// <summary><c>conta(cond) op N em T</c>: quantos pacotes atenderam a cond na janela deslizante T.</summary>
    Contagem,

    /// <summary><c>media|max|min(campo) op X em T</c>: agregado do campo na janela deslizante T.</summary>
    Agregado,

    /// <summary><c>apos A [onde cond] sem B em T por campo</c>: B (com o mesmo campo) não chegou no prazo.</summary>
    Ausencia,

    /// <summary><c>apos A [onde cond] com B em T por campo</c>: B (com o mesmo campo) chegou dentro do prazo.</summary>
    Sequencia,
}

public enum FuncaoAgregado
{
    Media,
    Max,
    Min,
}

/// <summary>
/// Parte temporal de uma regra validada. A condição-base (termos da <see cref="ExpressaoValidada"/>) é a própria
/// condição na persistência, a de dentro do <c>conta(...)</c> na contagem e o filtro <c>onde</c> do tipo A nas
/// formas <c>apos</c> (vazia = sempre verdadeira). Os tempos são medidos na chegada dos pacotes (relógio monotônico
/// do M4), e não pelo <c>ts</c> do emissor, que depende do relógio de outra máquina.
/// </summary>
public sealed record RegraTemporal(
    FormaTemporal Forma,
    double JanelaMs,
    IReadOnlyList<Termo>? Normaliza = null,
    Operador OperadorLimite = Operador.Maior,
    double Limite = 0,
    FuncaoAgregado Funcao = FuncaoAgregado.Media,
    string? CampoAgregado = null,
    string? TipoA = null,
    string? TipoB = null,
    string? CampoCorrelacao = null)
{
    public const double JanelaMinimaMs = 1;
    public const double JanelaMaximaMs = 60_000;

    /// <summary>Forma canônica da regra inteira (descricao do 104/1), a partir da forma canônica da condição-base.</summary>
    public string Canonica(string baseCanonica) => Forma switch
    {
        FormaTemporal.Persistencia =>
            baseCanonica
            + (JanelaMs > 0 ? $" por {Duracao(JanelaMs)}" : "")
            + (Normaliza is { Count: > 0 } n ? $" normaliza {string.Join(" && ", n)}" : ""),
        FormaTemporal.Contagem =>
            $"conta({baseCanonica}) {Termo.Simbolo(OperadorLimite)} {Numero(Limite)} em {Duracao(JanelaMs)}",
        FormaTemporal.Agregado =>
            $"{NomeFuncao(Funcao)}({CampoAgregado}) {Termo.Simbolo(OperadorLimite)} {Numero(Limite)} em {Duracao(JanelaMs)}",
        _ =>
            $"apos {TipoA}" + (baseCanonica.Length > 0 ? $" onde {baseCanonica}" : "")
            + $" {(Forma == FormaTemporal.Ausencia ? "sem" : "com")} {TipoB} em {Duracao(JanelaMs)} por {CampoCorrelacao}",
    };

    /// <summary>Verdadeiro nas formas em que um disparo abre um episódio que depois normaliza.</summary>
    public bool TemEpisodio => Forma is FormaTemporal.Persistencia or FormaTemporal.Contagem or FormaTemporal.Agregado;

    public static string NomeFuncao(FuncaoAgregado f) => f switch
    {
        FuncaoAgregado.Media => "media",
        FuncaoAgregado.Max => "max",
        _ => "min",
    };

    /// <summary>"1s", "1.5s" ou "200ms".</summary>
    public static string Duracao(double ms) =>
        ms >= 1000 && ms % 100 == 0
            ? (ms / 1000).ToString("0.#", CultureInfo.InvariantCulture) + "s"
            : ms.ToString("0.###", CultureInfo.InvariantCulture) + "ms";

    private static string Numero(double v) => v.ToString("R", CultureInfo.InvariantCulture);
}
