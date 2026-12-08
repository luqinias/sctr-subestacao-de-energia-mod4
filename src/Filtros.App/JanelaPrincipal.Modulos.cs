using System.Globalization;
using Filtros.Core.Condicoes;
using Filtros.Net.Condicoes;
using Filtros.Net.Monitoramento;

namespace Filtros.App;

/// <summary>
/// Abas por módulo (adicional A13): o que chega de cada módulo, organizado e identificado, e os eventos das regras.
/// Tudo vem da cópia <see cref="MonitorModulos.Instantaneo"/>, lida no mesmo temporizador de 500 ms.
/// </summary>
internal sealed partial class JanelaPrincipal
{
    private readonly TabControl _abas = new() { Dock = DockStyle.Fill, Padding = new Point(12, 4) };
    private readonly TabPage _abaGeral = new("Visão geral");
    private readonly TabPage _abaM1 = new("M1 · Medições");
    private readonly TabPage _abaM2 = new("M2 · Proteção");
    private readonly TabPage _abaM6 = new("M6 · Chaves");
    private readonly TabPage _abaM3 = new("M3 · Comandos");
    private readonly TabPage _abaRegras = new("Eventos das regras");
    private readonly TabPage _abaPacotes = new("Pacotes");

    private readonly DataGridView _gradeMUs = Estilo.Grade(
        ("MU", 7), ("Tipo", 7), ("ia (A)", 9), ("ib (A)", 9), ("ic (A)", 9), ("va (V)", 9), ("freq (Hz)", 9), ("Modo", 9),
        ("Pacotes", 9), ("Eventos 99/2", 10), ("Última", 9));

    private readonly GraficoCorrentes _grafico = new() { Dock = DockStyle.Fill };
    private readonly DataGridView _gradeProtecao = Estilo.Grade(
        ("Evento", 14), ("MU", 6), ("Função", 7), ("Corrente (A)", 10), ("Pickup (A)", 9), ("Início", 11), ("Fim", 11), ("Situação", 10), ("Duração", 9));

    private readonly DataGridView _gradeChaves = Estilo.Grade(
        ("Chave", 6), ("MU", 6), ("Estado", 10), ("Modo", 11), ("Último comando", 13), ("Ação", 8), ("Origem", 10),
        ("Resultado", 12), ("Resposta", 9), ("Atualizado", 9));

    private readonly DataGridView _gradeComandos = Estilo.Grade(
        ("Comando", 12), ("Enviado por", 12), ("Chave", 6), ("Ação", 8), ("Origem", 10), ("Quando", 10), ("Resultado", 12), ("Resposta", 9));

    private readonly DataGridView _gradeEventos = Estilo.Grade(
        ("Hora", 9), ("Prior.", 5), ("Cond.", 5), ("Regra", 30), ("Evento", 10), ("Origem", 24), ("IED", 5), ("Duração", 7), ("Reconhecimento", 11));

    private readonly DataGridView _gradePacotes = Estilo.Grade(
        ("Hora", 9), ("Módulo", 11), ("Tipo", 6), ("Origem", 6), ("Seq", 7), ("Campos", 61));

    private readonly ComboBox _filtroPacotes = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
    private readonly CheckBox _pausarPacotes = new() { Text = "Pausar a lista", AutoSize = true, Margin = new Padding(12, 6, 0, 0) };
    private string? _muSelecionada;
    private long _assinaturaPacotes = -1;

