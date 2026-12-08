using Filtros.Core;
using Filtros.Core.Condicoes;
using Filtros.Core.Pacotes;
using Filtros.Net;
using Filtros.Net.Condicoes;
using Filtros.Net.Desempenho;

namespace Filtros.App;

/// <summary>
/// Janela principal do Módulo 4 (TR-04 v1.2, Figura 2.4.3.1), com os oito elementos:
/// ❶ estado do servidor e do enlace; ❷ condições; ❸ botões; ❹ editor; ❺ contadores por IED;
/// ❻ conexões e emissores; ❼ log; ❽ barra de status.
/// <para>
/// Só a thread da interface toca os controles. O <see cref="System.Windows.Forms.Timer"/> de 500 ms lê uma cópia do
/// estado (<see cref="Modulo4.Instantaneo"/>) e esvazia a fila do log (Evento 6, req. 3.4); as threads de
/// trabalho nunca chamam a interface.
/// </para>
/// </summary>
internal sealed partial class JanelaPrincipal : Form
{
    private readonly Modulo4 _modulo;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = Contrato.PeriodoInterfaceMs };

    // ❶
    private readonly Label _servidor = Valor();
    private readonly Label _enlace = Valor();
    private readonly Label _conexoes = Valor();
    private readonly Label _pacotesPorSegundo = Valor();
    private readonly Label _ocorrencias = Valor();
    private readonly Label _ntp = Valor();
    private readonly Label _avisos = Valor();
    private readonly Label _rotuloServidor = Rotulo("Servidor :5400:");
    private readonly Label _rotuloEnlace = Rotulo("Enlace M3:");

    // ❷ ❸
    private readonly DataGridView _gradeCondicoes = Estilo.Grade(
        ("Id", 5), ("Condição", 40), ("Tipos", 15), ("Estado", 10), ("Thread", 7), ("Ocorr.", 9), ("Suprim.", 8), ("Interv.", 8), ("Episódios", 13), ("Prior.", 5), ("Avisos", 11));

    private readonly Button _botaoPausar = Botao("Pausar / Retomar");

    // ❹
    private readonly TextBox _expressao = new() { Dock = DockStyle.Top, Font = new Font(FontFamily.GenericMonospace, 11f) };
    private readonly Label _validacao = new() { Dock = DockStyle.Top, AutoSize = false, Height = 64, Padding = new Padding(0, 4, 0, 0), UseMnemonic = false };
    private readonly Dictionary<string, CheckBox> _tiposDeclarados = [];
    private readonly NumericUpDown _intervalo = new()
    {
        Minimum = 0,
        Maximum = Contrato.IntervaloMinimoMaximoMs,
        Value = Contrato.IntervaloMinimoPadraoMs,
        Increment = 50,
        Width = 90,
    };

    private readonly Button _botaoConfirmar = Botao("Confirmar (ATIVA)");
    private readonly ComboBox _prioridade = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110, Items = { "P1 — alta", "P2 — média", "P3 — baixa" }, SelectedIndex = 1 };

    // ❺ ❻ ❼ ❽
    private readonly DataGridView _gradeIED = Estilo.Grade(("IED", 22), ("Recebidos", 16), ("Ocorr.", 12));
    private readonly Label _totais = new() { Dock = DockStyle.Bottom, Height = 40, Font = Estilo.Negrito, UseMnemonic = false };
    private readonly DataGridView _gradeEmissores = Estilo.Grade(
        ("Módulo", 20), ("idOrigem", 11), ("Estado", 14), ("Último pacote", 16), ("Seq perdidos", 13), ("Conexão", 11));

    private readonly ListBox _log = new()
    {
        Dock = DockStyle.Fill,
        DrawMode = DrawMode.OwnerDrawFixed,
        IntegralHeight = false,
        HorizontalScrollbar = true,
        Font = new Font(FontFamily.GenericMonospace, 9f),
    };

    private readonly ToolStripStatusLabel _latencia = new();
    private readonly ToolStripStatusLabel _filaSaida = new();
    private readonly ToolStripStatusLabel _descartes = new();
    private readonly ToolStripStatusLabel _estadoAplicacao = new();
    private readonly ToolStripStatusLabel _relogio = new() { Spring = true, TextAlign = ContentAlignment.MiddleRight };

    private readonly ToolStripMenuItem _menuAtraso = new("Atrasar a condição selecionada em 50 ms por pacote (T6)") { CheckOnClick = true };

    public JanelaPrincipal(Modulo4 modulo)
    {
        _modulo = modulo;
        Text = "Módulo 4 — Filtros em Tempo Real (STR)";
        Size = new Size(1400, 900);
        MinimumSize = new Size(1100, 700);
        StartPosition = FormStartPosition.CenterScreen;

        // Visão geral (Figura 2.4.3.1 do TR) na primeira aba; as demais organizam o que chega de cada módulo.
        var geral = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty };
        geral.RowStyles.Add(new RowStyle(SizeType.Percent, 44));
        geral.RowStyles.Add(new RowStyle(SizeType.Percent, 32));
        geral.RowStyles.Add(new RowStyle(SizeType.Percent, 24));
        geral.Controls.Add(DuasColunas(MontaCondicoes(), MontaEditor(), 62), 0, 0);
        geral.Controls.Add(DuasColunas(MontaContadores(), MontaEmissores(), 52), 0, 1);
        geral.Controls.Add(Estilo.Quadro("❼ Log", _log), 0, 2);

        var principal = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(6) };
        principal.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        principal.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        principal.Controls.Add(MontaEstado(), 0, 0);
        principal.Controls.Add(MontaAbas(geral), 0, 1);

        var status = new StatusStrip();
        status.Items.AddRange([_latencia, new ToolStripSeparator(), _filaSaida, new ToolStripSeparator(), _descartes, new ToolStripSeparator(), _estadoAplicacao, _relogio]);

        Controls.Add(principal);
        Controls.Add(status);
        Controls.Add(MontaMenu());

        _log.DrawItem += DesenhaLinhaLog;
        _timer.Tick += (_, _) => Atualiza();
        Shown += (_, _) =>
        {
            Atualiza();
            _timer.Start();
            _expressao.Focus();
        };
        FormClosing += AoFechar;
        ValidaEditor();
    }

    // ------------------------------------------------------------------ montagem

    private static readonly object[] Exemplos =
    [
        "Exemplos de regras…",
        "IA > 300   — simples (enunciado do professor)",
        "ia > 15 && idMU == 3   — simples, só a MU 3",
        "ia > 300 por 200ms   — persistência: vale por 200 ms seguidos",
        "ia > 300 normaliza ia < 280   — histerese: 1 disparo por episódio",
        "conta(ia > 300) >= 5 em 1s   — contagem em janela deslizante",
        "media(ia) > 250 em 1s   — média móvel de 1 s",
        "max(ic) >= 400 em 2s   — pico em janela de 2 s",
        "apos 102/10 sem 102/11 em 100ms por idComando   — comando de chave sem resposta",
        "apos 99/2 com 101/1 em 50ms por idMU   — evento de medição seguido de trip",
        "funcao == \"50\"   — proteção F50 atuou",
        "modo == \"MANUTENCAO\"   — chave em manutenção",
    ];

    private MenuStrip MontaMenu()
    {
        var arquivo = new ToolStripMenuItem("Arquivo");
        arquivo.DropDownItems.Add("Sair", null, (_, _) => Close());

        var condicoes = new ToolStripMenuItem("Condições");
        condicoes.DropDownItems.Add("Nova condição", null, (_, _) => NovaCondicao());
        condicoes.DropDownItems.Add("Pausar / retomar", null, (_, _) => PausaOuRetoma());
        condicoes.DropDownItems.Add("Remover", null, (_, _) => Remove());
        condicoes.DropDownItems.Add("Zerar contadores da condição", null, (_, _) => ZeraContadoresDaSelecionada());

        var testes = new ToolStripMenuItem("Testes");
        testes.DropDownItems.Add("Injetar falha na condição selecionada (T10)", null, (_, _) => InjetaFalha());
        _menuAtraso.Click += (_, _) => AlternaAtraso();
        testes.DropDownItems.Add(_menuAtraso);
        testes.DropDownItems.Add(new ToolStripSeparator());
        testes.DropDownItems.Add("Medir speedup: 1 thread × N threads (T15)", null, (_, _) => MedeSpeedup());
        testes.DropDownItems.Add("Zerar as medições de latência (p99)", null, (_, _) =>
        {
            _modulo.LatenciaAvaliacao.Zera();
            _modulo.LatenciaEnvio.Zera();
            _modulo.Log.Info("Medições de latência zeradas");
        });

        var avisos = new ToolStripMenuItem("Avisos");
        avisos.DropDownItems.Add("Enviar mensagem de teste", null, (_, _) =>
        {
            if (_modulo.Notificador is { } n)
            {
                n.EnfileiraTexto($"🔔 Mensagem de teste do Módulo 4 ({DateTime.Now:HH:mm:ss}). Os avisos de regras e do sistema chegam por aqui.");
                _modulo.Log.Info($"Mensagem de teste enfileirada para {n.Canais}");
            }
            else
            {
                MessageBox.Show(this, "Nenhum canal configurado. Defina as variáveis M4_WHATSAPP_* ou M4_TELEGRAM_* (veja o README) e reabra o módulo.",
                    "Avisos", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        });

        var registros = new ToolStripMenuItem("Registros");
        registros.DropDownItems.Add("Gravar perturbação agora (5 s antes e 5 s depois)", null, (_, _) =>
        {
            if (_modulo.Registrador is not { } r)
            {
                MessageBox.Show(this, "O registrador usa a pasta dos logs; ele está desligado com --logs off.", "Registros",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else if (!r.GravaAgora())
            {
                _modulo.Log.Info("Já há uma gravação de perturbação em andamento");
            }
        });
        registros.DropDownItems.Add("Abrir a pasta dos logs e registros", null, (_, _) =>
        {
            var pasta = _modulo.Registrador?.Pasta ?? Filtros.Net.Persistencia.ConfiguracaoGravadorLog.PastaPadrao;
            Directory.CreateDirectory(pasta);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", pasta) { UseShellExecute = true });
        });

        var ajuda = new ToolStripMenuItem("Ajuda");
        ajuda.DropDownItems.Add("Sobre", null, (_, _) => MessageBox.Show(this,
            "Módulo 4 – Filtragem de parâmetros e eventos em tempo real\n" +
            "Sistemas em Tempo Real – FEELT/UFU\n" +
            "Autor: José Lucas Lira Bizil · Orientação: Prof. Alan Petrônio Pinheiro\n\n" +
            "Regra simples: termo (&& termo)*, com >, <, >=, <=, == (ou =), !=\n" +
            "   ia > 15 && idMU == 3 · IA > 300 · estado == \"ABERTA\"\n\n" +
            "Regras temporais:\n" +
            "   ia > 300 por 200ms                 persistência (on-delay)\n" +
            "   ia > 300 normaliza ia < 280        histerese (dispara uma vez por episódio)\n" +
            "   conta(ia > 300) >= 5 em 1s         contagem em janela deslizante\n" +
            "   media(ia) > 250 em 1s              agregado (media, max, min)\n" +
            "   apos 102/10 sem 102/11 em 100ms por idComando    ausência de resposta\n" +
            "   apos 99/2 com 101/1 em 50ms por idMU             sequência",
            "Sobre", MessageBoxButtons.OK, MessageBoxIcon.Information));

        var menu = new MenuStrip();
        menu.Items.AddRange([arquivo, condicoes, avisos, registros, testes, ajuda]);
        return menu;
    }

    private Control MontaEstado()
    {
        var linha = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            WrapContents = true,
            Padding = new Padding(4),
            BackColor = Estilo.FundoOk,
        };
        linha.Controls.AddRange(
        [
            Rotulo("❶"), _rotuloServidor, _servidor, _rotuloEnlace, _enlace, Rotulo("Conexões:"), _conexoes,
            Rotulo("Pacotes/s:"), _pacotesPorSegundo, Rotulo("Ocorrências:"), _ocorrencias, Rotulo("NTP:"), _ntp, Rotulo("Avisos:"), _avisos,
        ]);
        return linha;
    }

    private Control MontaCondicoes()
    {
        var adicionar = Botao("Adicionar");
        adicionar.Click += (_, _) => NovaCondicao();
        _botaoPausar.Click += (_, _) => PausaOuRetoma();
        var remover = Botao("Remover");
        remover.Click += (_, _) => Remove();
        var zerar = Botao("Zerar contadores");
        zerar.Click += (_, _) => ZeraContadoresDaSelecionada();

        // Gestão de alarmes (ISA-18.2): prioridade e silêncio (shelving) da regra selecionada.
        var prioridade = Botao("Prioridade ▾");
        var menuPrioridade = new ContextMenuStrip();
        foreach (var (p, nome) in new[] { (1, "P1 — alta"), (2, "P2 — média"), (3, "P3 — baixa") })
        {
            menuPrioridade.Items.Add(nome, null, (_, _) =>
            {
                if (IdSelecionado is { } id)
                {
                    _modulo.Gerencia.DefinePrioridade(id, p);
                }
            });
        }

        prioridade.Click += (_, _) => menuPrioridade.Show(prioridade, new Point(0, prioridade.Height));
        var silenciar = Botao("Silenciar ▾");
        var menuSilencio = new ContextMenuStrip();
        foreach (var (minutos, nome) in new[] { (5, "Silenciar por 5 min"), (15, "Silenciar por 15 min"), (60, "Silenciar por 1 h"), (0, "Retirar o silêncio") })
        {
            menuSilencio.Items.Add(nome, null, (_, _) =>
            {
                if (IdSelecionado is { } id)
                {
                    _modulo.Gerencia.Silencia(id, TimeSpan.FromMinutes(minutos));
                }
            });
        }

        silenciar.Click += (_, _) => menuSilencio.Show(silenciar, new Point(0, silenciar.Height));

        var botoes = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 40, Padding = new Padding(0, 4, 0, 0) };
        botoes.Controls.AddRange([adicionar, _botaoPausar, remover, zerar, prioridade, silenciar, Rotulo("❸")]);

        var painel = new Panel { Dock = DockStyle.Fill };
        painel.Controls.Add(_gradeCondicoes);
        painel.Controls.Add(botoes);
        _gradeCondicoes.SelectionChanged += (_, _) => AtualizaBotoes();
        return Estilo.Quadro("❷ Condições (1 thread por condição)", painel);
    }

    private Control MontaEditor()
    {
        _expressao.TextChanged += (_, _) => ValidaEditor();
        _expressao.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter && _botaoConfirmar.Enabled)
            {
                e.SuppressKeyPress = true;
                Confirma();
            }
        };

        var tipos = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true };
        foreach (var tipo in CatalogoCampos.TiposFiltraveis)
        {
            var caixa = new CheckBox { Text = tipo, AutoSize = true };
            caixa.CheckedChanged += (_, _) => ValidaEditor();
            _tiposDeclarados[tipo] = caixa;
            tipos.Controls.Add(caixa);
        }

        var intervalo = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        intervalo.Controls.AddRange([Rotulo("Intervalo mínimo do 104/1 (ms):"), _intervalo, Rotulo("Prioridade:"), _prioridade]);

        var exemplos = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 330 };
        exemplos.Items.AddRange(Exemplos);
        exemplos.SelectedIndexChanged += (_, _) =>
        {
            if (exemplos.SelectedIndex > 0)
            {
                _expressao.Text = ((string)exemplos.SelectedItem!).Split("   —")[0];
                _expressao.Focus();
                _expressao.SelectionStart = _expressao.Text.Length;
            }
        };
        exemplos.SelectedIndex = 0;

        var validar = Botao("Validar");
        validar.Click += (_, _) => ValidaEditor();
        _botaoConfirmar.Click += (_, _) => Confirma();
        var botoes = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        botoes.Controls.AddRange([validar, _botaoConfirmar, exemplos]);

        var painel = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        // Dock = Top empilha de baixo para cima na ordem de inclusão: adiciona do último para o primeiro.
        painel.Controls.Add(botoes);
        painel.Controls.Add(intervalo);
        painel.Controls.Add(tipos);
        painel.Controls.Add(new Label { Text = "Tipos aplicáveis declarados (nenhum marcado = usar os inferidos):", Dock = DockStyle.Top, Height = 22 });
        painel.Controls.Add(_validacao);
        painel.Controls.Add(_expressao);
        painel.Controls.Add(new Label { Text = "Regra (ex.: ia > 15 && idMU == 3 · ia > 300 por 200ms · veja os exemplos):", Dock = DockStyle.Top, Height = 20, UseMnemonic = false });
        return Estilo.Quadro("❹ Editor de condição", painel);
    }

    private Control MontaContadores()
    {
        var painel = new Panel { Dock = DockStyle.Fill };
        painel.Controls.Add(_gradeIED);
        painel.Controls.Add(_totais);
        return Estilo.Quadro("❺ Contadores locais (por IED)", painel);
    }

    private Control MontaEmissores() => Estilo.Quadro("❻ Conexões e emissores", _gradeEmissores);

    private static TableLayoutPanel DuasColunas(Control esquerda, Control direita, float percentualEsquerda)
    {
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, percentualEsquerda));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100 - percentualEsquerda));
        t.Controls.Add(esquerda, 0, 0);
        t.Controls.Add(direita, 1, 0);
        return t;
    }

    // UseMnemonic = false: no Windows Forms, "&" em um Label vira atalho de teclado e "&&" apareceria como "&".
    private static Label Rotulo(string texto) => new() { Text = texto, AutoSize = true, Margin = new Padding(10, 6, 2, 0), UseMnemonic = false };

    private static Label Valor() => new() { AutoSize = true, Font = Estilo.Grande, Margin = new Padding(2, 3, 12, 0), Text = "—", UseMnemonic = false };

    private static Button Botao(string texto) => new() { Text = texto, AutoSize = true, Height = 30, Padding = new Padding(8, 0, 8, 0) };

    // ------------------------------------------------------------------ editor (Evento 3, passo 1)

    private IReadOnlyCollection<string> Declarados() =>
        _tiposDeclarados.Where(kv => kv.Value.Checked).Select(kv => kv.Key).ToArray();

    /// <summary>Validação a cada alteração do texto (TR Evento 3, passo 1): erros com código, coluna e motivo.</summary>
    private void ValidaEditor()
    {
        var texto = _expressao.Text;
        if (string.IsNullOrWhiteSpace(texto))
        {
            MostraValidacao("Digite uma condição, por exemplo: ia > 15 && idMU == 3", Estilo.Cinza, SystemColors.Window, valida: false);
            return;
        }

        var r = ValidadorCondicao.Valida(texto, Declarados());
        if (r.Valida)
        {
            var e = r.Expressao!;
            var aplicaveis = e.TiposDeclarados.Count > 0 ? $" · aplicáveis: {string.Join(", ", e.TiposAplicaveis)}" : string.Empty;
            MostraValidacao($"✔ válida — tipos inferidos: {string.Join(", ", e.TiposInferidos)}{aplicaveis}\nForma canônica: {e.TextoCanonico}",
                Estilo.Verde, Estilo.FundoOk, valida: true);
        }
        else
        {
            MostraValidacao("✘ " + string.Join("\n✘ ", r.Erros.Select(x => x.ToString())), Estilo.Vermelho, Estilo.FundoErro, valida: false);
        }
    }

    private void MostraValidacao(string texto, Color cor, Color fundo, bool valida)
    {
        _validacao.Text = texto;
        _validacao.ForeColor = cor;
        _expressao.BackColor = fundo;
        _botaoConfirmar.Enabled = valida;
        _botaoConfirmar.BackColor = valida ? Estilo.FundoOk : SystemColors.Control;
    }

    /// <summary>Confirmar (TR Evento 3, passo 2): gera o id, cria a fila e a thread e publica o novo vetor.</summary>
    private void Confirma()
    {
        var r = _modulo.Gerencia.Cadastra(_expressao.Text, Declarados(), (int)_intervalo.Value, _prioridade.SelectedIndex + 1);
        if (!r.Sucesso)
        {
            ValidaEditor();
            return;
        }

        _expressao.Clear();
        foreach (var caixa in _tiposDeclarados.Values)
        {
            caixa.Checked = false;
        }

        Atualiza();
        SelecionaCondicao(r.Condicao!.Id);
    }

    private void NovaCondicao()
    {
        _expressao.Focus();
        _expressao.SelectAll();
    }

    // ------------------------------------------------------------------ comandos sobre a condição selecionada

    private int? IdSelecionado =>
        _gradeCondicoes.SelectedRows.Count == 1 && _gradeCondicoes.SelectedRows[0].Tag is int id ? id : null;

    private void SelecionaCondicao(int id)
    {
        foreach (DataGridViewRow linha in _gradeCondicoes.Rows)
        {
            linha.Selected = linha.Tag is int t && t == id;
        }
    }

    private void PausaOuRetoma()
    {
        if (IdSelecionado is not { } id || _modulo.Gerencia.Busca(id) is not { } c)
        {
            return;
        }

        _ = c.Estado == EstadoCondicao.Pausada ? _modulo.Gerencia.Retoma(id) : _modulo.Gerencia.Pausa(id);
        Atualiza();
    }

    private void Remove()
    {
        if (IdSelecionado is not { } id)
        {
            return;
        }

        var resposta = MessageBox.Show(this, $"Remover a condição {id}? O id não será reutilizado.", "Remover condição",
            MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (resposta == DialogResult.Yes)
        {
            // O Join da thread da condição roda fora da thread da interface (req. 3.4: interface fluida).
            Task.Run(() => _modulo.Gerencia.Remove(id));
        }
    }

    /// <summary>Zera só os números da condição selecionada exibidos na tela; os totais do 104/2 não mudam.</summary>
    private void ZeraContadoresDaSelecionada()
    {
        if (IdSelecionado is not { } id)
        {
            return;
        }

        var s = _modulo.Contadores.Instantaneo();
        _baseCondicao[id] = (s.OcorrenciasPorCondicao.GetValueOrDefault(id), s.SuprimidosPorCondicao.GetValueOrDefault(id));
        foreach (var ((cond, ied), n) in s.OcorrenciasPorCondicaoIED.Where(k => k.Key.IdCondicao == id))
        {
            _baseCondicaoIED[(cond, ied)] = n;
        }

        _modulo.Log.Info($"Contadores da condição {id} zerados na tela (os totais do 104/2 continuam)");
        Atualiza();
    }

    private void InjetaFalha()
    {
        if (IdSelecionado is { } id && _modulo.Gerencia.Busca(id) is { } c)
        {
            c.InjetaFalha();
            _modulo.Log.Aviso($"Teste T10: falha injetada na condição {id}; ela vai para FALHA na próxima avaliação");
        }
    }

    private void AlternaAtraso()
    {
        if (IdSelecionado is { } id && _modulo.Gerencia.Busca(id) is { } c)
        {
            c.InjetaAtraso(_menuAtraso.Checked ? 50 : 0);
            _modulo.Log.Aviso(_menuAtraso.Checked
                ? $"Teste T6: condição {id} atrasada em 50 ms por pacote (a fila dela vai encher e descartar o mais antigo)"
                : $"Teste T6: atraso da condição {id} removido");
        }
        else
        {
            _menuAtraso.Checked = false;
        }
    }

    /// <summary>Teste T15: speedup com 1 thread × N threads, em segundo plano para não travar a interface.</summary>
    private async void MedeSpeedup()
    {
        var expressoes = _modulo.Gerencia.Condicoes.Select(c => c.Expressao).Where(e => e.TiposAplicaveis.Contains("99/2")).ToList();
        var origem = "condições cadastradas que se aplicam ao 99/2";
        if (expressoes.Count < 2)
        {
            expressoes = BancadaSpeedup.CondicoesPadrao.Select(t => ValidadorCondicao.Valida(t).Expressao!).ToList();
            origem = "10 condições de exemplo";
        }

        _modulo.Log.Info($"Teste T15: medindo o speedup com {expressoes.Count} {origem}...");
        Cursor = Cursors.WaitCursor;
        try
        {
            var r = await Task.Run(() => BancadaSpeedup.Mede(expressoes));
            _modulo.Log.Info("Teste T15: " + r);
            MessageBox.Show(this, r.ToString(), "Speedup (T15)", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        finally
        {
            Cursor = Cursors.Default;
        }
    }

    // ------------------------------------------------------------------ encerramento (E6)

    private void AoFechar(object? sender, FormClosingEventArgs e)
    {
        _timer.Stop();
        Cursor = Cursors.WaitCursor;
        var ok = _modulo.Para(TimeSpan.FromSeconds(2));
        if (!ok)
        {
            MessageBox.Show(this, "Algumas threads não terminaram em 2 s.", "Encerramento", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
