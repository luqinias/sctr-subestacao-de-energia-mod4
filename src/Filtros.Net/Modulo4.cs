using Filtros.Core;
using Filtros.Core.Concorrencia;
using Filtros.Core.Condicoes;
using Filtros.Core.Estatistica;
using Filtros.Core.Registro;
using Filtros.Core.Saida;
using Filtros.Net.Condicoes;
using Filtros.Net.Recepcao;
using Filtros.Net.Saida;

namespace Filtros.Net;

/// <summary>Configuração do módulo inteiro.</summary>
public sealed record ConfiguracaoModulo4
{
    public ConfiguracaoRecepcao Recepcao { get; init; } = new();

    public ConfiguracaoEmissorM3 EmissorM3 { get; init; } = new();
}

/// <summary>
/// Módulo 4 montado (TR-04 v1.2, Figura 3.1.1): recepção na porta 5400 → distribuidor → uma thread por condição →
/// fila de saída → Emissor M3 na porta 5300; contadores, log e latências compartilhados. A interface só lê cópias.
/// </summary>
public sealed class Modulo4 : IDisposable
{
    public Modulo4(ConfiguracaoModulo4? config = null, GeradorIdCondicao? ids = null)
    {
        config ??= new ConfiguracaoModulo4();
        Contadores = new Contadores();
        Log = new RegistroLog();
        Emissores = new RegistroEmissores();
        FilaSaida = new FilaLimitada<Notificacao104>(Contrato.CapacidadeFilaSaida);
        LatenciaAvaliacao = new HistogramaLatencia();
        LatenciaEnvio = new HistogramaLatencia();

        Gerencia = new GerenciaCondicoes(new AmbienteCondicoes(Contadores, Log, FilaSaida, LatenciaAvaliacao), ids);
        var processador = new ProcessadorRecepcao(Contadores, Emissores, Log, Gerencia);
        Servidor = new ServidorRecepcao(config.Recepcao, processador, Emissores, Log);
        EmissorM3 = new EmissorModulo3(config.EmissorM3, FilaSaida, Contadores, Log, LatenciaEnvio, DadosRelatorio);
    }

    public Contadores Contadores { get; }

    public RegistroLog Log { get; }

    public RegistroEmissores Emissores { get; }

    public FilaLimitada<Notificacao104> FilaSaida { get; }

    /// <summary>Chegada do pacote até o fim da avaliação (req. 3.1, meta p99 ≤ 5 ms).</summary>
    public HistogramaLatencia LatenciaAvaliacao { get; }

    /// <summary>Chegada do pacote até o envio do 104/1 (req. 3.2, meta p99 ≤ 20 ms).</summary>
    public HistogramaLatencia LatenciaEnvio { get; }

    public GerenciaCondicoes Gerencia { get; }

    public ServidorRecepcao Servidor { get; }

    public EmissorModulo3 EmissorM3 { get; }

    /// <summary>TR Tabela 2.4.2.1, E3: inicia a aceitadora, o watchdog e a thread de saída.</summary>
    public void Inicia()
    {
        Servidor.Inicia();
        EmissorM3.Inicia();
        Log.Info("Módulo 4 iniciado");
    }

    /// <summary>TR Tabela 2.4.2.1, E6: para a aceitação, encerra as condições e a saída e faz Join (req. 1.8).</summary>
    public bool Para(TimeSpan prazo)
    {
        var inicio = DateTime.UtcNow;
        TimeSpan Resta() => prazo - (DateTime.UtcNow - inicio) is var r && r > TimeSpan.Zero ? r : TimeSpan.Zero;
        var ok = Servidor.Para(Resta());
        ok &= Gerencia.EncerraTodas(Resta());
        ok &= EmissorM3.Para(Resta());
        return ok;
    }

    /// <summary>Dados do 104/2 a partir de uma cópia consistente (TR Evento 7, passo 2.b).</summary>
    public DadosRelatorio DadosRelatorio()
    {
        var contadores = Contadores.Instantaneo();
        var condicoes = Gerencia.Condicoes
            .Where(c => c.Estado is EstadoCondicao.Ativa or EstadoCondicao.Pausada or EstadoCondicao.Falha)
            .Select(c => new CondicaoRelatorio(c.Id, c.Descricao, c.Estado switch
            {
                EstadoCondicao.Ativa => "ATIVA",
                EstadoCondicao.Pausada => "PAUSADA",
                _ => "FALHA",
            }))
            .ToArray();
        var emissores = Emissores.Todos;
        var perdidos = emissores.Count(e => e.Estado == EstadoEmissor.Perdido);
        return new DadosRelatorio(contadores, condicoes, emissores.Count - perdidos, perdidos);
    }

    public void Dispose()
    {
        Para(TimeSpan.FromSeconds(3));
        Servidor.Dispose();
        EmissorM3.Dispose();
        Gerencia.Dispose();
        FilaSaida.Dispose();
    }
}