    private Control MontaAbas(Control visaoGeral)
    {
        _abaGeral.Controls.Add(visaoGeral);

        // M1: tabela das MUs em cima, gráfico da MU selecionada embaixo.
        var m1 = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
        m1.RowStyles.Add(new RowStyle(SizeType.Percent, 38));
        m1.RowStyles.Add(new RowStyle(SizeType.Percent, 62));
        m1.Controls.Add(Estilo.Quadro("Última medição de cada MU (99/1 periódico e 99/2 por evento) — clique numa MU para ver o gráfico", _gradeMUs), 0, 0);
        m1.Controls.Add(Estilo.Quadro("Correntes da MU selecionada — últimos 10 s (tracejado: limites das regras)", _grafico), 0, 1);
        _abaM1.Controls.Add(m1);
        _gradeMUs.SelectionChanged += (_, _) =>
        {
            if (_gradeMUs.SelectedRows.Count == 1 && _gradeMUs.SelectedRows[0].Tag is string mu)
            {
                _muSelecionada = mu;
            }
        };

        _abaM2.Controls.Add(Estilo.Quadro("Eventos de proteção (101/1 abre, 101/2 encerra) — vermelho: ativo", _gradeProtecao));
        _abaM6.Controls.Add(Estilo.Quadro("Estado de cada chave (102/1) e o último comando (102/10 → 102/11, com o tempo de resposta medido no M4)", _gradeChaves));
        _abaM3.Controls.Add(Estilo.Quadro("Comandos de chave recebidos (102/10 do Módulo 2 e do operador no Módulo 3) e a resposta do Módulo 6", _gradeComandos));
        var reconhecer = new Button { Text = "Reconhecer selecionado", AutoSize = true, Height = 30 };
        reconhecer.Click += (_, _) => Reconhece(selecionado: true);
        var reconhecerRegra = new Button { Text = "Reconhecer a regra", AutoSize = true, Height = 30 };
        reconhecerRegra.Click += (_, _) => ReconheceRegra();
        var reconhecerTodos = new Button { Text = "Reconhecer todos", AutoSize = true, Height = 30 };
        reconhecerTodos.Click += (_, _) => Reconhece(selecionado: false);
        _gradeEventos.CellDoubleClick += (_, _) => Reconhece(selecionado: true);
        var barraEventos = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        barraEventos.Controls.AddRange([reconhecer, reconhecerRegra, reconhecerTodos, new Label
        {
            Text = "Pedem reconhecimento (negrito) os disparos de regras temporais e P1; os de regras simples P2/P3 são informativos. Reconhecer é só da tela: não vai ao Módulo 3 nem muda os avisos.",
            AutoSize = true, Margin = new Padding(12, 8, 0, 0), ForeColor = Estilo.Cinza,
        }]);
        var eventos = new Panel { Dock = DockStyle.Fill };
        eventos.Controls.Add(_gradeEventos);
        eventos.Controls.Add(barraEventos);
        _abaRegras.Controls.Add(Estilo.Quadro("Disparos e normalizações das regras (o disparo também vai ao Módulo 3 como 104/1; a normalização fica no M4)", eventos));

        _filtroPacotes.Items.AddRange(["Todos os módulos", "Módulo 1 (MUs)", "Módulo 2 (proteção)", "Módulo 3 (supervisório)", "Módulo 6 (chaves)"]);
        _filtroPacotes.SelectedIndex = 0;
        _filtroPacotes.SelectedIndexChanged += (_, _) => _assinaturaPacotes = -1;
        var barra = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        barra.Controls.AddRange([new Label { Text = "Mostrar:", AutoSize = true, Margin = new Padding(0, 6, 4, 0) }, _filtroPacotes, _pausarPacotes,
            new Label { Text = $"(os últimos {MonitorModulos.MaximoPacotes} pacotes; heartbeats 1/1 não entram)", AutoSize = true, Margin = new Padding(12, 6, 0, 0), ForeColor = Estilo.Cinza }]);
        var pacotes = new Panel { Dock = DockStyle.Fill };
        pacotes.Controls.Add(_gradePacotes);
        pacotes.Controls.Add(barra);
        _abaPacotes.Controls.Add(Estilo.Quadro("Monitor de pacotes recebidos (mais recentes em cima)", pacotes));

        _abas.TabPages.AddRange([_abaGeral, _abaM1, _abaM2, _abaM6, _abaM3, _abaRegras, _abaPacotes]);
        return _abas;
    }

    private void AtualizaModulos()
    {
        var m = _modulo.Monitor.Instantaneo();
        AtualizaM1(m);
        AtualizaM2(m);
        AtualizaM6(m);
        AtualizaComandos(m);
        AtualizaEventosRegras(m);
        AtualizaPacotes(m);
    }

