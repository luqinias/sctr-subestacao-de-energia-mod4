using System.Diagnostics;
using System.Globalization;
using Filtros.Core.Registro;
using Filtros.Net;
using Filtros.Net.Condicoes;
using Filtros.Net.Recepcao;
using Filtros.Net.Saida;
using Filtros.Net.Tempo;

namespace Filtros.App;

/// <summary>Evento 6 do TR-04 v1.2 (Tabela 3.4.5.2): atualização da interface por cópia a cada 500 ms.</summary>
internal sealed partial class JanelaPrincipal
{
    private const int LinhasDeLog = 2000;

    // "Zerar contadores": referência por condição, só para a tela (os totais do 104/2 não mudam).
    private readonly Dictionary<int, (long Ocorrencias, long Suprimidos)> _baseCondicao = [];
    private readonly Dictionary<(int, string), long> _baseCondicaoIED = [];
    private readonly Stopwatch _relogioTaxa = Stopwatch.StartNew();
    private long _recebidosAnteriores;
    private double _tempoAnterior;
    private int[] _colunasCondicao = [];

    private void Atualiza()
    {
        // 1) Cópia consistente do estado.
        var s = _modulo.Instantaneo();

        // 2) Painéis ❶ a ❻ e barra ❽.
        AtualizaEstado(s);
        AtualizaCondicoes(s);
        AtualizaIED(s);
        AtualizaEmissores(s);
        AtualizaBarra(s);
        AtualizaModulos();

        // 3) Fila do log para o painel ❼.
        AtualizaLog();
        AtualizaBotoes();
    }

    private void AtualizaEstado(InstantaneoModulo s)
    {
        _rotuloServidor.Text = $"Servidor :{s.PortaServidor}:";
        (_servidor.Text, _servidor.ForeColor) = s.Servidor switch
        {
            EstadoServidor.Escutando => ("ESCUTANDO", Estilo.Verde),
            EstadoServidor.Erro => ("ERRO", Estilo.Vermelho),
            _ => (s.Servidor.ToString().ToUpperInvariant(), Estilo.Cinza),
        };
        _servidor.AccessibleDescription = s.ErroServidor;

        _rotuloEnlace.Text = $"Enlace M3 {s.DestinoModulo3}:";
        (_enlace.Text, _enlace.ForeColor) = s.Enlace switch
        {
            EstadoEnlace.Conectado => ("CONECTADO", Estilo.Verde),
            EstadoEnlace.Conectando => ("CONECTANDO", Estilo.Ambar),
            _ => ("DESCONECTADO", Estilo.Vermelho),
        };

        _conexoes.Text = s.ConexoesAtivas.ToString("N0", CultureInfo.CurrentCulture);
        _ocorrencias.Text = s.Contadores.OcorrenciasTotal.ToString("N0", CultureInfo.CurrentCulture);

        var agora = _relogioTaxa.Elapsed.TotalSeconds;
        if (agora - _tempoAnterior >= 0.4)
        {
            var taxa = (s.Contadores.RecebidosTotal - _recebidosAnteriores) / (agora - _tempoAnterior);
            _pacotesPorSegundo.Text = Math.Max(0, taxa).ToString("N0", CultureInfo.CurrentCulture);
            _recebidosAnteriores = s.Contadores.RecebidosTotal;
            _tempoAnterior = agora;
        }

        // Req. 3.6: aviso quando o relógio não está sincronizado.
        (_ntp.Text, _ntp.ForeColor) = s.Ntp switch
        {
            EstadoNtp.Sincronizado => ($"OK (desvio {Math.Abs(s.DesvioNtpMs):0.#} ms)", Estilo.Verde),
            EstadoNtp.Dessincronizado => ($"FORA DE SINCRONIA (relógio local {TextoDesvio(Math.Abs(s.DesvioNtpMs))} {(s.DesvioNtpMs < 0 ? "atrasado" : "adiantado")})", Estilo.Vermelho),
            EstadoNtp.SemResposta => ($"SEM RESPOSTA ({s.ServidorNtp})", Estilo.Ambar),
            EstadoNtp.Desligado => ("DESLIGADO", Estilo.Cinza),
            _ => ("VERIFICANDO...", Estilo.Cinza),
        };

        (_avisos.Text, _avisos.ForeColor) = _modulo.Notificador switch
        {
            null => ("DESLIGADOS", Estilo.Cinza),
            { UltimoErro: not null } n => ($"{n.Canais}: FALHA", Estilo.Vermelho),
            var n => ($"{n.Canais} ✓ {n.Enviadas}", Estilo.Verde),
        };

        var tudoBem = s.Servidor == EstadoServidor.Escutando && s.Enlace == EstadoEnlace.Conectado;
        _servidor.Parent!.BackColor = tudoBem ? Estilo.FundoOk : Estilo.FundoErro;
    }

