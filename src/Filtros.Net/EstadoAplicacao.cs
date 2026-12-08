namespace Filtros.Net;

/// <summary>
/// Máquina de estados da aplicação (TR-04, Figura e Tabela 2.4.2.1). Lida por <see cref="Modulo4.Estado"/> e mostrada
/// na barra de status. Busque "FSM Aplicação" para ver onde cada transição acontece.
/// </summary>
public enum EstadoAplicacao
{
    /// <summary>E1: lê a linha de comando, abre o log em disco e carrega as condições gravadas.</summary>
    Inicializacao,

    /// <summary>E2: erro de inicialização (porta 5400 ocupada: nova tentativa a cada 500 ms).</summary>
    ErroInicializacao,

    /// <summary>E3: inicia a aceitadora, a thread de saída, o watchdog, o NTP e os serviços auxiliares.</summary>
    IniciandoServicos,

    /// <summary>E4: operação normal (recebe, avalia, envia 104/1, 104/2 e 1/1 ao Módulo 3).</summary>
    OperacaoNormal,

    /// <summary>E5: operação degradada (Módulo 3 indisponível: segue recebendo e contando; reconecta a cada 500 ms).</summary>
    OperacaoDegradada,

    /// <summary>E6: encerramento ordenado (grava as condições, drena as filas, Join das threads).</summary>
    Encerramento,
}

public static class EstadoAplicacaoTexto
{
    public static string Rotulo(this EstadoAplicacao e) => e switch
    {
        EstadoAplicacao.Inicializacao => "E1 Inicialização",
        EstadoAplicacao.ErroInicializacao => "E2 Erro de inicialização",
        EstadoAplicacao.IniciandoServicos => "E3 Iniciando serviços",
        EstadoAplicacao.OperacaoNormal => "E4 Operação normal",
        EstadoAplicacao.OperacaoDegradada => "E5 Operação degradada",
        _ => "E6 Encerramento",
    };
}