    private void AtualizaM1(InstantaneoMonitor m)
    {
        _abaM1.Text = $"M1 · Medições ({m.Medicoes.Count} MU)";
        var agora = DateTimeOffset.Now;
        Estilo.Sincroniza(_gradeMUs, m.Medicoes, x => x.IdMU, x =>
        [
            $"MU {x.IdMU}", x.Tipo, N(x.Ia), N(x.Ib), N(x.Ic), N(x.Va), N(x.Freq, "0.00"), x.Modo,
            x.Pacotes.ToString("N0", CultureInfo.CurrentCulture), x.Eventos99_2.ToString("N0", CultureInfo.CurrentCulture), Idade(agora - x.Quando),
        ], (linha, x) => linha.DefaultCellStyle.ForeColor = (agora - x.Quando).TotalSeconds > 3 ? Estilo.Cinza : SystemColors.ControlText);

        if (_abas.SelectedTab != _abaM1)
        {
            return;
        }

        _muSelecionada ??= m.Medicoes.FirstOrDefault()?.IdMU;
        if (_muSelecionada is null)
        {
            _grafico.Atualiza("Nenhuma MU enviou medições ainda", [], []);
            return;
        }

        var pontos = m.Series.GetValueOrDefault(_muSelecionada) ?? [];
        _grafico.Atualiza($"MU {_muSelecionada}", pontos, LimitesDasRegras(_muSelecionada));
    }

    /// <summary>Limites das regras ativas sobre ia, ib ou ic (as que citam idMU só valem para aquela MU).</summary>
    private List<(double, string)> LimitesDasRegras(string mu)
    {
        var limites = new List<(double, string)>();
        foreach (var c in _modulo.Gerencia.Condicoes.Where(c => c.Estado == EstadoCondicao.Ativa))
        {
            var termos = c.Expressao.Termos;
            var idMU = termos.FirstOrDefault(t => t.Campo == "idMU" && t.Operador == Operador.Igual);
            if (idMU is not null && idMU.Literal.Numero.ToString(CultureInfo.InvariantCulture) != mu)
            {
                continue;
            }

            foreach (var t in termos.Where(t => t.Campo is "ia" or "ib" or "ic" && t.Operador is not (Operador.Igual or Operador.Diferente)))
            {
                limites.Add((t.Literal.Numero, $"cond. {c.Id}: {t}"));
            }

            if (c.Expressao.Temporal is { Forma: FormaTemporal.Agregado, CampoAgregado: "ia" or "ib" or "ic" } a)
            {
                limites.Add((a.Limite, $"cond. {c.Id}: {c.Descricao}"));
            }
        }

        return limites;
    }

    private void AtualizaM2(InstantaneoMonitor m)
    {
        var ativos = m.Protecao.Count(e => e.Fim is null);
        _abaM2.Text = ativos > 0 ? $"M2 · Proteção ({ativos} ativo)" : $"M2 · Proteção ({m.Protecao.Count})";
        var agora = DateTimeOffset.Now;
        Recarrega(_gradeProtecao, m.Protecao.Count * 31 + ativos + (int)agora.ToUnixTimeSeconds(), m.Protecao, e => e.IdEvento, e =>
        [
            e.IdEvento, e.IdMU, $"F{e.Funcao}", N(e.CorrenteA), N(e.PickupA), Hora(e.Inicio), e.Fim is { } f ? Hora(f) : "—",
            e.Fim is null ? "ATIVO" : "encerrado", Idade((e.Fim ?? agora) - e.Inicio),
        ], (linha, e) => linha.DefaultCellStyle.ForeColor = e.Fim is null ? Estilo.Vermelho : Estilo.Cinza);
    }

    private void AtualizaM6(InstantaneoMonitor m)
    {
        _abaM6.Text = $"M6 · Chaves ({m.Chaves.Count})";
        var agora = DateTimeOffset.Now;
        Estilo.Sincroniza(_gradeChaves, m.Chaves, c => c.IdChave, c =>
        [
            c.IdChave, c.IdMU, c.Estado, c.Modo, c.UltimoComando ?? "—", c.Acao ?? "—", c.OrigemComando ?? "—", c.Resultado ?? "—",
            c.RespostaMs is { } r ? $"{r:0.0} ms" : "—", Idade(agora - c.Atualizado),
        ], (linha, c) =>
        {
            linha.Cells[2].Style.ForeColor = c.Estado is "FALHA" or "INDEFINIDA" ? Estilo.Vermelho : SystemColors.ControlText;
            linha.Cells[3].Style.ForeColor = c.Modo == "MANUTENCAO" ? Estilo.Ambar : SystemColors.ControlText;
            linha.Cells[7].Style.ForeColor = c.Resultado == "REJEITADO" ? Estilo.Vermelho : c.Resultado == "aguardando" ? Estilo.Ambar : SystemColors.ControlText;
        });
    }

