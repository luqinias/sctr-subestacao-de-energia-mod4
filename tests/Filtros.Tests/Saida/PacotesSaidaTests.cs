using System.Buffers;
using System.Text;
using System.Text.Json;
using Filtros.Core.Estatistica;
using Filtros.Core.Saida;

namespace Filtros.Tests.Saida;

/// <summary>Formato dos pacotes enviados ao Módulo 3 (TR-04 v1.2, Tabelas 3.4.3.2, 3.4.4.2 e 3.4.6.2).</summary>
public class PacotesSaidaTests
{
    [Fact]
    public void Pacote_104_1_igual_ao_exemplo_do_TR()
    {
        var linha = Escreve(w => PacotesSaida.Escreve104_1(w, 15, 1792790360330,
            new Notificacao104(7, "ia > 15 && idMU == 3", "99/2", "1", 3, 4530, 0)));

        Assert.Equal(
            """{"tipo":"104/1","versao":1,"modulo":"4","idOrigem":1,"seq":15,"ts":1792790360330,"idCondicao":7,"descricao":"ia > 15 && idMU == 3","tipoDisparo":"99/2","moduloDisparo":"1","idOrigemDisparo":3,"seqDisparo":4530}""" + "\n",
            linha);
    }

    [Fact]
    public void Heartbeat_do_modulo_4()
    {
        var linha = Escreve(w => PacotesSaida.EscreveHeartbeat(w, 16, 1792790360500));

        Assert.Equal("""{"tipo":"1/1","versao":1,"modulo":"4","idOrigem":1,"seq":16,"ts":1792790360500,"intervaloMs":1000}""" + "\n", linha);
    }

    [Fact]
    public void Descricao_com_aspas_e_escapada_e_fica_em_uma_linha()
    {
        var linha = Escreve(w => PacotesSaida.Escreve104_1(w, 1, 1,
            new Notificacao104(2, "funcao == \"50\" && correnteA > 200", "101/1", "2", 1, 78, 0)));

        Assert.Single(linha.Split('\n', StringSplitOptions.RemoveEmptyEntries));
        using var doc = JsonDocument.Parse(linha);
        Assert.Equal("funcao == \"50\" && correnteA > 200", doc.RootElement.GetProperty("descricao").GetString());
    }

    [Fact]
    public void Relatorio_104_2_com_somas_coerentes()
    {
        var c = new Contadores();
        for (var i = 0; i < 5; i++)
        {
            c.RegistraRecebido("99/2", "1#3", "3");
        }

        c.RegistraOcorrencia(1, "3", suprimida: false);
        c.RegistraOcorrencia(1, "3", suprimida: true);
        c.RegistraOcorrencia(2, "6#3", suprimida: false);
        c.RegistraOcorrencia(9, "7", suprimida: false); // condição 9 já removida: fica só nos totais
        var dados = new DadosRelatorio(c.Instantaneo(),
            [new CondicaoRelatorio(2, "funcao == \"50\"", "PAUSADA"), new CondicaoRelatorio(1, "ia > 15 && idMU == 3", "ATIVA")], 12, 1);

        var linha = Escreve(w => PacotesSaida.Escreve104_2(w, 16, 1792790360500, dados));

        using var doc = JsonDocument.Parse(linha);
        var r = doc.RootElement;
        Assert.Equal("104/2", r.GetProperty("tipo").GetString());
        Assert.Equal(500, r.GetProperty("intervaloMs").GetInt32());
        Assert.Equal(5, r.GetProperty("pacotesRecebidos").GetInt64());
        Assert.Equal(4, r.GetProperty("totalOcorrencias").GetInt64());
        Assert.Equal(12, r.GetProperty("emissoresAtivos").GetInt32());
        Assert.Equal(1, r.GetProperty("emissoresPerdidos").GetInt32());
        Assert.Equal(4, r.GetProperty("porIED").EnumerateArray().Sum(i => i.GetProperty("ocorrencias").GetInt64()));
        var condicoes = r.GetProperty("condicoes").EnumerateArray().ToArray();
        Assert.Equal([1, 2], condicoes.Select(x => x.GetProperty("idCondicao").GetInt32()));
        Assert.Equal(2, condicoes[0].GetProperty("ocorrencias").GetInt64());
        Assert.Equal("PAUSADA", condicoes[1].GetProperty("estado").GetString());
        Assert.Equal("6#3", condicoes[1].GetProperty("porIED")[0].GetProperty("chaveIED").GetString());
        Assert.DoesNotContain(condicoes, x => x.GetProperty("idCondicao").GetInt32() == 9);
    }

    private static string Escreve(Action<IBufferWriter<byte>> escreve)
    {
        var buffer = new ArrayBufferWriter<byte>();
        escreve(buffer);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
}
