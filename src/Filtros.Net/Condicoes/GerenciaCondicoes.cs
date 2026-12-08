using Filtros.Core;
using Filtros.Core.Concorrencia;
using Filtros.Core.Condicoes;
using Filtros.Core.Pacotes;
using Filtros.Net.Recepcao;

namespace Filtros.Net.Condicoes;

/// <summary>Resultado do cadastro: a condição criada ou os erros de validação.</summary>
public sealed record ResultadoCadastro(CondicaoAtiva? Condicao, IReadOnlyList<ErroCondicao> Erros)
{
    public bool Sucesso => Condicao is not null;
}

/// <summary>
/// Gerência de condições e distribuidor (TR-04 v1.2, Evento 3 e Evento 1, passos i e j).
/// <para>
/// O vetor de condições é imutável: cadastrar, remover ou trocar troca o vetor inteiro (copy-on-write) sob um
/// lock só dos escritores, e a recepção lê com <see cref="Volatile.Read{T}(ref T)"/> sem travar (research R1).
/// Assim o cadastro dinâmico nunca interrompe a recepção (req. 2.8).
/// </para>
/// </summary>
public sealed class GerenciaCondicoes : IDestinoPacotes, IDisposable
{
    private readonly AmbienteCondicoes _amb;
    private readonly GeradorIdCondicao _ids;
    private readonly object _lockEscrita = new();
    private CondicaoAtiva[] _vetor = [];

    public GerenciaCondicoes(AmbienteCondicoes ambiente, GeradorIdCondicao? ids = null)
    {
        _amb = ambiente;
        _ids = ids ?? new GeradorIdCondicao();
    }

    /// <summary>Disparado depois de cadastrar ou remover (para a persistência, req. 2.15). Roda na thread que chamou.</summary>
    public event Action? Alterada;

    /// <summary>Maior idCondicao já gerado na sessão.</summary>
    public int UltimoId => _ids.Ultimo;

    /// <summary>Condições existentes (cópia do vetor atual).</summary>
    public IReadOnlyList<CondicaoAtiva> Condicoes => Volatile.Read(ref _vetor);

    public CondicaoAtiva? Busca(int id) => Array.Find(Volatile.Read(ref _vetor), c => c.Id == id);

    /// <summary>
    /// Valida e cadastra (TR Evento 3, passo 2): gera o id, cria a fila e a thread e publica o novo vetor.
    /// Uma expressão inválida não ganha id.
    /// </summary>
    public ResultadoCadastro Cadastra(string texto, IReadOnlyCollection<string>? tiposDeclarados = null, int intervaloMinimoMs = Contrato.IntervaloMinimoPadraoMs, int prioridade = CondicaoAtiva.PrioridadePadrao)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(prioridade, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(prioridade, 3);
        ArgumentOutOfRangeException.ThrowIfNegative(intervaloMinimoMs);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(intervaloMinimoMs, Contrato.IntervaloMinimoMaximoMs);

        var validacao = ValidadorCondicao.Valida(texto, tiposDeclarados);
        if (!validacao.Valida)
        {
            // FSM Condição: CRIADA → RECUSADA (texto inválido: não ganha idCondicao)
            return new(null, validacao.Erros);
        }

        CondicaoAtiva condicao;
        lock (_lockEscrita)
        {
            condicao = new CondicaoAtiva(_ids.Proximo(), validacao.Expressao!, intervaloMinimoMs, _amb) { Prioridade = prioridade };
            // FSM Condição: CRIADA → ATIVA (validada, ganhou id; a thread começa a avaliar)
            condicao.Inicia();
            Volatile.Write(ref _vetor, [.. _vetor, condicao]);
        }

        _amb.Log.Info($"Condição {condicao.Id} cadastrada: {condicao.Descricao} (P{prioridade}; tipos {string.Join(", ", condicao.Expressao.TiposAplicaveis)}; intervalo mínimo {intervaloMinimoMs} ms)");
        Alterada?.Invoke();
        return new(condicao, []);
    }

