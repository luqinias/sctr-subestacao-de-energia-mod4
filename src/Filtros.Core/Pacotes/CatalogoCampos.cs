using System.Collections.Frozen;

namespace Filtros.Core.Pacotes;

/// <summary>Definição de um campo em um tipo de pacote.</summary>
/// <param name="Nome">Nome do campo no JSON.</param>
/// <param name="Tipo">Tipo do valor esperado.</param>
/// <param name="Obrigatorio">Campo sem a marca "(opc.)" no contrato (seção 6): se faltar, o pacote é descartado.</param>
/// <param name="Filtravel">Pode ser citado em uma condição (escalares; listas e intervaloMs não).</param>
/// <param name="Enumeracao">Valores aceitos neste tipo de pacote, ou null se o campo é livre.</param>
public sealed record DefinicaoCampo(
    string Nome,
    TipoValor Tipo,
    bool Obrigatorio,
    bool Filtravel,
    IReadOnlySet<string>? Enumeracao = null);

/// <summary>
/// Catálogo dos campos de cada tipo de pacote recebido na porta 5400
/// (TR-04 v1.2, tabelas 3.4.1.2 a 3.4.1.10, e Contrato de Pacotes v1.1, seção 6).
/// </summary>
public static class CatalogoCampos
{
    public const string Heartbeat = "1/1";

    private static readonly string[] Estados = ["ABERTA", "FECHADA", "INDEFINIDA", "FALHA"];

    private static readonly FrozenDictionary<string, IReadOnlyList<DefinicaoCampo>> PorTipo = Monta();

    private static readonly FrozenDictionary<string, string> NomesCanonicos = PorTipo.Values
        .SelectMany(c => c).Select(c => c.Nome).Distinct(StringComparer.Ordinal)
        .ToFrozenDictionary(n => n, n => n, StringComparer.OrdinalIgnoreCase);

    /// <summary>Tipos tratados pelo módulo (os 8 da porta 5400).</summary>
    public static IReadOnlyList<string> Tipos => Contrato.TiposRecebidos;

    /// <summary>Tipos que podem ser avaliados por condições (todos menos o heartbeat 1/1).</summary>
    public static IReadOnlyList<string> TiposFiltraveis { get; } =
        Contrato.TiposRecebidos.Where(t => t != Heartbeat).ToArray();

    /// <summary>Campos do cabeçalho comum, presentes em todo pacote (TR Tabela 3.4.1.2).</summary>
    public static IReadOnlyList<string> CamposCabecalho { get; } = ["tipo", "versao", "modulo", "idOrigem", "seq", "ts"];

    public static bool TipoConhecido(string tipo) => PorTipo.ContainsKey(tipo);

    /// <summary>Campos do tipo, com o cabeçalho comum primeiro.</summary>
    public static IReadOnlyList<DefinicaoCampo> CamposDoTipo(string tipo) =>
        PorTipo.TryGetValue(tipo, out var campos) ? campos : [];

    /// <summary>Definição do campo no tipo, ou null se o tipo não tem esse campo.</summary>
    public static DefinicaoCampo? Campo(string tipo, string nome)
    {
        foreach (var c in CamposDoTipo(tipo))
        {
            if (c.Nome == nome)
            {
                return c;
            }
        }

        return null;
    }

    /// <summary>
    /// Grafia do campo no contrato, sem diferenciar maiúsculas de minúsculas (ex.: "IA" → "ia", como no exemplo
    /// "IA > 300" do enunciado do professor). Null se nenhum campo do catálogo tem esse nome.
    /// </summary>
    public static string? NomeCanonico(string nome) => NomesCanonicos.GetValueOrDefault(nome);

    /// <summary>Tipos filtráveis que contêm o campo como filtrável (base da inferência de tipos, TR 3.4.2.1).</summary>
    public static IReadOnlyList<string> TiposComCampoFiltravel(string nome) =>
        TiposFiltraveis.Where(t => Campo(t, nome) is { Filtravel: true }).ToArray();

