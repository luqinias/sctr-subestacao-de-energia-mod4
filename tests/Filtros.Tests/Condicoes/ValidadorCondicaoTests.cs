using Filtros.Core.Condicoes;

namespace Filtros.Tests.Condicoes;

/// <summary>Linguagem de condições (TR-04 v1.2, Tabelas 3.4.2.2 e 3.4.2.3, testes T4 e T5).</summary>
public class ValidadorCondicaoTests
{
    // Tabela 3.4.2.3 do TR: exemplos válidos e tipos inferidos.
    [Theory]
    [InlineData("ia > 15 && idMU == 3", "99/1,99/2")]
    [InlineData("estado == \"ABERTA\"", "102/1,102/11")]
    [InlineData("funcao == \"50\" && correnteA > 200", "101/1")]
    [InlineData("modo == \"MANUTENCAO\"", "102/1,102/11")]
    [InlineData("origemComando == \"OPERADOR\"", "102/10")]
    public void Exemplos_validos_do_TR(string texto, string tipos)
    {
        var r = ValidadorCondicao.Valida(texto);

        Assert.True(r.Valida, string.Join("; ", r.Erros));
        Assert.Equal(tipos.Split(','), r.Expressao!.TiposInferidos);
        Assert.Equal(tipos.Split(','), r.Expressao.TiposAplicaveis);
    }

    // Tabela 3.4.2.3 do TR: exemplos inválidos e o código esperado.
    [Theory]
    [InlineData("modo == \"MANUTENCAO\" && ia > 15", CodigoErro.CondicaoInatingivel)]
    [InlineData("ia > 15 && estado == \"ABERTA\"", CodigoErro.CondicaoInatingivel)]
    [InlineData("ia > \"15\"", CodigoErro.TipoIncompativel)]
    [InlineData("xyz > 3", CodigoErro.CampoDesconhecido)]
    [InlineData("modo == \"ALERTA\"", CodigoErro.ValorForaDaEnumeracao)]
    [InlineData("ia > 15 || ib > 15", CodigoErro.Sintaxe)]
    public void Exemplos_invalidos_do_TR(string texto, CodigoErro codigo)
    {
        var r = ValidadorCondicao.Valida(texto);

        Assert.False(r.Valida);
        Assert.Equal(codigo, r.Erros.Single().Codigo);
    }

    [Fact]
    public void T4_dez_entradas_com_codigo_e_posicao()
    {
        var validas = new[]
        {
            "ia > 15 && idMU == 3",
            "ib >= 100.5",
            "estado != \"FECHADA\"",
            "tipo == \"99/2\" && ic < -1",
            "acao == \"ABRIR\"",
        };
        foreach (var v in validas)
        {
            Assert.True(ValidadorCondicao.Valida(v).Valida, v);
        }

        var nove = string.Join(" && ", Enumerable.Range(1, 9).Select(i => $"ia > {i}"));
        var invalidas = new (string Texto, CodigoErro Codigo, int Posicao)[]
        {
            ("ia >> 15", CodigoErro.Sintaxe, 4),
            ("ia > 15 && corrente > 3", CodigoErro.CampoDesconhecido, 11),
            ("idAtivo > 3", CodigoErro.TipoIncompativel, 0),
            ("funcao == \"52\"", CodigoErro.ValorForaDaEnumeracao, 0),
            (nove, CodigoErro.Sintaxe, nove.LastIndexOf("ia", StringComparison.Ordinal)),
        };
        foreach (var (texto, codigo, posicao) in invalidas)
        {
            var erro = ValidadorCondicao.Valida(texto).Erros.Single();
            Assert.Equal(codigo, erro.Codigo);
            Assert.Equal(posicao, erro.Posicao);
            Assert.False(string.IsNullOrWhiteSpace(erro.Motivo));
        }
    }

    [Fact]
    public void T4_ids_por_auto_incremento_sem_reutilizar()
    {
        // Cadastra 1, 2 e 3; remove a 2; a próxima recebe 4.
        var gerador = new GeradorIdCondicao();
        var ids = new List<int> { gerador.Proximo(), gerador.Proximo(), gerador.Proximo() };
        ids.Remove(2);
        ids.Add(gerador.Proximo());

        Assert.Equal([1, 3, 4], ids);
    }