    /// <summary>Muda a prioridade (P1 a P3) de uma condição em execução.</summary>
    public bool DefinePrioridade(int id, int prioridade)
    {
        if (Busca(id) is not { } c || prioridade is < 1 or > 3)
        {
            return false;
        }

        c.Prioridade = prioridade;
        _amb.Log.Info($"Condição {id} passou a P{prioridade}");
        Alterada?.Invoke();
        return true;
    }

    /// <summary>
    /// Silencia (shelving, ISA-18.2) os avisos ao operador de uma condição por um tempo; zero tira o silêncio. A regra
    /// continua avaliando, contando e enviando o 104/1: só o aviso fora da tela e o destaque na tela ficam suspensos.
    /// </summary>
    public bool Silencia(int id, TimeSpan duracao)
    {
        if (Busca(id) is not { } c)
        {
            return false;
        }

        c.SilenciadaAte = duracao > TimeSpan.Zero ? DateTimeOffset.Now + duracao : null;
        _amb.Log.Info(duracao > TimeSpan.Zero
            ? $"Condição {id} silenciada até {c.SilenciadaAte:HH:mm} (avisos suspensos; a regra continua avaliando)"
            : $"Condição {id}: silêncio retirado");
        return true;
    }

    public bool Pausa(int id)
    {
        var ok = Busca(id)?.Pausa() ?? false;
        if (ok)
        {
            _amb.Log.Info($"Condição {id} pausada");
        }

        return ok;
    }

    public bool Retoma(int id)
    {
        var ok = Busca(id)?.Retoma() ?? false;
        if (ok)
        {
            _amb.Log.Info($"Condição {id} retomada");
        }

        return ok;
    }

    /// <summary>
    /// Remove (TR Evento 3, passo 3): publica o vetor sem a condição, fecha a fila, espera a thread terminar
    /// (Join) e libera os recursos. O id não é reutilizado. Falso se a condição não existe.
    /// </summary>
    public bool Remove(int id, TimeSpan? prazoJoin = null)
    {
        CondicaoAtiva? condicao;
        lock (_lockEscrita)
        {
            condicao = Array.Find(_vetor, c => c.Id == id);
            if (condicao is null)
            {
                return false;
            }

            Volatile.Write(ref _vetor, _vetor.Where(c => c.Id != id).ToArray());
        }

        condicao.Encerra();
        var terminou = condicao.Thread.Join(prazoJoin ?? TimeSpan.FromSeconds(2));
        if (terminou)
        {
            condicao.Dispose();
        }

        _amb.Log.Info(terminou
            ? $"Condição {id} removida"
            : $"Condição {id} removida; a thread ainda não terminou");
        Alterada?.Invoke();
        return true;
    }

    /// <summary>Encerramento do programa: cancela todas as threads e faz Join (TR req. 1.8).</summary>
    public bool EncerraTodas(TimeSpan prazo)
    {
        CondicaoAtiva[] todas;
        lock (_lockEscrita)
        {
            todas = _vetor;
            Volatile.Write(ref _vetor, []);
        }

        foreach (var c in todas)
        {
            c.Cancela();
        }

        var limite = DateTime.UtcNow + prazo;
        var ok = true;
        foreach (var c in todas)
        {
            var resta = limite - DateTime.UtcNow;
            ok &= c.Thread.Join(resta > TimeSpan.Zero ? resta : TimeSpan.Zero);
        }

        return ok;
    }

    /// <summary>
    /// Distribuidor (TR Evento 1, passos i e j), chamado pelas threads receptoras: publica nas filas das condições
    /// ATIVAS cujo tipo aplicável contém o tipo do pacote, sem bloquear; fila cheia descarta o mais antigo.
    /// </summary>
    public void Publica(Pacote pacote, long chegadaTicks)
    {
        var vetor = Volatile.Read(ref _vetor);
        foreach (var c in vetor)
        {
            if (c.Aceita(pacote.Tipo)
                && c.Fila.Publica(new ItemCondicao(pacote, chegadaTicks)) == ResultadoPublicacao.DescartouAntigo)
            {
                _amb.Contadores.RegistraDescartadoFilaCondicao();
            }
        }
    }

    public void Dispose() => EncerraTodas(TimeSpan.FromSeconds(2));
}
