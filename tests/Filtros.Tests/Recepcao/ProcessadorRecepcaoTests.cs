using System.Collections.Concurrent;
using System.Text;
using Filtros.Core.Estatistica;
using Filtros.Core.Pacotes;
using Filtros.Core.Registro;
using Filtros.Net.Recepcao;

namespace Filtros.Tests.Recepcao;

/// <summary>Evento 1 sem rede (TR-04 v1.2, testes T2, T3, T9 e T17).</summary>
public class ProcessadorRecepcaoTests
{
    private readonly Contadores _contadores = new();
    private readonly RegistroEmissores _emissores = new();
    private readonly RegistroLog _log = new();
    private readonly DestinoGravado _destino = new();
    private readonly ProcessadorRecepcao _proc;

    public ProcessadorRecepcaoTests()
    {
        _proc = new ProcessadorRecepcao(_contadores, _emissores, _log, _destino);
    }

    [Fact]
    public void T2_um_pacote_de_cada_tipo()
    {
        foreach (var linha in LinhasContrato.UmDeCadaTipo())
        {
            _proc.Processa(Encoding.UTF8.GetBytes(linha), null, 1);
        }

        var s = _contadores.Instantaneo();
        Assert.Equal(9, s.RecebidosTotal); // dois 102/10 (proteção e manual)
        Assert.Equal(2, s.RecebidosPorTipo["102/10"]);
        Assert.Equal(1, s.RecebidosPorTipo["1/1"]);
        Assert.Equal(8, _destino.Pacotes.Count); // o 1/1 não vai às condições
        Assert.DoesNotContain(_destino.Pacotes, p => p.Tipo == "1/1");
    }

    [Fact]
    public void T3_entradas_invalidas_sao_contadas_e_os_validos_seguem()
    {
        Processa(LinhasContrato.P991(1, 1));
        Processa("""{"tipo":"99/1","versao":1,"modulo":"1","idOrigem":1,"seq""");             // truncada
        Processa("""{"tipo":"999/9","versao":1,"modulo":"1","idOrigem":1,"seq":2,"ts":1}"""); // tipo desconhecido
        Processa(LinhasContrato.P991(1, 3).Replace("\"ia\":", "\"campoExtra\":1,\"ia\":", StringComparison.Ordinal));
        Processa(LinhasContrato.P991(1, 4).Replace("\"ia\":12.4,", "", StringComparison.Ordinal));  // sem ia
        _proc.LinhaGrande(null, 64 * 1024);
        Processa(LinhasContrato.P991(1, 5));

        var s = _contadores.Instantaneo();
        Assert.Equal(3, s.DescartadosInvalidos);
        Assert.Equal(1, s.IgnoradosTipoDesconhecido);
        Assert.Equal(3, s.RecebidosTotal);
        Assert.Equal(3, _log.Drena().Count(e => e.Nivel == NivelLog.Aviso));

        // O 999/9 (seq 2) e o 99/1 sem ia (seq 4) chegaram: não são lacuna (ajuste 23, invalidos.py do kit do M3).
        Assert.Equal(0, _emissores.Todos.Single().PacotesPerdidos);
        Assert.Equal(5, _emissores.Todos.Single().UltimoSeq);
    }

    [Fact]
    public void Cabecalho_valido_registra_o_seq_mesmo_ignorado_ou_descartado()
    {
        Processa("""{"tipo":"999/9","versao":1,"modulo":"6","idOrigem":4,"seq":7,"ts":1}""");
        var emissor = _emissores.Todos.Single();
        Assert.Equal(7, emissor.UltimoSeq);
        Assert.Equal(EstadoEmissor.Ativo, emissor.Estado);
        Assert.Equal(0, _contadores.Instantaneo().RecebidosTotal);

        // Corpo incompleto com o mesmo seq: chegou de novo, então é duplicado (como no servidor_teste.py do M3).
        Processa("""{"tipo":"102/1","versao":1,"modulo":"6","idOrigem":4,"seq":7,"ts":1,"idChave":4}""");
        Processa("""{"tipo":"102/1","versao":1,"modulo":"6","idOrigem":4,"seq":8,"ts":1,"idChave":4}""");
        var s = _contadores.Instantaneo();
        Assert.Equal(1, s.Duplicados);
        Assert.Equal(1, s.DescartadosInvalidos);
        Assert.Equal(0, emissor.PacotesPerdidos);
        Assert.Empty(_destino.Pacotes); // nada disso vai às condições
    }

