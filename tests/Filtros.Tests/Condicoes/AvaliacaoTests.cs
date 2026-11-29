using Filtros.Core.Condicoes;
using Filtros.Core.Pacotes;

namespace Filtros.Tests.Condicoes;

/// <summary>Avaliação dos termos (TR-04 v1.2, Evento 2, passo c, e Tabela 3.4.2.2, linha "Execução").</summary>
public class AvaliacaoTests
{
    private static readonly Pacote P99_2 = Decodifica("""{"tipo":"99/2","versao":1,"modulo":"1","idOrigem":3,"seq":4530,"ts":1,"idMU":3,"idAtivo":"ALIM-03","modo":"EVENTO","janelaMs":17,"nPontos":32,"ia":18,"ib":12.3,"ic":15.0000004,"fasesDiscrepantes":["A"],"tsDeteccao":1}""");

    [Theory]
    [InlineData("ia > 15 && idMU == 3", true)]
    [InlineData("ia > 15 && idMU == 4", false)]
    [InlineData("ia < 15", false)]
    [InlineData("ia >= 18", true)]
    [InlineData("ia <= 18", true)]
    [InlineData("ia != 18", false)]
    [InlineData("ic == 15", true)]          // tolerância de 1e-6
    [InlineData("ic > 15", true)]           // > continua estrito
    [InlineData("ic != 15", false)]
    [InlineData("ic <= 15", true)]
    [InlineData("modo == \"EVENTO\"", true)]
    [InlineData("idAtivo != \"ALIM-03\"", false)]
    [InlineData("tipo == \"99/2\" && seq == 4530", true)]
    [InlineData("IA = 18", true)]           // notação do enunciado
    public void Avalia_os_termos(string texto, bool esperado)
    {
        var e = ValidadorCondicao.Valida(texto).Expressao!;

        Assert.Equal(esperado, e.Avalia(P99_2, out var anomalia));
        Assert.False(anomalia);
    }

    [Fact]
    public void Campo_opcional_ausente_e_falso_sem_anomalia()
    {
        var e = ValidadorCondicao.Valida("va > 0").Expressao!;

        Assert.False(e.Avalia(P99_2, out var anomalia));
        Assert.False(anomalia);
    }

    [Fact]
    public void Valor_com_tipo_inesperado_e_falso_com_anomalia()
    {
        var p = Decodifica("""{"tipo":"99/1","versao":1,"modulo":"1","idOrigem":3,"seq":1,"ts":1,"idMU":3,"idAtivo":"A","modo":"NORMAL","janelaMs":100,"nPontos":64,"ia":"alto","ib":1,"ic":1}""");
        var e = ValidadorCondicao.Valida("ia > 15").Expressao!;

        Assert.False(e.Avalia(p, out var anomalia));
        Assert.True(anomalia);
    }

    [Fact]
    public void Curto_circuito_nao_ve_o_segundo_termo()
    {
        // O primeiro termo é falso; a anomalia do segundo (ia texto) não é contada.
        var p = Decodifica("""{"tipo":"99/1","versao":1,"modulo":"1","idOrigem":3,"seq":1,"ts":1,"idMU":4,"idAtivo":"A","modo":"NORMAL","janelaMs":100,"nPontos":64,"ia":"alto","ib":1,"ic":1}""");
        var e = ValidadorCondicao.Valida("idMU == 3 && ia > 15").Expressao!;

        Assert.False(e.Avalia(p, out var anomalia));
        Assert.False(anomalia);
    }

    private static Pacote Decodifica(string linha) => DecodificadorPacote.Decodifica(linha).Pacote!;
}