    [Fact]
    public void Ids_sem_colisao_entre_threads()
    {
        var gerador = new GeradorIdCondicao();
        var ids = new System.Collections.Concurrent.ConcurrentBag<int>();
        Parallel.For(0, 10_000, _ => ids.Add(gerador.Proximo()));

        Assert.Equal(10_000, ids.Distinct().Count());
        Assert.Equal(10_000, ids.Max());
    }

    [Fact]
    public void Gerador_recarregado_continua_depois_do_maior_id()
    {
        Assert.Equal(8, new GeradorIdCondicao(ultimoUsado: 7).Proximo());
    }

    [Fact]
    public void T5_inferencia_e_tipos_declarados()
    {
        Assert.Equal(["99/1", "99/2"], ValidadorCondicao.Valida("ia > 15 && idMU == 3").Expressao!.TiposAplicaveis);
        Assert.Equal(["102/1", "102/11"], ValidadorCondicao.Valida("estado == \"ABERTA\"").Expressao!.TiposAplicaveis);
        Assert.Equal(["102/1", "102/11"], ValidadorCondicao.Valida("modo == \"MANUTENCAO\"").Expressao!.TiposAplicaveis);
        Assert.Equal(CodigoErro.CondicaoInatingivel, ValidadorCondicao.Valida("ia > 15 && estado == \"ABERTA\"").Erros.Single().Codigo);
        Assert.Equal(CodigoErro.TiposContraditorios, ValidadorCondicao.Valida("ia > 15", ["101/1"]).Erros.Single().Codigo);
    }

    [Fact]
    public void Tipo_declarado_dentro_dos_inferidos_restringe_os_aplicaveis()
    {
        var e = ValidadorCondicao.Valida("ia > 15", ["99/2"]).Expressao!;

        Assert.Equal(["99/1", "99/2"], e.TiposInferidos);
        Assert.Equal(["99/2"], e.TiposDeclarados);
        Assert.Equal(["99/2"], e.TiposAplicaveis);
    }

    [Theory]
    [InlineData("tipo == \"99/2\"", "99/2")]
    [InlineData("modo == \"EVENTO\"", "99/1,99/2")]
    [InlineData("modo != \"MANUTENCAO\"", "99/1,99/2,102/1,102/11")]
    [InlineData("idMU == 3", "99/1,99/2,101/1,101/2,102/1")]
    [InlineData("seq > 0", "99/1,99/2,101/1,101/2,102/1,102/10,102/11")]
    [InlineData("idChave == 3 && resultado == \"REJEITADO\"", "102/11")]
    public void Inferencia_por_intersecao_e_enumeracao(string texto, string tipos)
    {
        Assert.Equal(tipos.Split(','), ValidadorCondicao.Valida(texto).Expressao!.TiposInferidos);
    }

    [Theory]
    [InlineData("ia>15&&idMU==3", "ia > 15 && idMU == 3")]
    [InlineData("  ia   >=  15.50 &&idMU!=3", "ia >= 15.5 && idMU != 3")]
    [InlineData("estado!=\"ABERTA\"", "estado != \"ABERTA\"")]
    [InlineData("ic < -0.25", "ic < -0.25")]
    public void Forma_canonica(string texto, string canonico)
    {
        // A forma canônica vira a descricao do 104/1, então ela mesma também precisa ser válida.
        var e = ValidadorCondicao.Valida(texto).Expressao!;

        Assert.Equal(canonico, e.TextoCanonico);
        Assert.Equal(canonico, ValidadorCondicao.Valida(canonico).Expressao!.TextoCanonico);
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("   ", 3)]
    [InlineData("ia > ", 5)]
    [InlineData("ia 15", 3)]
    [InlineData("ia => 15", 4)]
    [InlineData("ia > 15 &&", 10)]
    [InlineData("ia > 15 & ib > 2", 8)]
    [InlineData("ia > 15 ib > 2", 8)]
    [InlineData("(ia > 15)", 0)]
    [InlineData("ia > 15.", 5)]
    [InlineData("ia > 1,5", 6)]
    [InlineData("estado == \"ABERTA", 10)]
    [InlineData("estado == 'ABERTA'", 10)]
    [InlineData("estado == ABERTA", 10)]
    [InlineData("3 > ia", 0)]
    public void Erros_de_sintaxe_com_posicao(string texto, int posicao)
    {
        var erro = ValidadorCondicao.Valida(texto).Erros.Single();

        Assert.Equal(CodigoErro.Sintaxe, erro.Codigo);
        Assert.Equal(posicao, erro.Posicao);
    }

