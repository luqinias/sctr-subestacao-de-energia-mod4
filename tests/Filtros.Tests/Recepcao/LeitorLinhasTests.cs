using System.Text;
using Filtros.Net.Recepcao;

namespace Filtros.Tests.Recepcao;

public class LeitorLinhasTests
{
    [Fact]
    public void Separa_linhas_e_remove_cr()
    {
        var leitor = Leitor("a\nbc\r\n\nfim\n", limite: 100);

        Assert.Equal(["a", "bc", "", "fim"], LeTudo(leitor));
    }

    [Fact]
    public void Junta_linhas_que_chegam_aos_pedacos()
    {
        // Um byte por leitura, como em um socket lento.
        var leitor = new LeitorLinhas(new FluxoPicotado(Encoding.UTF8.GetBytes("{\"a\":1}\n{\"b\":2}\n")), 100);

        Assert.Equal(["{\"a\":1}", "{\"b\":2}"], LeTudo(leitor));
    }

    [Fact]
    public void Linha_grande_e_descartada_e_a_seguinte_e_lida()
    {
        var grande = new string('x', 300);
        var leitor = new LeitorLinhas(new FluxoPicotado(Encoding.UTF8.GetBytes($"ok1\n{grande}\nok2\n"), 7), 100);

        Assert.Equal(ResultadoLeitura.Linha, leitor.Proxima(out _));
        Assert.Equal(ResultadoLeitura.LinhaGrande, leitor.Proxima(out _));
        Assert.Equal(ResultadoLeitura.Linha, leitor.Proxima(out var linha));
        Assert.Equal("ok2", Encoding.UTF8.GetString(linha));
        Assert.Equal(ResultadoLeitura.Fim, leitor.Proxima(out _));
    }

    [Fact]
    public void Linha_exatamente_no_limite_e_aceita()
    {
        var noLimite = new string('y', 100);
        var leitor = Leitor($"{noLimite}\n{noLimite}z\n", limite: 100);

        Assert.Equal(ResultadoLeitura.Linha, leitor.Proxima(out var linha));
        Assert.Equal(100, linha.Length);
        Assert.Equal(ResultadoLeitura.LinhaGrande, leitor.Proxima(out _));
    }

    [Fact]
    public void Linha_sem_terminador_no_fim_do_fluxo_e_ignorada()
    {
        var leitor = Leitor("completa\nincompleta", limite: 100);

        Assert.Equal(["completa"], LeTudo(leitor));
        Assert.Equal(19, leitor.BytesLidos);
    }

    private static LeitorLinhas Leitor(string texto, int limite) =>
        new(new MemoryStream(Encoding.UTF8.GetBytes(texto)), limite);

    private static List<string> LeTudo(LeitorLinhas leitor)
    {
        var linhas = new List<string>();
        while (leitor.Proxima(out var linha) == ResultadoLeitura.Linha)
        {
            linhas.Add(Encoding.UTF8.GetString(linha));
        }

        return linhas;
    }

    /// <summary>Fluxo que entrega no máximo <c>pedaco</c> bytes por leitura.</summary>
    private sealed class FluxoPicotado(byte[] dados, int pedaco = 1) : MemoryStream(dados)
    {
        public override int Read(byte[] buffer, int offset, int count) => base.Read(buffer, offset, Math.Min(count, pedaco));
    }
}
