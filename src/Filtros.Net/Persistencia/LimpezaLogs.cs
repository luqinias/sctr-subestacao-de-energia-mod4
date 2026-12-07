namespace Filtros.Net.Persistencia;

/// <summary>
/// Evita o acúmulo de logs: apaga os arquivos do Módulo 4 (<c>modulo4_*.log</c> e <c>modulo4_*.ndjson</c>) mais
/// velhos que a retenção e, depois, os mais antigos até o total ficar dentro do limite. Arquivos em uso por esta
/// execução não são apagados; os de outra execução aberta falham ao apagar e ficam para a próxima limpeza.
/// </summary>
public static class LimpezaLogs
{
    public const string Prefixo = "modulo4_";

    /// <summary>Faz a limpeza e devolve quantos arquivos foram apagados.</summary>
    public static int Limpa(string pasta, DateTime agoraUtc, TimeSpan retencao, long tamanhoMaximoTotalBytes, IReadOnlyCollection<string> emUso)
    {
        if (!Directory.Exists(pasta))
        {
            return 0;
        }

        var protegidos = new HashSet<string>(emUso.Select(Path.GetFullPath), StringComparer.OrdinalIgnoreCase);
        var arquivos = new DirectoryInfo(pasta).EnumerateFiles(Prefixo + "*")
            .Where(f => f.Extension.Equals(".log", StringComparison.OrdinalIgnoreCase)
                        || f.Extension.Equals(".ndjson", StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => f.LastWriteTimeUtc)
            .ToList();

        var apagados = 0;
        var total = arquivos.Sum(f => f.Length);
        foreach (var f in arquivos)
        {
            var velho = agoraUtc - f.LastWriteTimeUtc > retencao;
            var tamanho = f.Length;
            if ((velho || total > tamanhoMaximoTotalBytes) && !protegidos.Contains(f.FullName) && Apaga(f))
            {
                total -= tamanho;
                apagados++;
            }
        }

        return apagados;
    }

    private static bool Apaga(FileInfo f)
    {
        try
        {
            f.Delete();
            return true;
        }
        catch (IOException)
        {
            return false; // aberto por outra execução
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }
}