    private void AtualizaCondicoes(InstantaneoModulo s)
    {
        Estilo.Sincroniza(_gradeCondicoes, s.Condicoes, c => c.Id, c =>
        {
            var baseline = _baseCondicao.GetValueOrDefault(c.Id);
            return
            [
                c.Id, c.Descricao, string.Join(", ", c.Tipos), Nome(c.Estado), c.IdThread == 0 ? "—" : $"#{c.IdThread}",
                (c.Ocorrencias - baseline.Ocorrencias).ToString("N0", CultureInfo.CurrentCulture),
                (c.Suprimidos - baseline.Suprimidos).ToString("N0", CultureInfo.CurrentCulture),
                c.Temporal ? "—" : $"{c.IntervaloMinimoMs} ms",
                c.Temporal ? $"{c.Disparadas} aberto(s) · {c.Episodios:N0}" : "— (simples)",
                $"P{c.Prioridade}",
                c.SilenciadaAte is { } ate ? $"silenciada até {ate:HH:mm}" : "ativos",
            ];
        }, (linha, c) =>
        {
            linha.Cells[3].Style.ForeColor = c.Estado switch
            {
                EstadoCondicao.Ativa => Estilo.Verde,
                EstadoCondicao.Pausada => Estilo.Ambar,
                EstadoCondicao.Falha => Estilo.Vermelho,
                _ => Estilo.Cinza,
            };
            linha.Cells[9].Style.ForeColor = c.Prioridade == 1 ? Estilo.Vermelho : c.Prioridade == 2 ? Estilo.Ambar : Estilo.Cinza;
            linha.Cells[10].Style.ForeColor = c.SilenciadaAte is null ? Estilo.Verde : Estilo.Ambar;
        });
    }

    private void AtualizaIED(InstantaneoModulo s)
    {
        // Uma coluna por condição existente (Cond. N), como na Figura 2.4.3.1.
        var ids = s.Condicoes.Select(c => c.Id).ToArray();
        if (!ids.SequenceEqual(_colunasCondicao))
        {
            while (_gradeIED.Columns.Count > 3)
            {
                _gradeIED.Columns.RemoveAt(3);
            }

            foreach (var id in ids)
            {
                _gradeIED.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = $"Cond. {id}", FillWeight = 10, SortMode = DataGridViewColumnSortMode.NotSortable });
            }

