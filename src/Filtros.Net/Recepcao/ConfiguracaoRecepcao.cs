using System.Net;
using Filtros.Core;

namespace Filtros.Net.Recepcao;

/// <summary>Parâmetros da recepção na porta 5400. Os padrões seguem o TR-04 v1.2; os testes podem reduzir os tempos.</summary>
public sealed record ConfiguracaoRecepcao
{
    /// <summary>Endereço de escuta (TR 2.5: 0.0.0.0).</summary>
    public IPAddress Endereco { get; init; } = IPAddress.Any;

    /// <summary>Porta de escuta; 0 escolhe uma porta livre (usado nos testes).</summary>
    public int Porta { get; init; } = Contrato.PortaModulo4;

    public int TamanhoMaximoLinhaBytes { get; init; } = Contrato.TamanhoMaximoLinhaBytes;

    /// <summary>Espera entre tentativas de abrir a porta ocupada (TR req. 1.6).</summary>
    public int IntervaloNovaTentativaMs { get; init; } = Contrato.IntervaloReconexaoMs;

    public int PeriodoWatchdogMs { get; init; } = Contrato.PeriodoWatchdogMs;

    public int LimiteAtrasadaMs { get; init; } = Contrato.LimiteAtrasadaMs;

    public int LimitePerdidaMs { get; init; } = Contrato.LimitePerdidaMs;

    /// <summary>Por quanto tempo uma conexão encerrada continua na lista mostrada na interface.</summary>
    public int RetencaoEncerradasMs { get; init; } = 10_000;
}
