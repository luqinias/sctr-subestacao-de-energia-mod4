using Filtros.Core.Estatistica;
using Filtros.Net.Condicoes;
using Filtros.Net.Recepcao;
using Filtros.Net.Saida;
using Filtros.Net.Tempo;

namespace Filtros.Net;

/// <summary>Uma linha do painel ❷ (condições).</summary>
public sealed record InstantaneoCondicao(
    int Id,
    string Descricao,
    IReadOnlyList<string> Tipos,
    EstadoCondicao Estado,
    int IdThread,
    long Avaliados,
    long Ocorrencias,
    long Suprimidos,
    int IntervaloMinimoMs,
    int FilaPendentes,
    long FilaDescartados,
    bool Temporal = false,
    int Disparadas = 0,
    long Episodios = 0,
    int Prioridade = 2,
    DateTimeOffset? SilenciadaAte = null);

/// <summary>Uma linha do painel ❻ (emissores).</summary>
public sealed record InstantaneoEmissor(
    string Chave,
    string Modulo,
    int IdOrigem,
    EstadoEmissor Estado,
    double SegundosDesdeUltimo,
    long PacotesPerdidos,
    int IdConexao);

/// <summary>
/// Cópia do estado do módulo inteiro, lida pela interface a cada 500 ms (TR-04 v1.2, Evento 6). Nada aqui aponta
/// para objetos vivos: a interface nunca toca as estruturas das threads de trabalho.
/// </summary>
public sealed record InstantaneoModulo(
    DateTimeOffset Instante,
    EstadoServidor Servidor,
    int PortaServidor,
    string? ErroServidor,
    EstadoEnlace Enlace,
    string DestinoModulo3,
    long SeqSaida,
    int ConexoesAtivas,
    int ConexoesAbertas,
    InstantaneoContadores Contadores,
    IReadOnlyList<InstantaneoCondicao> Condicoes,
    IReadOnlyList<InstantaneoEmissor> Emissores,
    double? P99AvaliacaoMs,
    double? P99EnvioMs,
    int FilaSaidaPendentes,
    int FilaSaidaCapacidade,
    long LogPerdidas,
    EstadoNtp Ntp,
    double DesvioNtpMs,
    string ServidorNtp);