    /// <summary>Campos obrigatórios do corpo do tipo (sem o cabeçalho).</summary>
    public static IEnumerable<DefinicaoCampo> ObrigatoriosDoCorpo(string tipo) =>
        CamposDoTipo(tipo).Where(c => c.Obrigatorio && !CamposCabecalho.Contains(c.Nome));

    private static FrozenDictionary<string, IReadOnlyList<DefinicaoCampo>> Monta()
    {
        var medidas = new List<DefinicaoCampo>
        {
            Num("idMU"), Txt("idAtivo"), Enum("modo", "NORMAL", "EVENTO"), Num("janelaMs"), Num("nPontos"),
            Num("ia"), Num("ib"), Num("ic"),
            Num("va", opcional: true), Num("vb", opcional: true), Num("vc", opcional: true),
            Num("freq", opcional: true),
            Lista("harmA", opcional: true), Lista("harmB", opcional: true), Lista("harmC", opcional: true),
        };

        var corpos = new Dictionary<string, List<DefinicaoCampo>>
        {
            ["1/1"] = [new DefinicaoCampo("intervaloMs", TipoValor.Numero, Obrigatorio: true, Filtravel: false)],
            ["99/1"] = [.. medidas],
            ["99/2"] = [.. medidas, Lista("fasesDiscrepantes"), Num("tsDeteccao")],
            ["101/1"] =
            [
                Txt("idEvento"), Num("idMU"), Txt("idAtivo"), Enum("funcao", "50", "51"), Lista("fases"),
                Num("correnteA"), Num("pickupA"), Num("tsMedida"),
            ],
            ["101/2"] = [Txt("idEvento"), Num("idMU"), Txt("idAtivo")],
            ["102/1"] =
            [
                Num("idChave"), Txt("idAtivo"), Num("idMU"), Enum("estado", Estados), Enum("modo", "NORMAL", "MANUTENCAO"),
                Enum("estadoA", Estados, opcional: true), Enum("estadoB", Estados, opcional: true),
                Enum("estadoC", Estados, opcional: true),
            ],
            ["102/10"] =
            [
                Txt("idComando"), Num("idChave"), Enum("acao", "ABRIR", "FECHAR"),
                Enum("origemComando", "PROTECAO", "OPERADOR"), Txt("idEvento"), Num("tsMedida"),
            ],
            ["102/11"] =
            [
                Txt("idComando"), Num("idChave"), Enum("resultado", "EXECUTADO", "JA_NO_ESTADO", "REJEITADO"),
                Enum("estado", Estados), Enum("modo", "NORMAL", "MANUTENCAO"), Num("tsExecucao"),
            ],
        };

        var resultado = new Dictionary<string, IReadOnlyList<DefinicaoCampo>>();
        foreach (var (tipo, corpo) in corpos)
        {
            // O campo "tipo" é tratado como enumeração de um valor só: assim "tipo == \"99/2\"" restringe a
            // inferência a 99/2 pela mesma regra dos demais campos enumerados (TR 3.4.2.1, passo c).
            var cabecalho = new List<DefinicaoCampo>
            {
                new("tipo", TipoValor.Texto, true, tipo != Heartbeat, new HashSet<string> { tipo }),
                Num("versao"), Txt("modulo"), Num("idOrigem"), Num("seq"), Num("ts"),
            };
            resultado[tipo] = [.. cabecalho, .. corpo];
        }

        return resultado.ToFrozenDictionary(StringComparer.Ordinal);
    }

    private static DefinicaoCampo Num(string nome, bool opcional = false) => new(nome, TipoValor.Numero, !opcional, true);

    private static DefinicaoCampo Txt(string nome) => new(nome, TipoValor.Texto, true, true);

    private static DefinicaoCampo Lista(string nome, bool opcional = false) => new(nome, TipoValor.Lista, !opcional, false);

    private static DefinicaoCampo Enum(string nome, params string[] valores) =>
        new(nome, TipoValor.Texto, true, true, new HashSet<string>(valores, StringComparer.Ordinal));

    private static DefinicaoCampo Enum(string nome, string[] valores, bool opcional) =>
        new(nome, TipoValor.Texto, !opcional, true, new HashSet<string>(valores, StringComparer.Ordinal));
}
