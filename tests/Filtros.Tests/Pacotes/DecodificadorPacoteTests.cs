using System.Text;
using Filtros.Core.Pacotes;

namespace Filtros.Tests.Pacotes;

/// <summary>Decodificação (TR-04 v1.2, Evento 1 e testes T2 e T3).</summary>
public class DecodificadorPacoteTests
{
    // Exemplos do Contrato de Pacotes v1.1 (seção 6), um por tipo recebido (teste T2).
    public static TheoryData<string, string> ExemplosDoContrato => new()
    {
        { "1/1", """{"tipo":"1/1","versao":1,"modulo":"6","idOrigem":2,"seq":88,"ts":1792790360271,"intervaloMs":1000}""" },
        { "99/1", """{"tipo":"99/1","versao":1,"modulo":"1","idOrigem":3,"seq":4521,"ts":1792790360271,"idMU":3,"idAtivo":"ALIM-03","modo":"NORMAL","janelaMs":100,"nPontos":64,"ia":12.4,"ib":12.1,"ic":12.6}""" },
        { "99/2", """{"tipo":"99/2","versao":1,"modulo":"1","idOrigem":3,"seq":4530,"ts":1792790360322,"idMU":3,"idAtivo":"ALIM-03","modo":"EVENTO","janelaMs":17,"nPontos":32,"ia":180.2,"ib":12.3,"ic":12.5,"fasesDiscrepantes":["A"],"tsDeteccao":1792790360320}""" },
        { "101/1", """{"tipo":"101/1","versao":1,"modulo":"2","idOrigem":1,"seq":78,"ts":1792790360328,"idEvento":"M2-000123","idMU":3,"idAtivo":"ALIM-03","funcao":"50","fases":["A"],"correnteA":180.2,"pickupA":100,"tsMedida":1792790360322}""" },
        { "101/2", """{"tipo":"101/2","versao":1,"modulo":"2","idOrigem":1,"seq":79,"ts":1792790361328,"idEvento":"M2-000123","idMU":3,"idAtivo":"ALIM-03"}""" },
        { "102/1", """{"tipo":"102/1","versao":1,"modulo":"6","idOrigem":3,"seq":301,"ts":1792790360350,"idChave":3,"idAtivo":"ALIM-03","idMU":3,"estado":"ABERTA","modo":"NORMAL"}""" },
        { "102/10", """{"tipo":"102/10","versao":1,"modulo":"3","idOrigem":1,"seq":12,"ts":1792790360340,"idComando":"3-12","idChave":3,"acao":"ABRIR","origemComando":"OPERADOR","idEvento":"","tsMedida":0}""" },
        { "102/11", """{"tipo":"102/11","versao":1,"modulo":"6","idOrigem":3,"seq":302,"ts":1792790360352,"idComando":"3-12","idChave":3,"resultado":"EXECUTADO","estado":"ABERTA","modo":"MANUTENCAO","tsExecucao":1792790360351}""" },
    };

    [Theory]
    [MemberData(nameof(ExemplosDoContrato))]
    public void Aceita_os_exemplos_do_contrato(string tipo, string linha)
    {
        var r = DecodificadorPacote.Decodifica(linha);

        Assert.Equal(StatusDecodificacao.Ok, r.Status);
        Assert.Equal(tipo, r.Pacote!.Tipo);
        Assert.False(r.Descartar);
    }

    [Fact]
    public void Le_cabecalho_e_campos()
    {
        var p = DecodificadorPacote.Decodifica(ExemploLinha("99/2")).Pacote!;

        Assert.Equal(1, p.Versao);
        Assert.Equal("1", p.Modulo);
        Assert.Equal(3, p.IdOrigem);
        Assert.Equal(4530, p.Seq);
        Assert.Equal(1792790360322, p.Ts);
        Assert.Equal("1#3", p.ChaveEmissor);
        Assert.Equal("3", p.ChaveIED);
        Assert.True(p.TryObtem("ia", out var ia));
        Assert.Equal(Valor.DeNumero(180.2), ia);
        Assert.True(p.TryObtem("fasesDiscrepantes", out var fases));
        Assert.Equal(TipoValor.Lista, fases.Tipo);
        Assert.True(p.TryObtem("tipo", out var tipo));
        Assert.Equal("99/2", tipo.Texto);
    }

    [Fact]
    public void ChaveIED_sem_idMU_usa_modulo_e_origem()
    {
        var p = DecodificadorPacote.Decodifica(ExemploLinha("102/10")).Pacote!;

        Assert.Equal("3#1", p.ChaveIED);
        Assert.Equal("3-12", p.IdComando);
    }

    [Fact]
    public void Campo_opcional_ausente_e_aceito_e_fica_fora_do_pacote()
    {
        var p = DecodificadorPacote.Decodifica(ExemploLinha("99/1")).Pacote!;

        Assert.False(p.TryObtem("va", out _));
    }

