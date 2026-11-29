using Filtros.Core;

namespace Filtros.Tests;

/// <summary>Confere as constantes do módulo contra o TR-04 v1.2.</summary>
public class ContratoTests
{
    [Fact]
    public void Portas_seguem_o_contrato()
    {
        Assert.Equal(5400, Contrato.PortaModulo4);
        Assert.Equal(5300, Contrato.PortaModulo3);
    }

    [Fact]
    public void Tempos_seguem_o_TR()
    {
        Assert.Equal(500, Contrato.IntervaloReconexaoMs);
        Assert.Equal(1000, Contrato.IntervaloHeartbeatMs);
        Assert.Equal(500, Contrato.IntervaloRelatorioMs);
        Assert.True(Contrato.LimiteAtrasadaMs < Contrato.LimitePerdidaMs);
        Assert.Equal(3000, Contrato.LimitePerdidaMs);
    }

    [Fact]
    public void Recebe_os_oito_tipos_do_contrato()
    {
        Assert.Equal(8, Contrato.TiposRecebidos.Count);
        Assert.Equal(Contrato.TiposRecebidos.Count, Contrato.TiposRecebidos.Distinct().Count());
    }
}