    [Fact]
    public void Limite_de_200_caracteres()
    {
        var texto = "idAtivo == \"" + new string('A', 200) + "\"";

        var erro = ValidadorCondicao.Valida(texto).Erros.Single();

        Assert.Equal(CodigoErro.Sintaxe, erro.Codigo);
        Assert.Equal(200, erro.Posicao);
    }

    [Fact]
    public void Forma_canonica_acima_de_200_caracteres_e_recusada()
    {
        // 193 caracteres digitados, mas a forma canônica ganha 4 espaços por termo.
        var texto = "idAtivo==\"" + new string('A', 150) + "\"&&ia>1&&ib>2&&ic>3&&va>4&&vb>5";
        Assert.True(texto.Length <= 200);

        var erro = ValidadorCondicao.Valida(texto).Erros.Single();

        Assert.Equal(CodigoErro.Sintaxe, erro.Codigo);
        Assert.Contains("forma canônica", erro.Motivo, StringComparison.Ordinal);
    }

    [Fact]
    public void Oito_termos_e_o_limite()
    {
        var oito = string.Join(" && ", Enumerable.Range(1, 8).Select(i => $"ia > {i}"));

        Assert.Equal(8, ValidadorCondicao.Valida(oito).Expressao!.Termos.Count);
    }

    [Fact]
    public void Mostra_todos_os_erros_de_termo_de_uma_vez()
    {
        var r = ValidadorCondicao.Valida("xyz > 1 && ia > \"a\" && modo == \"X\"");

        Assert.Equal([CodigoErro.CampoDesconhecido, CodigoErro.TipoIncompativel, CodigoErro.ValorForaDaEnumeracao], r.Erros.Select(e => e.Codigo));
        Assert.Equal([0, 11, 23], r.Erros.Select(e => e.Posicao));
    }

    [Theory]
    [InlineData("harmA > 1", "não é filtrável")]
    [InlineData("HARMA > 1", "não é filtrável")]
    [InlineData("intervaloMs > 1", "não é filtrável")]
    public void Campo_desconhecido_explica_o_motivo(string texto, string trecho)
    {
        var erro = ValidadorCondicao.Valida(texto).Erros.Single();

        Assert.Equal(CodigoErro.CampoDesconhecido, erro.Codigo);
        Assert.Contains(trecho, erro.Motivo, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("estado > \"ABERTA\"")]
    [InlineData("estado == 3")]
    [InlineData("idEvento < \"M2\"")]
    public void Texto_so_aceita_igual_e_diferente_com_aspas(string texto)
    {
        Assert.Equal(CodigoErro.TipoIncompativel, ValidadorCondicao.Valida(texto).Erros.Single().Codigo);
    }

    // Enunciado do professor: operador "(<, = ou >)" e exemplo "IA > 300" (decisão de 2026-11-29).
    [Theory]
    [InlineData("IA > 300", "ia > 300")]
    [InlineData("ia = 15", "ia == 15")]
    [InlineData("IDMU = 3 && Ia>15", "idMU == 3 && ia > 15")]
    [InlineData("Estado = \"ABERTA\"", "estado == \"ABERTA\"")]
    [InlineData("TIPO = \"99/2\"", "tipo == \"99/2\"")]
    public void Aceita_a_notacao_do_enunciado_e_normaliza(string texto, string canonico)
    {
        var r = ValidadorCondicao.Valida(texto);

        Assert.True(r.Valida, string.Join("; ", r.Erros));
        Assert.Equal(canonico, r.Expressao!.TextoCanonico);
    }

    [Fact]
    public void Valores_de_enumeracao_continuam_exatos()
    {
        // Só o nome do campo ignora maiúsculas; os valores seguem o contrato.
        Assert.Equal(CodigoErro.ValorForaDaEnumeracao, ValidadorCondicao.Valida("estado = \"aberta\"").Erros.Single().Codigo);
    }

    [Fact]
    public void Nenhum_par_de_campos_do_catalogo_difere_so_na_caixa()
    {
        var nomes = Filtros.Core.Pacotes.CatalogoCampos.Tipos
            .SelectMany(Filtros.Core.Pacotes.CatalogoCampos.CamposDoTipo).Select(c => c.Nome).Distinct().ToArray();

        Assert.Equal(nomes.Length, nomes.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void Erro_formatado_para_a_interface()
    {
        var erro = ValidadorCondicao.Valida("xyz > 3").Erros.Single();

        Assert.StartsWith("CAMPO_DESCONHECIDO (coluna 1): ", erro.ToString(), StringComparison.Ordinal);
    }
}