    [Fact]
    public void T9_lacuna_de_seq_100_para_105_conta_quatro_perdidos()
    {
        Processa(LinhasContrato.P991(2, 100));
        Processa(LinhasContrato.P991(2, 105));

        Assert.Equal(4, _emissores.Todos.Single().PacotesPerdidos);
    }

    [Fact]
    public void Seq_menor_e_reinicio_sem_lacuna_falsa()
    {
        Processa(LinhasContrato.P991(2, 500));
        Processa(LinhasContrato.P991(2, 1));
        Processa(LinhasContrato.P991(2, 2));

        Assert.Equal(0, _emissores.Todos.Single().PacotesPerdidos);
        Assert.Equal(3, _contadores.Instantaneo().RecebidosTotal);
    }

    [Fact]
    public void T17_duplicatas_e_versao()
    {
        // 99/1 repetido com o mesmo seq.
        Processa(LinhasContrato.P991(1, 10));
        Processa(LinhasContrato.P991(1, 10));
        // 102/10 reenviado 3 vezes com o mesmo idComando e seq novos.
        Processa(LinhasContrato.P10210(seq: 20, idComando: "2-20"));
        Processa(LinhasContrato.P10210(seq: 21, idComando: "2-20"));
        Processa(LinhasContrato.P10210(seq: 22, idComando: "2-20"));
        // 102/11 repetido pelo Módulo 6 a cada reenvio.
        Processa(LinhasContrato.P10211(seq: 30, idComando: "2-20"));
        Processa(LinhasContrato.P10211(seq: 31, idComando: "2-20"));
        Processa(LinhasContrato.P10211(seq: 32, idComando: "2-20"));
        // versao 2 de dois emissores, dois pacotes cada.
        Processa(LinhasContrato.P991(3, 1, versao: 2));
        Processa(LinhasContrato.P991(3, 2, versao: 2));
        Processa(LinhasContrato.P991(4, 1, versao: 2));
        Processa(LinhasContrato.P991(4, 2, versao: 2));

        var s = _contadores.Instantaneo();
        Assert.Equal(1 + 2 + 2, s.Duplicados);
        Assert.Equal(1 + 1 + 1 + 4, s.RecebidosTotal);
        Assert.Single(_destino.Pacotes, p => p.Tipo == "102/10");
        Assert.Equal(2, s.AvisosVersao);
        Assert.Equal(2, _log.Drena().Count(e => e.Mensagem.Contains("versao 2", StringComparison.Ordinal)));
        Assert.All(_emissores.Todos, e => Assert.Equal(0, e.PacotesPerdidos)); // sem lacuna falsa
    }

    [Fact]
    public void Mesmo_idComando_em_tipos_diferentes_nao_e_duplicata()
    {
        // O mesmo idComando no 102/10 (M2) e no 102/11 (M6) vem de emissores distintos.
        Processa(LinhasContrato.P10210(seq: 1, idComando: "2-1"));
        Processa(LinhasContrato.P10211(seq: 1, idComando: "2-1"));

        Assert.Equal(0, _contadores.Instantaneo().Duplicados);
    }

    [Fact]
    public void Receptores_em_paralelo_nao_perdem_contagem()
    {
        const int emissores = 22;
        const int porEmissor = 3000;
        Parallel.For(1, emissores + 1, id =>
        {
            for (var seq = 1; seq <= porEmissor; seq++)
            {
                Processa(LinhasContrato.P991(id, seq));
            }
        });

        var s = _contadores.Instantaneo();
        Assert.Equal(emissores * porEmissor, s.RecebidosTotal);
        Assert.Equal(emissores * porEmissor, _destino.Pacotes.Count);
        Assert.Equal(emissores, _emissores.Todos.Count);
        Assert.All(_emissores.Todos, e => Assert.Equal(0, e.PacotesPerdidos));
    }

