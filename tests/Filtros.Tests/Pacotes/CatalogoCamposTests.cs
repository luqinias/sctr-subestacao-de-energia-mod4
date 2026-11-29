using Filtros.Core.Pacotes;

namespace Filtros.Tests.Pacotes;

/// <summary>Catálogo contra as tabelas 3.4.1.2 a 3.4.1.10 do TR-04 v1.2.</summary>
public class CatalogoCamposTests
{
    [Fact]
    public void Heartbeat_nao_e_filtravel()
    {
        Assert.DoesNotContain("1/1", CatalogoCampos.TiposFiltraveis);
        Assert.Equal(7, CatalogoCampos.TiposFiltraveis.Count);
        Assert.False(CatalogoCampos.Campo("1/1", "intervaloMs")!.Filtravel);
    }

    [Theory]
    [InlineData("ia", new[] { "99/1", "99/2" })]
    [InlineData("estado", new[] { "102/1", "102/11" })]
    [InlineData("origemComando", new[] { "102/10" })]
    [InlineData("idMU", new[] { "99/1", "99/2", "101/1", "101/2", "102/1" })]
    [InlineData("idChave", new[] { "102/1", "102/10", "102/11" })]
    [InlineData("tsMedida", new[] { "101/1", "102/10" })]
    [InlineData("seq", new[] { "99/1", "99/2", "101/1", "101/2", "102/1", "102/10", "102/11" })]
    public void Tipos_que_contem_o_campo(string campo, string[] esperados)
    {
        Assert.Equal(esperados.Order(), CatalogoCampos.TiposComCampoFiltravel(campo).Order());
    }

    [Theory]
    [InlineData("harmA")]
    [InlineData("fasesDiscrepantes")]
    [InlineData("fases")]
    [InlineData("intervaloMs")]
    [InlineData("xyz")]
    public void Listas_e_desconhecidos_nao_sao_filtraveis(string campo)
    {
        Assert.Empty(CatalogoCampos.TiposComCampoFiltravel(campo));
    }

    [Fact]
    public void Enumeracao_de_modo_depende_do_tipo()
    {
        Assert.Equal(["EVENTO", "NORMAL"], CatalogoCampos.Campo("99/2", "modo")!.Enumeracao!.Order());
        Assert.Equal(["MANUTENCAO", "NORMAL"], CatalogoCampos.Campo("102/1", "modo")!.Enumeracao!.Order());
        Assert.Equal(["MANUTENCAO", "NORMAL"], CatalogoCampos.Campo("102/11", "modo")!.Enumeracao!.Order());
    }

    [Fact]
    public void Campo_tipo_e_enumeracao_do_proprio_tipo()
    {
        Assert.Equal(["99/2"], CatalogoCampos.Campo("99/2", "tipo")!.Enumeracao!);
    }

    [Theory]
    [InlineData("99/1", "idMU,idAtivo,modo,janelaMs,nPontos,ia,ib,ic")]
    [InlineData("99/2", "idMU,idAtivo,modo,janelaMs,nPontos,ia,ib,ic,fasesDiscrepantes,tsDeteccao")]
    [InlineData("101/1", "idEvento,idMU,idAtivo,funcao,fases,correnteA,pickupA,tsMedida")]
    [InlineData("101/2", "idEvento,idMU,idAtivo")]
    [InlineData("102/1", "idChave,idAtivo,idMU,estado,modo")]
    [InlineData("102/10", "idComando,idChave,acao,origemComando,idEvento,tsMedida")]
    [InlineData("102/11", "idComando,idChave,resultado,estado,modo,tsExecucao")]
    [InlineData("1/1", "intervaloMs")]
    public void Obrigatorios_do_corpo_seguem_o_contrato(string tipo, string esperados)
    {
        var nomes = CatalogoCampos.ObrigatoriosDoCorpo(tipo).Select(c => c.Nome);
        Assert.Equal(esperados.Split(','), nomes);
    }
}