    [Fact]
    public void Campo_extra_e_ignorado()
    {
        var linha = ExemploLinha("99/1").Replace("\"ia\":", "\"campoExtra\":{\"a\":[1,2]},\"ia\":", StringComparison.Ordinal);
        var r = DecodificadorPacote.Decodifica(linha);

        Assert.Equal(StatusDecodificacao.Ok, r.Status);
        Assert.False(r.Pacote!.TryObtem("campoExtra", out _));
    }

    [Fact]
    public void Versao_maior_e_processada()
    {
        var r = DecodificadorPacote.Decodifica(ExemploLinha("99/1").Replace("\"versao\":1", "\"versao\":2", StringComparison.Ordinal));

        Assert.Equal(StatusDecodificacao.Ok, r.Status);
        Assert.Equal(2, r.Pacote!.Versao);
    }

    [Fact]
    public void Valor_com_tipo_inesperado_e_mantido_para_o_avaliador()
    {
        var r = DecodificadorPacote.Decodifica(ExemploLinha("99/1").Replace("\"ia\":12.4", "\"ia\":\"doze\"", StringComparison.Ordinal));

        Assert.Equal(StatusDecodificacao.Ok, r.Status);
        Assert.True(r.Pacote!.TryObtem("ia", out var ia));
        Assert.Equal(TipoValor.Texto, ia.Tipo);
    }

    [Theory]
    [InlineData("""{"tipo":"99/1","versao":1,"modulo":"1","idOrigem":1,"seq""", StatusDecodificacao.JsonInvalido)]
    [InlineData("""[1,2,3]""", StatusDecodificacao.JsonInvalido)]
    [InlineData("""{"tipo":"1/1"}{"tipo":"1/1"}""", StatusDecodificacao.JsonInvalido)]
    [InlineData("""{"tipo":"1/1","versao":1,"modulo":"6","idOrigem":2,"seq":1,"ts":1,"intervaloMs":1e999}""", StatusDecodificacao.JsonInvalido)]
    [InlineData("""{"versao":1,"modulo":"6","idOrigem":2,"seq":1,"ts":1,"intervaloMs":1000}""", StatusDecodificacao.CabecalhoInvalido)]
    [InlineData("""{"tipo":"1/1","versao":1,"modulo":6,"idOrigem":2,"seq":1,"ts":1,"intervaloMs":1000}""", StatusDecodificacao.CabecalhoInvalido)]
    [InlineData("""{"tipo":"1/1","versao":1,"modulo":"6","idOrigem":2,"seq":1.5,"ts":1,"intervaloMs":1000}""", StatusDecodificacao.CabecalhoInvalido)]
    [InlineData("""{"tipo":"999/9","versao":1,"modulo":"6","idOrigem":2,"seq":1,"ts":1}""", StatusDecodificacao.TipoDesconhecido)]
    [InlineData("""{"tipo":"1/1","versao":1,"modulo":"6","idOrigem":2,"seq":1,"ts":1}""", StatusDecodificacao.CampoObrigatorioAusente)]
    [InlineData("   ", StatusDecodificacao.LinhaVazia)]
    public void Entradas_invalidas(string linha, StatusDecodificacao esperado)
    {
        Assert.Equal(esperado, DecodificadorPacote.Decodifica(linha).Status);
    }

    [Fact]
    public void Sem_campo_obrigatorio_do_corpo_e_descartado()
    {
        // T3: um 99/1 sem ia.
        var r = DecodificadorPacote.Decodifica(ExemploLinha("99/1").Replace("\"ia\":12.4,", "", StringComparison.Ordinal));

        Assert.Equal(StatusDecodificacao.CampoObrigatorioAusente, r.Status);
        Assert.True(r.Descartar);
        Assert.Contains("ia", r.Detalhe, StringComparison.Ordinal);
    }

    [Fact]
    public void Utf8_invalido_e_descartado()
    {
        var bytes = Encoding.UTF8.GetBytes(ExemploLinha("99/1")).ToList();
        bytes.InsertRange(bytes.IndexOf((byte)'A'), [0xFF, 0xFE]); // dentro de "ALIM-03"

        var r = DecodificadorPacote.Decodifica(bytes.ToArray());

        Assert.Equal(StatusDecodificacao.Utf8Invalido, r.Status);
        Assert.True(r.Descartar);
    }

    [Fact]
    public void Tipo_desconhecido_nao_conta_como_descarte()
    {
        var r = DecodificadorPacote.Decodifica("""{"tipo":"999/9","versao":1,"modulo":"6","idOrigem":2,"seq":1,"ts":1}""");

        Assert.False(r.Descartar);
        Assert.Equal("999/9", r.Pacote!.Tipo);
    }

    private static string ExemploLinha(string tipo) =>
        (string)ExemplosDoContrato.First(l => (string)l[0] == tipo)[1];
}