            _gradeIED.Rows.Clear();
            _colunasCondicao = ids;
        }

        var c = s.Contadores;
        var ieds = c.RecebidosPorIED.Keys.Union(c.OcorrenciasPorIED.Keys)
            .OrderBy(k => int.TryParse(k, out var n) ? n : int.MaxValue).ThenBy(k => k, StringComparer.Ordinal)
            .ToArray();
        Estilo.Sincroniza(_gradeIED, ieds, ied => ied, ied =>
        {
            var valores = new List<object>
            {
                NomeIED(ied),
                c.RecebidosPorIED.GetValueOrDefault(ied).ToString("N0", CultureInfo.CurrentCulture),
                c.OcorrenciasPorIED.GetValueOrDefault(ied).ToString("N0", CultureInfo.CurrentCulture),
            };
            foreach (var id in ids)
            {
                var n = c.OcorrenciasPorCondicaoIED.GetValueOrDefault((id, ied)) - _baseCondicaoIED.GetValueOrDefault((id, ied));
                valores.Add(n.ToString("N0", CultureInfo.CurrentCulture));
            }

            return [.. valores];
        });
        _gradeIED.ClearSelection(); // painel só de leitura: sem linha selecionada

        _totais.Text =
            $"Totais: recebidos {c.RecebidosTotal:N0} · ocorrências {c.OcorrenciasTotal:N0} · descartados {c.DescartadosInvalidos:N0} · " +
            $"ignorados {c.IgnoradosTipoDesconhecido:N0} · duplicados {c.Duplicados:N0}\n" +
            $"104/1 env. {c.Enviados104:N0} · supr. {c.Suprimidos104:N0} · desc. {c.DescartadosFilaSaida:N0} · " +
            $"104/2 env. {c.Enviados104_2:N0} (perdidos {c.RelatoriosDescartados:N0}) · 1/1 env. {c.EnviadosHeartbeat:N0}";
    }

    private void AtualizaEmissores(InstantaneoModulo s)
    {
        Estilo.Sincroniza(_gradeEmissores, s.Emissores, e => e.Chave, e =>
        [
            NomeModulo(e.Modulo),
            e.IdOrigem,
            e.Estado switch { EstadoEmissor.Ativo => "ATIVO", EstadoEmissor.Atrasado => "ATRASADO", _ => "PERDIDO" },
            e.SegundosDesdeUltimo < 1 ? $"há {e.SegundosDesdeUltimo * 1000:0} ms" : $"há {e.SegundosDesdeUltimo:0.0} s",
            e.PacotesPerdidos.ToString("N0", CultureInfo.CurrentCulture),
            $"#{e.IdConexao}",
        ], (linha, e) => linha.Cells[2].Style.ForeColor = e.Estado switch
        {
            EstadoEmissor.Ativo => Estilo.Verde,
            EstadoEmissor.Atrasado => Estilo.Ambar,
            _ => Estilo.Vermelho,
        });
        _gradeEmissores.ClearSelection();
    }

    private void AtualizaBarra(InstantaneoModulo s)
    {
        static string Ms(double? v) => v is null ? "—" : $"{v:0.00} ms";
        _latencia.Text = $"❽ Latência p99: avaliação {Ms(s.P99AvaliacaoMs)} · envio 104/1 {Ms(s.P99EnvioMs)}";
        _filaSaida.Text = $"Fila de saída: {s.FilaSaidaPendentes}/{s.FilaSaidaCapacidade}";
        _descartes.Text = $"Descartes de fila: {s.Contadores.DescartadosFilaCondicao + s.Contadores.DescartadosFilaSaida:N0}" +
            (s.LogPerdidas > 0 ? $" · log perdeu {s.LogPerdidas:N0}" : string.Empty);
        _estadoAplicacao.Text = "Aplicação: " + _modulo.Estado.Rotulo();
        _relogio.Text = s.Instante.ToString("HH:mm:ss", CultureInfo.CurrentCulture);
    }

    private void AtualizaLog()
    {
        var novas = _modulo.Log.Drena(500);
        if (novas.Count == 0)
        {
            return;
        }

        var noFim = _log.TopIndex >= _log.Items.Count - VisiveisNoLog() - 1;
        _log.BeginUpdate();
        foreach (var entrada in novas)
        {
            _log.Items.Add(entrada);
        }

        while (_log.Items.Count > LinhasDeLog)
        {
            _log.Items.RemoveAt(0);
        }

        if (noFim)
        {
            _log.TopIndex = Math.Max(0, _log.Items.Count - VisiveisNoLog());
        }

        _log.EndUpdate();
    }

    private int VisiveisNoLog() => Math.Max(1, _log.ClientSize.Height / Math.Max(1, _log.ItemHeight));

    private void DesenhaLinhaLog(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0)
        {
            return;
        }

        e.DrawBackground();
        var entrada = (EntradaLog)_log.Items[e.Index];
        var cor = (e.State & DrawItemState.Selected) != 0
            ? SystemColors.HighlightText
            : entrada.Nivel switch { NivelLog.Erro => Estilo.Vermelho, NivelLog.Aviso => Estilo.Ambar, _ => SystemColors.ControlText };
        TextRenderer.DrawText(e.Graphics, entrada.ToString(), e.Font, e.Bounds, cor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }

    private void AtualizaBotoes()
    {
        var estado = IdSelecionado is { } id ? _modulo.Gerencia.Busca(id)?.Estado : null;
        _botaoPausar.Text = estado == EstadoCondicao.Pausada ? "Retomar" : "Pausar";
        _botaoPausar.Enabled = estado is EstadoCondicao.Ativa or EstadoCondicao.Pausada;
    }

    private static string Nome(EstadoCondicao e) => e switch
    {
        EstadoCondicao.Ativa => "ATIVA",
        EstadoCondicao.Pausada => "PAUSADA",
        EstadoCondicao.Falha => "FALHA",
        EstadoCondicao.Encerrando => "ENCERRANDO",
        _ => "ENCERRADA",
    };

    private static string NomeModulo(string modulo) => modulo switch
    {
        "1" => "1 (MU)",
        "2" => "2 (proteção)",
        "3" => "3 (supervisório)",
        "6" => "6 (chave)",
        _ => modulo,
    };

    /// <summary>Desvio em ms abaixo de 1 s (escala do limite de 10 ms); em segundos acima disso.</summary>
    private static string TextoDesvio(double ms) =>
        ms < 1000 ? $"{ms:0} ms" : $"{ms / 1000:0.00} s";

    /// <summary>chaveIED: idMU (número) ou "modulo#idOrigem".</summary>
    private static string NomeIED(string ied)
    {
        if (int.TryParse(ied, out _))
        {
            return $"MU {ied}";
        }

        var partes = ied.Split('#');
        return partes.Length == 2 && partes[0] == "6" ? $"{ied} (chave {partes[1]})" : $"{ied} (módulo {partes[0]})";
    }
}