    private void Processa(string linha) => _proc.Processa(Encoding.UTF8.GetBytes(linha), null, 1);

    private sealed class DestinoGravado : IDestinoPacotes
    {
        public ConcurrentBag<Pacote> Pacotes { get; } = [];

        public void Publica(Pacote pacote, long chegadaTicks) => Pacotes.Add(pacote);
    }
}

/// <summary>Linhas NDJSON no formato do Contrato de Pacotes v1.1.</summary>
internal static class LinhasContrato
{
    public static string P991(int idMU, long seq, int versao = 1, double ia = 12.4) =>
        $$"""{"tipo":"99/1","versao":{{versao}},"modulo":"1","idOrigem":{{idMU}},"seq":{{seq}},"ts":1792790360271,"idMU":{{idMU}},"idAtivo":"ALIM-03","modo":"NORMAL","janelaMs":100,"nPontos":64,"ia":{{ia.ToString(System.Globalization.CultureInfo.InvariantCulture)}},"ib":12.1,"ic":12.6}""";

    public static string P10210(long seq, string idComando, string modulo = "2") =>
        $$"""{"tipo":"102/10","versao":1,"modulo":"{{modulo}}","idOrigem":1,"seq":{{seq}},"ts":1792790360340,"idComando":"{{idComando}}","idChave":3,"acao":"ABRIR","origemComando":"PROTECAO","idEvento":"M2-000123","tsMedida":1792790360322}""";

    public static string P10211(long seq, string idComando) =>
        $$"""{"tipo":"102/11","versao":1,"modulo":"6","idOrigem":3,"seq":{{seq}},"ts":1792790360352,"idComando":"{{idComando}}","idChave":3,"resultado":"EXECUTADO","estado":"ABERTA","modo":"NORMAL","tsExecucao":1792790360351}""";

    public static string HB(string modulo, int idOrigem, long seq) =>
        $$"""{"tipo":"1/1","versao":1,"modulo":"{{modulo}}","idOrigem":{{idOrigem}},"seq":{{seq}},"ts":1792790360271,"intervaloMs":1000}""";

    public static IEnumerable<string> UmDeCadaTipo() =>
    [
        HB("6", 2, 88),
        P991(3, 4521),
        """{"tipo":"99/2","versao":1,"modulo":"1","idOrigem":3,"seq":4530,"ts":1792790360322,"idMU":3,"idAtivo":"ALIM-03","modo":"EVENTO","janelaMs":17,"nPontos":32,"ia":180.2,"ib":12.3,"ic":12.5,"fasesDiscrepantes":["A"],"tsDeteccao":1792790360320}""",
        """{"tipo":"101/1","versao":1,"modulo":"2","idOrigem":1,"seq":78,"ts":1792790360328,"idEvento":"M2-000123","idMU":3,"idAtivo":"ALIM-03","funcao":"50","fases":["A"],"correnteA":180.2,"pickupA":100,"tsMedida":1792790360322}""",
        """{"tipo":"101/2","versao":1,"modulo":"2","idOrigem":1,"seq":79,"ts":1792790361328,"idEvento":"M2-000123","idMU":3,"idAtivo":"ALIM-03"}""",
        """{"tipo":"102/1","versao":1,"modulo":"6","idOrigem":3,"seq":301,"ts":1792790360350,"idChave":3,"idAtivo":"ALIM-03","idMU":3,"estado":"ABERTA","modo":"MANUTENCAO"}""",
        P10210(seq: 80, idComando: "2-80"),
        """{"tipo":"102/10","versao":1,"modulo":"3","idOrigem":1,"seq":12,"ts":1792790360340,"idComando":"3-12","idChave":3,"acao":"ABRIR","origemComando":"OPERADOR","idEvento":"","tsMedida":0}""",
        P10211(seq: 302, idComando: "2-80"),
    ];
}