    private void AtualizaComandos(InstantaneoMonitor m)
    {
        var manuais = m.Comandos.Count(c => c.Modulo == "3");
        _abaM3.Text = $"M3 · Comandos ({manuais} manual)";
        var assinatura = m.Comandos.Count * 7919 + m.Comandos.Count(c => c.Resultado is not null);
        Recarrega(_gradeComandos, assinatura, m.Comandos, c => c.IdComando, c =>
        [
            c.IdComando, c.Modulo == "3" ? "operador (M3)" : "proteção (M2)", c.IdChave, c.Acao, c.Origem, Hora(c.Quando),
            c.Resultado ?? "aguardando", c.RespostaMs is { } r ? $"{r:0.0} ms" : "—",
        ], (linha, c) => linha.DefaultCellStyle.ForeColor = c.Resultado is null ? Estilo.Ambar
            : c.Resultado == "REJEITADO" ? Estilo.Vermelho : SystemColors.ControlText);
    }

    private void AtualizaEventosRegras(InstantaneoMonitor m)
    {
        var pendentes = m.EventosRegras.Count(e => e.PendenteDeReconhecimento);
        var abertas = _modulo.Gerencia.Condicoes.Sum(c => c.Disparadas);
        _abaRegras.Text = pendentes > 0 ? $"Eventos das regras ({pendentes} a reconhecer)"
            : abertas > 0 ? $"Eventos das regras ({abertas} em aberto)" : $"Eventos das regras ({m.EventosRegras.Count})";
        var assinatura = m.EventosRegras.Count == 0 ? 0 : HashCode.Combine(m.EventosRegras.Count, m.EventosRegras[0].Id, pendentes);
        Recarrega(_gradeEventos, assinatura, m.EventosRegras, x => x.Id, x =>
        {
            var e = x.Evento;
            return
            [
                Hora(e.Instante), $"P{e.Prioridade}", e.IdCondicao, e.Descricao, e.Tipo == TipoTransicao.Disparo ? "DISPAROU" : "normalizou",
                e.Origem, e.ChaveIED, e.Tipo == TipoTransicao.Normalizacao ? $"{e.DuracaoMs / 1000:0.0##} s" : "—",
                e.Tipo == TipoTransicao.Normalizacao ? "—" : e.Silenciada ? "silenciada" : !x.ExigeReconhecimento ? "informativo"
                    : x.ReconhecidoEm is { } r ? $"ok {Hora(r)[..8]}" : "PENDENTE",
            ];
        }, (linha, x) =>
        {
            var cor = x.Evento.Tipo == TipoTransicao.Normalizacao || x.Evento.Silenciada || !x.ExigeReconhecimento ? Estilo.Cinza
                : x.Evento.Prioridade == 1 ? Estilo.Vermelho : Estilo.Ambar;
            linha.Cells[1].Style.ForeColor = cor;
            linha.Cells[4].Style.ForeColor = cor;
            linha.DefaultCellStyle.Font = x.PendenteDeReconhecimento ? Estilo.Negrito : null;
        });
    }

    private void Reconhece(bool selecionado)
    {
        long? id = selecionado && _gradeEventos.SelectedRows.Count == 1 && _gradeEventos.SelectedRows[0].Tag is long t ? t : null;
        if (selecionado && id is null)
        {
            return;
        }

        var n = _modulo.Monitor.Reconhece(id);
        if (n > 0)
        {
            _modulo.Log.Info($"Operador reconheceu {n} disparo(s)");
        }

        LiberaSelecao();
    }

    /// <summary>Reconhece de uma vez todos os pendentes da regra do evento selecionado.</summary>
    private void ReconheceRegra()
    {
        if (_gradeEventos.SelectedRows.Count != 1 || _gradeEventos.SelectedRows[0].Tag is not long idEvento)
        {
            return;
        }

        var (n, idCondicao) = _modulo.Monitor.ReconheceRegraDoEvento(idEvento);
        if (n > 0)
        {
            _modulo.Log.Info($"Operador reconheceu {n} disparo(s) da condição {idCondicao}");
        }

        LiberaSelecao();
    }

