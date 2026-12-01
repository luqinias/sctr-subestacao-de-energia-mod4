using System.Text;
using Filtros.Core;
using Filtros.Core.Estatistica;
using Filtros.Core.Pacotes;
using Filtros.Core.Registro;

namespace Filtros.Net.Recepcao;

/// <summary>Quem recebe os pacotes válidos e novos para avaliação (o distribuidor das condições, Fase 5).</summary>
public interface IDestinoPacotes
{
    /// <summary>Publica nas filas das condições aplicáveis, sem bloquear (TR Evento 1, passos i e j).</summary>
    void Publica(Pacote pacote, long chegadaTicks);
}

/// <summary>Destino que não faz nada (recepção sem condições).</summary>
public sealed class DestinoVazio : IDestinoPacotes
{
    public static readonly DestinoVazio Instancia = new();

    public void Publica(Pacote pacote, long chegadaTicks)
    {
    }
}

/// <summary>O que aconteceu com uma linha recebida.</summary>
public enum DesfechoLinha
{
    Descartada,
    Ignorada,
    Duplicada,
    Heartbeat,
    Publicada,
    Vazia,
}

/// <summary>
/// Evento 1 do TR-04 v1.2 (Tabela 3.4.1.1) para uma linha já separada: valida, atualiza o emissor, descarta
/// repetidos, conta e publica. Não guarda estado próprio, então todas as threads receptoras usam a mesma instância.
/// </summary>
public sealed class ProcessadorRecepcao
{
    private readonly Contadores _contadores;
    private readonly RegistroEmissores _emissores;
    private readonly RegistroLog _log;
    private IDestinoPacotes _destino;

    public ProcessadorRecepcao(Contadores contadores, RegistroEmissores emissores, RegistroLog log, IDestinoPacotes? destino = null)
    {
        _contadores = contadores;
        _emissores = emissores;
        _log = log;
        _destino = destino ?? DestinoVazio.Instancia;
    }

    /// <summary>Troca o destino (a gerência de condições é criada depois da recepção).</summary>
    public IDestinoPacotes Destino
    {
        get => Volatile.Read(ref _destino);
        set => Volatile.Write(ref _destino, value);
    }

    /// <summary>Linha maior que 64 KiB, descartada pelo leitor (TR req. 1.1).</summary>
    public void LinhaGrande(Conexao? conexao, int limiteBytes)
    {
        conexao?.RegistraLinhaInvalida();
        _contadores.RegistraDescartadoInvalido();
        _log.Aviso($"Linha acima de {limiteBytes / 1024} KiB descartada{Origem(conexao)}");
    }

    /// <summary>Processa uma linha recebida em <paramref name="chegadaTicks"/> (Stopwatch).</summary>
    public DesfechoLinha Processa(ReadOnlySpan<byte> linha, Conexao? conexao, long chegadaTicks)
    {
        // c. JSON e cabeçalho; e. tipo tratado e campos obrigatórios do corpo.
        var r = DecodificadorPacote.Decodifica(linha);
        if (r.Status == StatusDecodificacao.LinhaVazia)
        {
            return DesfechoLinha.Vazia;
        }

        if (r.Pacote is null)
        {
            // UTF-8, JSON ou cabeçalho inválidos: não há emissor confiável a quem atribuir o seq.
            return Descarta(r, linha, conexao);
        }

        var pacote = r.Pacote;

        // f. Emissor: vivacidade, seq e idComando. Todo pacote com cabeçalho válido conta aqui, inclusive o de tipo
        // desconhecido e o de corpo incompleto: ele chegou, então o seq dele não pode virar lacuna (ajuste 23).
        var emissor = _emissores.Obtem(pacote.Modulo, pacote.IdOrigem, pacote.ChaveEmissor);
        var verificacao = emissor.Verifica(pacote.Seq, pacote.Tipo, pacote.IdComando, conexao?.Id ?? 0, chegadaTicks);
        if (verificacao == VerificacaoSeq.Repetido)
        {
            conexao?.RegistraPacoteValido(emissor, chegadaTicks);
            _contadores.RegistraDuplicado();
            return DesfechoLinha.Duplicada;
        }

        switch (r.Status)
        {
            case StatusDecodificacao.TipoDesconhecido:
                conexao?.RegistraEmissor(emissor, chegadaTicks);
                _contadores.RegistraIgnoradoTipoDesconhecido();
                return DesfechoLinha.Ignorada;
            case StatusDecodificacao.Ok:
                break;
            default:
                conexao?.RegistraEmissor(emissor, chegadaTicks);
                return Descarta(r, linha, conexao);
        }

        conexao?.RegistraPacoteValido(emissor, chegadaTicks);
        if (pacote.Versao > Contrato.VersaoSuportada && emissor.MarcaAvisoVersao())
        {
            _contadores.RegistraAvisoVersao();
            _log.Aviso($"Emissor {emissor.Chave} enviou versao {pacote.Versao} (suportada: {Contrato.VersaoSuportada}); campos conhecidos processados");
        }

        // g. Contadores de recebidos.
        _contadores.RegistraRecebido(pacote.Tipo, pacote.ChaveEmissor, pacote.ChaveIED);

        // h. O heartbeat serve só para a vivacidade.
        if (pacote.Tipo == CatalogoCampos.Heartbeat)
        {
            return DesfechoLinha.Heartbeat;
        }

        // i, j. Distribuição às condições.
        Destino.Publica(pacote, chegadaTicks);
        return DesfechoLinha.Publicada;
    }

    private DesfechoLinha Descarta(ResultadoDecodificacao r, ReadOnlySpan<byte> linha, Conexao? conexao)
    {
        conexao?.RegistraLinhaInvalida();
        _contadores.RegistraDescartadoInvalido();
        _log.Aviso($"Linha inválida descartada{Origem(conexao)}: {r.Detalhe} [{Trecho(linha)}]");
        return DesfechoLinha.Descartada;
    }

    private static string Origem(Conexao? conexao) =>
        conexao is null ? string.Empty : $" na conexão #{conexao.Id} ({conexao.EndpointRemoto})";

    private static string Trecho(ReadOnlySpan<byte> linha)
    {
        const int maximo = 80;
        var texto = Encoding.UTF8.GetString(linha[..Math.Min(linha.Length, maximo)]);
        return linha.Length > maximo ? texto + "…" : texto;
    }
}
