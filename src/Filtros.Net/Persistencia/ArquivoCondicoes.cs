using System.Text.Json;
using Filtros.Core.Registro;
using Filtros.Net.Condicoes;

namespace Filtros.Net.Persistencia;

/// <summary>Uma condição gravada: o texto canônico, os tipos declarados e o intervalo mínimo.</summary>
public sealed record CondicaoGravada(string Texto, IReadOnlyList<string> TiposDeclarados, int IntervaloMinimoMs, int Prioridade = 2);

/// <summary>Conteúdo do arquivo: as condições e o maior id já usado (para não colidir na recarga).</summary>
public sealed record ConteudoArquivoCondicoes(int UltimoId, IReadOnlyList<CondicaoGravada> Condicoes);

/// <summary>
/// Persistência das condições (TR-04 v1.2, req. 2.15, P3; Tabela 2.4.2.1, E1 e E6). Grava a cada cadastro ou
/// remoção (não só ao fechar, para não perder as condições se o programa cair) e de forma atômica: escreve um
/// arquivo temporário e troca. Na recarga, as condições voltam ATIVAS com os mesmos textos e ids novos,
/// maiores que o último usado (US6).
/// </summary>
public sealed class ArquivoCondicoes
{
    private static readonly JsonSerializerOptions Opcoes = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly object _lock = new();
    private readonly RegistroLog _log;

    public ArquivoCondicoes(string caminho, RegistroLog log)
    {
        Caminho = Path.GetFullPath(caminho);
        _log = log;
    }

    /// <summary>Caminho padrão: %LOCALAPPDATA%\Modulo4\condicoes.json.</summary>
    public static string CaminhoPadrao =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Modulo4", "condicoes.json");

    public string Caminho { get; }

    /// <summary>Lê o arquivo; null se não existe. Um arquivo corrompido é registrado no log e ignorado.</summary>
    public ConteudoArquivoCondicoes? Le()
    {
        lock (_lock)
        {
            if (!File.Exists(Caminho))
            {
                return null;
            }

            try
            {
                return JsonSerializer.Deserialize<ConteudoArquivoCondicoes>(File.ReadAllText(Caminho), Opcoes);
            }
            catch (JsonException e)
            {
                _log.Erro($"Arquivo de condições ilegível ({Caminho}): {e.Message}; começando sem condições");
                return null;
            }
        }
    }

    /// <summary>Grava o estado atual da gerência (chamado depois de cada cadastro ou remoção e no encerramento).</summary>
    public void Grava(GerenciaCondicoes gerencia, int ultimoId)
    {
        var conteudo = new ConteudoArquivoCondicoes(
            ultimoId,
            gerencia.Condicoes
                .Where(c => c.Estado is not (EstadoCondicao.Encerrando or EstadoCondicao.Encerrada))
                .OrderBy(c => c.Id)
                .Select(c => new CondicaoGravada(c.Descricao, c.Expressao.TiposDeclarados, c.IntervaloMinimoMs, c.Prioridade))
                .ToArray());
        lock (_lock)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Caminho)!);
                var temporario = Caminho + ".tmp";
                File.WriteAllText(temporario, JsonSerializer.Serialize(conteudo, Opcoes));
                File.Move(temporario, Caminho, overwrite: true);
            }
            catch (IOException e)
            {
                _log.Erro($"Não foi possível gravar as condições em {Caminho}: {e.Message}");
            }
            catch (UnauthorizedAccessException e)
            {
                _log.Erro($"Sem permissão para gravar as condições em {Caminho}: {e.Message}");
            }
        }
    }
}
