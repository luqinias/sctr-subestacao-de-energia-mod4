namespace Filtros.Core;

/// <summary>
/// Constantes do Contrato de Pacotes v1.1 e das decisões do TR-04 v1.2 usadas pelo Módulo 4.
/// Cada valor indica a seção do TR de onde vem.
/// </summary>
public static class Contrato
{
    /// <summary>Versão do contrato suportada (TR 3.4.1.2: vale 1 em toda a v1.x).</summary>
    public const int VersaoSuportada = 1;

    /// <summary>Identificação do Módulo 4 no cabeçalho comum (TR 3.4.3.2).</summary>
    public const string ModuloProprio = "4";

    /// <summary><c>idOrigem</c> do Módulo 4 (TR 3.4.3.2).</summary>
    public const int IdOrigemProprio = 1;

    /// <summary>Porta em que o Módulo 4 escuta os emissores (TR 2.5).</summary>
    public const int PortaModulo4 = 5400;

    /// <summary>Porta do Módulo 3, destino do 104/1, do 104/2 e do 1/1 (TR 2.5).</summary>
    public const int PortaModulo3 = 5300;

    /// <summary>Tamanho máximo de uma linha NDJSON (TR req. 1.1).</summary>
    public const int TamanhoMaximoLinhaBytes = 64 * 1024;

    /// <summary>Intervalo entre tentativas de conexão ao Módulo 3 e de abrir a porta 5400 (TR req. 1.5 e 1.6).</summary>
    public const int IntervaloReconexaoMs = 500;

    /// <summary>Intervalo do heartbeat 1/1 enviado ao Módulo 3 (TR req. 2.10).</summary>
    public const int IntervaloHeartbeatMs = 1000;

    /// <summary>Intervalo do relatório periódico 104/2 (TR req. 2.17).</summary>
    public const int IntervaloRelatorioMs = 500;

    /// <summary>Sem pacote por este tempo, a conexão fica ATRASADA (TR 2.4.2.3).</summary>
    public const int LimiteAtrasadaMs = 2000;

    /// <summary>Sem pacote por este tempo, o emissor é declarado PERDIDO (TR req. 1.3).</summary>
    public const int LimitePerdidaMs = 3000;

    /// <summary>Período do watchdog (TR 3.4.4.1, Evento 5).</summary>
    public const int PeriodoWatchdogMs = 500;

    /// <summary>Período de atualização da interface (TR 3.4.5.2, Evento 6).</summary>
    public const int PeriodoInterfaceMs = 500;

    /// <summary>Capacidade da fila de cada condição (TR req. 1.7).</summary>
    public const int CapacidadeFilaCondicao = 4096;

    /// <summary>Capacidade da fila de saída ao Módulo 3 (TR req. 1.7).</summary>
    public const int CapacidadeFilaSaida = 1024;

    /// <summary>Intervalo mínimo padrão entre dois 104/1 do mesmo par (condição, origem) (TR req. 2.12).</summary>
    public const int IntervaloMinimoPadraoMs = 100;

    /// <summary>Faixa aceita para o intervalo mínimo do 104/1 (TR 3.4.3).</summary>
    public const int IntervaloMinimoMaximoMs = 60_000;

    /// <summary>Quantos <c>idComando</c> recentes cada emissor guarda para descartar reenvios (TR 3.4.1.1).</summary>
    public const int ComandosRecentesPorEmissor = 256;

    /// <summary>Limites da linguagem de condições (TR 3.4.2.2).</summary>
    public const int MaximoTermos = 8;

    /// <summary>Tamanho máximo do texto de uma condição (TR 3.4.2.2).</summary>
    public const int MaximoCaracteresCondicao = 200;

    /// <summary>Tolerância do <c>==</c> entre números (TR 3.4.2.2).</summary>
    public const double ToleranciaIgualdade = 1e-6;

    /// <summary>Tipos de pacote recebidos na porta 5400 (TR req. 2.2).</summary>
    public static IReadOnlyList<string> TiposRecebidos { get; } =
        ["1/1", "99/1", "99/2", "101/1", "101/2", "102/1", "102/10", "102/11"];
}
