using System.Globalization;

namespace Filtros.Core.Pacotes;

/// <summary>
/// Pacote recebido e validado (TR-04 v1.2, Tabela 3.1.2: cabeçalho comum e campos planos do tipo).
/// É imutável depois de criado, então pode ser lido por várias threads de condição ao mesmo tempo.
/// </summary>
public sealed class Pacote
{
    private readonly Dictionary<string, Valor> _campos;

    internal Pacote(string tipo, int versao, string modulo, int idOrigem, long seq, long ts, Dictionary<string, Valor> campos)
    {
        Tipo = tipo;
        Versao = versao;
        Modulo = modulo;
        IdOrigem = idOrigem;
        Seq = seq;
        Ts = ts;
        _campos = campos;
        ChaveEmissor = $"{modulo}#{idOrigem.ToString(CultureInfo.InvariantCulture)}";
        ChaveIED = campos.TryGetValue("idMU", out var idMU) && idMU.Tipo == TipoValor.Numero
            ? idMU.Numero.ToString(CultureInfo.InvariantCulture)
            : ChaveEmissor;
        IdComando = campos.TryGetValue("idComando", out var cmd) && cmd.Tipo == TipoValor.Texto ? cmd.Texto : null;
    }

    public string Tipo { get; }

    public int Versao { get; }

    public string Modulo { get; }

    public int IdOrigem { get; }

    public long Seq { get; }

    public long Ts { get; }

    /// <summary>Emissor no formato "modulo#idOrigem" (TR Tabela 3.1.2).</summary>
    public string ChaveEmissor { get; }

    /// <summary>IED para os contadores: idMU quando o pacote o contém; senão "modulo#idOrigem".</summary>
    public string ChaveIED { get; }

    /// <summary>idComando do 102/10 e do 102/11 (usado para descartar reenvios), ou null.</summary>
    public string? IdComando { get; }

    /// <summary>Campos conhecidos do pacote, inclusive os do cabeçalho.</summary>
    public IReadOnlyDictionary<string, Valor> Campos => _campos;

    /// <summary>Lê um campo; falso se o pacote não o trouxe (campo opcional ausente).</summary>
    public bool TryObtem(string campo, out Valor valor) => _campos.TryGetValue(campo, out valor);
}
