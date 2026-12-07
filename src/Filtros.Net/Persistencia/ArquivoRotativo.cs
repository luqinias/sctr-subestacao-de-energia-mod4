using System.Globalization;
using System.Text;

namespace Filtros.Net.Persistencia;

/// <summary>
/// Arquivo de texto que troca de parte ao atingir o tamanho máximo: <c>nome.log</c>, <c>nome.1.log</c>,
/// <c>nome.2.log</c>… Aberto com compartilhamento de leitura, para acompanhar o arquivo com o módulo rodando.
/// Usado por uma única thread (a do <see cref="GravadorLog"/>).
/// </summary>
internal sealed class ArquivoRotativo : IDisposable
{
    private static readonly UTF8Encoding Utf8SemBom = new(encoderShouldEmitUTF8Identifier: false);
    private readonly string _pasta;
    private readonly string _nomeBase;
    private readonly string _extensao;
    private readonly long _tamanhoMaximo;
    private FileStream _fluxo;
    private int _parte;
    private bool _fechado;

    public ArquivoRotativo(string pasta, string nomeBase, string extensao, long tamanhoMaximoBytes)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(tamanhoMaximoBytes, 1);
        _pasta = pasta;
        _nomeBase = nomeBase;
        _extensao = extensao;
        _tamanhoMaximo = tamanhoMaximoBytes;
        CaminhoAtual = Caminho(0);
        _fluxo = Abre(CaminhoAtual);
    }

    /// <summary>Arquivo sendo gravado agora.</summary>
    public string CaminhoAtual { get; private set; }

    /// <summary>Chamado depois de abrir uma parte nova (por exemplo, para escrever "continuação de…").</summary>
    public Action<ArquivoRotativo, string>? AoTrocarDeParte { get; set; }

    public void EscreveLinha(string texto)
    {
        var bytes = Utf8SemBom.GetBytes(texto + "\n");
        Escreve(bytes);
    }

    /// <summary>Grava a linha como está (deve terminar em "\n"); uma linha nunca é dividida entre duas partes.</summary>
    public void Escreve(ReadOnlySpan<byte> linha)
    {
        if (_fluxo.Length > 0 && _fluxo.Length + linha.Length > _tamanhoMaximo)
        {
            var anterior = CaminhoAtual;
            _fluxo.Dispose();
            _parte++;
            CaminhoAtual = Caminho(_parte);
            _fluxo = Abre(CaminhoAtual);
            AoTrocarDeParte?.Invoke(this, anterior);
        }

        _fluxo.Write(linha);
    }

    public void Descarrega() => _fluxo.Flush();

    public void Dispose()
    {
        if (_fechado)
        {
            return;
        }

        _fechado = true;
        _fluxo.Flush();
        _fluxo.Dispose();
    }

    private string Caminho(int parte) => Path.Combine(_pasta, parte == 0
        ? _nomeBase + _extensao
        : string.Create(CultureInfo.InvariantCulture, $"{_nomeBase}.{parte}{_extensao}"));

    private static FileStream Abre(string caminho) =>
        new(caminho, FileMode.Append, FileAccess.Write, FileShare.ReadWrite, bufferSize: 64 * 1024);
}