    /// <summary>
    /// Depois de reconhecer, solta a seleção: enquanto há linha selecionada a lista fica ancorada nela, e sem
    /// seleção volta a mostrar os eventos mais recentes no topo.
    /// </summary>
    private void LiberaSelecao()
    {
        _gradeEventos.ClearSelection();
        _assinaturas.Remove(_gradeEventos);
    }

    private void AtualizaPacotes(InstantaneoMonitor m)
    {
        if (_pausarPacotes.Checked || _abas.SelectedTab != _abaPacotes || m.PacotesVistos == _assinaturaPacotes)
        {
            return;
        }

        _assinaturaPacotes = m.PacotesVistos;
        var modulo = _filtroPacotes.SelectedIndex switch { 1 => "1", 2 => "2", 3 => "3", 4 => "6", _ => null };
        var itens = m.Pacotes.Where(p => modulo is null || p.Pacote.Modulo == modulo).ToArray();
        Recarrega(_gradePacotes, -1, itens, p => $"{p.Pacote.ChaveEmissor}|{p.Pacote.Tipo}|{p.Pacote.Seq}", p =>
        [
            Hora(p.Quando), NomeModulo(p.Pacote.Modulo), p.Pacote.Tipo, p.Pacote.IdOrigem, p.Pacote.Seq, p.Resumo,
        ]);
    }

    // ------------------------------------------------------------------ apoio

    private readonly Dictionary<DataGridView, int> _assinaturas = [];

    /// <summary>
    /// Recria as linhas de uma lista (mais recente em cima) só quando a assinatura muda; -1 força. Cada linha leva
    /// a chave do seu item (<see cref="DataGridViewRow.Tag"/>): a seleção acompanha o item, não a posição, e a rolagem
    /// mantém o item selecionado no mesmo lugar da tela mesmo quando chegam itens novos acima dele. Sem seleção, a
    /// rolagem fica na mesma linha, para o operador conseguir ler sem a lista pular.
    /// </summary>
    private void Recarrega<T>(DataGridView grade, int assinatura, IReadOnlyList<T> itens, Func<T, object> chave, Func<T, object[]> valores, Action<DataGridViewRow, T>? estilo = null)
    {
        if (assinatura != -1 && _assinaturas.TryGetValue(grade, out var anterior) && anterior == assinatura)
        {
            return;
        }

        _assinaturas[grade] = assinatura;
        var topo = grade.FirstDisplayedScrollingRowIndex;
        var selecionada = grade.SelectedRows.Count == 1 ? grade.SelectedRows[0] : null;
        var chaveSelecionada = selecionada?.Tag;
        var distanciaDoTopo = selecionada is null ? 0 : selecionada.Index - topo; // posição do item na tela

        grade.SuspendLayout();
        grade.Rows.Clear();
        DataGridViewRow? reencontrada = null;
        foreach (var item in itens)
        {
            var linha = grade.Rows[grade.Rows.Add(valores(item))];
            linha.Tag = chave(item);
            estilo?.Invoke(linha, item);
            if (chaveSelecionada is not null && Equals(linha.Tag, chaveSelecionada))
            {
                reencontrada = linha;
            }
        }

        grade.ClearSelection(); // tira a seleção automática da primeira linha
        if (reencontrada is not null)
        {
            reencontrada.Selected = true;
            var novoTopo = Math.Clamp(reencontrada.Index - distanciaDoTopo, 0, Math.Max(0, grade.Rows.Count - 1));
            grade.FirstDisplayedScrollingRowIndex = novoTopo;
        }
        else if (topo > 0 && topo < grade.Rows.Count)
        {
            grade.FirstDisplayedScrollingRowIndex = topo;
        }

        grade.ResumeLayout();
    }

    private static string N(double? v, string formato = "0.0") => v is { } x ? x.ToString(formato, CultureInfo.CurrentCulture) : "—";

    private static string Hora(DateTimeOffset t) => t.ToString("HH:mm:ss.fff", CultureInfo.CurrentCulture);

    private static string Idade(TimeSpan t) =>
        t.TotalSeconds < 1 ? $"{Math.Max(0, t.TotalMilliseconds):0} ms" : t.TotalSeconds < 120 ? $"{t.TotalSeconds:0.0} s" : $"{t.TotalMinutes:0} min";
}
