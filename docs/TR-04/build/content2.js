const L = require('./lib');
const { D, P, H, H1b, bullet, letter, cell, table, tcap, fig, spacer, W } = L;
const { Paragraph, TextRun } = D;
const { reqs, tests } = require('./reqs');

// linhas de pseudocódigo com recuo por espaços (NBSP)
const code = (lines) => lines.map((l) => {
  const n = l.length - l.trimStart().length;
  return new Paragraph({
    spacing: { after: 20, line: 240 },
    children: [new TextRun({ text: ' '.repeat(n) + l.trimStart(), font: 'Arial', size: 17 })],
  });
});
const mono = (lines) => lines.map((l) => {
  const n = l.length - l.trimStart().length;
  return new Paragraph({
    spacing: { after: 0, line: 240 },
    children: [new TextRun({ text: ' '.repeat(n) + l.trimStart(), font: 'Consolas', size: 16 })],
  });
});

const hdrPacote = [
  ['tipo', 'string', 'URI do pacote no formato `objeto/recurso` (ex.: “99/2”).'],
  ['versao', 'int', 'Versão do contrato; vale 1 em toda a v1.x.'],
  ['modulo', 'string', 'Módulo emissor (“1”, “2”, “4”, “6”...).'],
  ['idOrigem', 'int', 'Instância emissora: `idMU` no Módulo 1, `idChave` no Módulo 6 e 1 nos demais módulos.'],
  ['seq', 'long', 'Número do pacote, crescente por emissor.'],
  ['ts', 'long', 'Instante de geração, em epoch ms UTC.'],
];

function secao3() {
  const o = [];
  o.push(H1b('3 – Modelagem'));
  o.push(H(2, '3.1 – Blocos de elementos principais'));
  o.push(P('Na sequência é mostrado o diagrama de threads e filas que exemplifica a arquitetura. Cada bloco é um objeto e os principais objetos previstos na solução. As setas contínuas indicam o fluxo dos pacotes; as tracejadas, o acesso a estruturas compartilhadas (vetor de condições e contadores).'));
  o.push(...fig('fig_3_1_1_threads', 'Figura 3.1.1: Threads, filas e estruturas compartilhadas do Módulo 4.', { maxHcm: 20 }));
  o.push(tcap('Tabela 3.1.1: Threads do módulo e mecanismos de sincronização.'));
  o.push(table([1500, 1100, 4200, 2838], ['Thread', 'Quantidade', 'Função', 'Sincronização'], [
    ['Interface', '1', 'Laço de mensagens do Windows Forms; `Timer` de 500 ms lê um instantâneo dos contadores e do estado e esvazia a fila do log.', 'Só lê cópias; nunca bloqueia as threads de trabalho.'],
    ['Aceitadora', '1', '`AcceptTcpClient` na porta 5400; cria um receptor por conexão.', '`CancellationToken`; fechar o listener destrava a espera.'],
    ['Receptor', '1 por conexão (até 12)', 'Lê linhas NDJSON, valida, atualiza o emissor e a verificação de `seq`, conta e publica nas filas das condições aplicáveis.', '`Volatile.Read` do vetor de condições; `Interlocked`/`lock` nos contadores.'],
    ['Condição', '1 por condição ativa', 'Consome a fila própria (4096), avalia os termos, conta ocorrências, aplica o intervalo mínimo e enfileira o 104/1.', '`BlockingCollection` limitada; `CancellationToken`; estado da condição.'],
    ['Emissor M3', '1', 'Consome a fila de saída (1024), envia o 104/1, o relatório 104/2 a cada 0,5 s e o heartbeat 1/1 a cada 1 s, e reconecta a cada 500 ms.', 'Única escritora de `seqSaida` e do socket de saída.'],
    ['Watchdog', '1', 'A cada 500 ms marca conexões ATRASADA (2 s) ou PERDIDA (3 s) e fecha o socket.', 'Lê `ultimoVistoTicks` com `Volatile`.'],
  ], { cantSplit: true }));
  o.push(P('Todos os acessos às estruturas compartilhadas seguem a mesma lógica do vetor `resultadoBusca` da Prática 1: a escrita é protegida e a leitura é feita sobre uma cópia consistente. A diferença é que o módulo usa `Interlocked` para contadores escalares e `lock` curto para os mapas, o que custa menos que o Mutex do sistema operacional, necessário só entre processos.', { before: 120 }));
  o.push(P('A Figura 3.1.2 mostra o modelo conceitual do módulo, isto é, as entidades e as relações entre elas.'));
  o.push(...fig('fig_3_1_2_modelo_conceitual', 'Figura 3.1.2: Modelo conceitual do Módulo 4.', { maxHcm: 20 }));
  o.push(tcap('Tabela 3.1.2: Entidades do modelo conceitual.'));
  o.push(table([1900, 7738], ['Entidade', 'Descrição'], [
    ['Condição', 'Expressão do operador com `idCondicao`, texto canônico, termos (1 a 8), tipos declarados, inferidos e aplicáveis, estado, intervalo mínimo e uma thread. É imutável: editar equivale a criar outra condição.'],
    ['Termo', 'Comparação `campo operador literal`, com a posição no texto para as mensagens de erro.'],
    ['Pacote', 'Mensagem NDJSON recebida: cabeçalho comum e campos planos do tipo.'],
    ['Emissor', 'Instância que gera pacotes, identificada por (`modulo`, `idOrigem`), com último `seq`, pacotes perdidos e estado.'],
    ['Conexão', 'Canal TCP aceito, com a thread de leitura; pode carregar um ou mais emissores.'],
    ['Ocorrência', 'Par (condição, pacote) em que a condição foi satisfeita; pode originar no máximo um 104/1.'],
    ['Contadores', 'Totais por tipo, origem, condição e IED. A chave do IED é `idMU` quando o pacote o contém e, caso contrário, “modulo#idOrigem”.'],
    ['Notificação 104/1', 'Pacote de saída que referencia a condição e o pacote que a disparou.'],
    ['Enlace com o Módulo 3', 'Conexão cliente na porta 5300, com estado, tentativas e contador de saída.'],
    ['Entrada de log', 'Registro de instante, nível e mensagem.'],
  ]));

  o.push(H(2, '3.2 – Tabela geral de objetos IPSO e recursos de URI'));
  o.push(new Paragraph({
    alignment: D.AlignmentType.JUSTIFIED, spacing: { after: 120, line: 276 },
    children: [
      ...L.runs('Todos os recursos previstos entre as aplicações do sistema são identificados por códigos IPSO', { size: 21 }),
      new D.FootnoteReferenceRun(1),
      ...L.runs(' em padrão URI (`objeto/recurso`). Eles podem ser a designação de uma conexão para um evento, o formato de um pacote, o formato de um JSON específico, dentre outras coisas. Ajudam a racionalizar e identificar facilmente o recurso e a estruturar o pensamento. A tabela a seguir lista os recursos que o Módulo 4 recebe e envia; a coluna “Link” aponta a tabela que define o formato do pacote.', { size: 21 }),
    ],
  }));
  o.push(tcap('Tabela 3.2.1: Tabela IPSO de recursos do projeto usados pelo Módulo 4.'));
  const ob = (n, t) => [`**${n}**`, t];
  o.push(table([1500, 1500, 900, 4238, 1500], ['Objeto', 'Recurso – Nível 1', 'Nível 2', 'Significado', 'Link'], [
    [ob('1', 'Sistema'), ['**1**', 'Heartbeat'], '', 'Informa que o emissor está vivo, a cada 1 s, em toda conexão. O Módulo 4 recebe o 1/1 de todos os emissores e envia o seu ao Módulo 3.', 'Tabela 3.4.1.10'],
    [ob('99', 'Mensagens com medidas'), ['**1**', 'Medidas periódicas'], '', 'Medidas elétricas do MU em condições normais, no máximo a cada 100 ms. Recebido do Módulo 1.', 'Tabela 3.4.1.3'],
    ['', ['**2**', 'Medidas de evento'], '', 'Medidas do MU quando identificou uma grande mudança nos parâmetros, a cada 1 ms até o evento acabar. Recebido do Módulo 1.', 'Tabela 3.4.1.4'],
    [ob('101', 'Proteção'), ['**1**', 'Proteção atuou'], '', 'Início do evento de proteção (função 50 ou 51). Recebido do Módulo 2.', 'Tabela 3.4.1.5'],
    ['', ['**2**', 'Fim do evento'], '', 'Fim do evento de proteção (opcional). Recebido do Módulo 2.', 'Tabela 3.4.1.6'],
    [ob('102', 'Chaves'), ['**1**', 'Estado da chave'], '', 'Estado da chave, a cada 1 s e a cada mudança. Recebido do Módulo 6.', 'Tabela 3.4.1.7'],
    ['', ['**10**', 'Comando de chave'], '', 'Comando de abrir ou fechar a chave, enviado pelo Módulo 2 ao Módulo 6 e copiado ao Módulo 4.', 'Tabela 3.4.1.8'],
    ['', ['**11**', 'Confirmação do comando'], '', 'Confirmação de um comando, uma por comando. Recebido do Módulo 6.', 'Tabela 3.4.1.9'],
    [ob('104', 'Filtros'), ['**1**', 'Condição atendida'], '', 'Condição do operador atendida por um pacote; enviado pelo Módulo 4 ao Módulo 3 (opcional no contrato).', 'Tabela 3.4.3.2'],
    ['', ['**2**', 'Relatório periódico'], '', 'Totais de pacotes e de ocorrências, por IED e por condição, enviados a cada 0,5 s ao Módulo 3 (extensão do Módulo 4 que atende ao enunciado do professor).', 'Tabela 3.4.6.2'],
  ], { size: 17 }));

  o.push(H(2, '3.3 – Fluxo geral de mensagens'));
  o.push(P('A figura na sequência ilustra resumidamente as mensagens que são trocadas entre o Módulo 4 e os demais módulos.'));
  o.push(...fig('fig_3_3_1_fluxo_msgs', 'Figura 3.3.1: Fluxo geral de mensagens do Módulo 4.', { maxHcm: 8 }));
  o.push(P('Como observado, o Módulo 4 só envia pacotes ao Módulo 3. Dos Módulos 1, 2 e 6 ele recebe uma cópia dos pacotes, sem retornar nada. Quando uma condição é atendida, o módulo envia o 104/1; independentemente disso, envia o relatório periódico 104/2 a cada 0,5 s e o heartbeat 1/1 a cada 1 s. Não há mensagem de volta do Módulo 3 neste contrato. Para entender melhor a dinâmica, cada fluxo é tratado individualmente na seção 3.4.'));

  o.push(H(2, '3.4 – Modelagem detalhada dos recursos'));
  o.push(P('Os comportamentos dinâmicos do módulo são descritos como **eventos**, numerados de 1 a 7. Cada evento tem um diagrama (sequência ou fluxograma) e uma tabela com o algoritmo equivalente, como mostra a tabela a seguir.'));
  o.push(tcap('Tabela 3.4.1: Eventos modelados, threads responsáveis e figuras associadas.'));
  o.push(table([1100, 3300, 2500, 2738], ['Evento', 'Descrição', 'Thread', 'Figuras e tabelas'], [
    ['Evento 1', 'Chegada de uma linha em uma conexão: validar, contar e distribuir', 'Receptor (1 por conexão)', 'Figuras 3.4.1.1 e 3.4.3.1; Tabela 3.4.1.1'],
    ['Evento 2', 'Pacote na fila de uma condição: avaliar, contar e decidir o envio do 104/1', 'Condição (1 por condição)', 'Figuras 3.4.3.1 e 3.4.3.2; Tabela 3.4.3.1'],
    ['Evento 3', 'Validação, cadastro, pausa e remoção de uma condição', 'Interface e gerência', 'Figuras 3.4.2.1 e 3.4.2.2; Tabela 3.4.2.1'],
    ['Evento 4', 'Envio do 104/1 e do heartbeat 1/1 e reconexão ao Módulo 3', 'Emissor M3', 'Figuras 3.4.3.1 e 3.4.4.1; Tabela 3.4.4.1'],
    ['Evento 5', 'Supervisão de conexões (atrasada e perdida)', 'Watchdog', 'Figura 3.4.4.1; Tabela 3.4.4.1'],
    ['Evento 6', 'Atualização da interface por snapshot a cada 500 ms', 'Interface (Timer)', 'Figura 2.4.3.1; Tabela 3.4.5.2'],
    ['Evento 7', 'Emissão do relatório periódico 104/2 a cada 0,5 s', 'Emissor M3', 'Figura 3.4.6.1; Tabelas 3.4.6.1 e 3.4.6.2'],
  ]));

  o.push(H(3, '3.4.1 – Recepção e interpretação de pacotes'));
  o.push(P('A figura a seguir mostra o fluxo executado pela thread de cada conexão, desde a leitura da linha até a publicação do pacote nas filas das condições.'));
  o.push(...fig('fig_3_4_4_fluxo_recepcao', 'Figura 3.4.1.1: Fluxograma da recepção de um pacote.', { maxHcm: 19 }));
  o.push(P('Com base no diagrama, descreve-se o comportamento da thread receptora.'));
  o.push(tcap('Tabela 3.4.1.1: Algoritmo equivalente ao evento visto na Figura 3.4.1.1 (Evento 1).'));
  o.push(table([1700, 7938], ['Evento/Ação', 'Algoritmo'], [[
    ['**Evento 1**', '(chegada de uma linha)'],
    code([
      '1) Repita até a conexão terminar ou o cancelamento ser pedido:',
      '  a. linha = ReadLine (limite de 64 KiB)',
      '  b. Se o socket fechou ou deu erro: estado = PERDIDA; encerra a thread',
      '  c. Se a linha é maior que o limite ou o JSON é inválido ou falta algum campo do cabeçalho:',
      '      descartadosInvalidos++; registra no log; volta ao passo 1',
      '  d. t0 = Stopwatch.GetTimestamp()',
      '  e. Se tipo não é um dos 8 tipos tratados: ignoradosTipoDesconhecido++; volta ao passo 1',
      '  f. Atualiza o emissor (modulo, idOrigem): ultimoVistoTicks = t0',
      '      Se seq > ultimoSeq + 1: pacotesPerdidos += seq − ultimoSeq − 1',
      '      Se seq < ultimoSeq: o emissor reiniciou; recomeça a contagem de lacunas',
      '      ultimoSeq = seq',
      '  g. recebidosTotal++; recebidosPorTipo[tipo]++; recebidosPorOrigem[modulo#idOrigem]++',
      '  h. Se tipo = 1/1: volta ao passo 1 (serve só para vivacidade)',
      '  i. vet = Volatile.Read(vetorCondicoes)',
      '  j. Para cada condição c em vet com estado ATIVA e tipo ∈ c.tiposAplicaveis:',
      '      c.fila.Publica(pacote, t0)',
      '      Se a fila está cheia: descarta o mais antigo, insere o novo, descartadosFilaCondicao++',
      '2) Ao terminar: fecha o socket e libera a thread',
    ]),
  ]], { size: 18 }));
  o.push(P('O formato dos pacotes é mostrado na sequência. Todo pacote traz o cabeçalho comum da tabela a seguir.', { before: 120 }));
  o.push(tcap('Tabela 3.4.1.2: Cabeçalho comum de todos os pacotes.'));
  o.push(table([1700, 1700, 6238], ['Campo', 'Valores', 'Significado'], hdrPacote));

  const f991 = [
    ['idMU', 'int', 'Identificador do MU; igual a `idOrigem`.'],
    ['idAtivo', 'string', 'Ativo monitorado (ex.: “ALIM-03”).'],
    ['modo', 'string', '“NORMAL” (99/1) ou “EVENTO” (99/2).'],
    ['janelaMs', 'int', 'Intervalo do cálculo RMS, em ms.'],
    ['nPontos', 'int', 'Pontos da janela (32 a 128).'],
    ['ia, ib, ic', 'float', 'Corrente RMS por fase, em A.'],
    ['va, vb, vc', 'float (opc.)', 'Tensão RMS por fase, em V.'],
    ['freq', 'float (opc.)', 'Frequência, em Hz.'],
    ['harmA, harmB, harmC', 'float[] (opc.)', 'Harmônicas 1 a 10, em A. Lista: não filtrável na v1.0.'],
  ];
  o.push(tcap('Tabela 3.4.1.3: Formato do pacote de dados 99/1 (Módulo 1 → Módulo 4).'));
  o.push(table([2000, 1700, 5938], ['Campo', 'Valores', 'Significado'], [['URI', '99/1', 'Medidas periódicas, no máximo a cada 100 ms por MU.'], ...f991]));
  o.push(tcap('Tabela 3.4.1.4: Formato do pacote de dados 99/2 (Módulo 1 → Módulo 4).'));
  o.push(table([2000, 1700, 5938], ['Campo', 'Valores', 'Significado'], [['URI', '99/2', 'Medidas em evento, a cada 1 ms por MU até o evento acabar.'], ...f991, ['fasesDiscrepantes', 'string[]', 'Fases que sofreram a variação (ex.: [“A”]). Lista: não filtrável na v1.0.'], ['tsDeteccao', 'long', 'Instante em que o MU detectou o evento (epoch ms UTC).']]));
  o.push(tcap('Tabela 3.4.1.5: Formato do pacote de dados 101/1 (Módulo 2 → Módulo 4).'));
  o.push(table([2000, 1700, 5938], ['Campo', 'Valores', 'Significado'], [
    ['URI', '101/1', 'Proteção atuou (início do evento).'],
    ['idEvento', 'string', 'Identificador do evento (ex.: “M2-000123”).'],
    ['idMU', 'int', 'MU onde a proteção atuou.'],
    ['idAtivo', 'string', 'Ativo afetado.'],
    ['funcao', 'string', 'Função de proteção: “50” ou “51”.'],
    ['fases', 'string[]', 'Fases envolvidas. Lista: não filtrável na v1.0.'],
    ['correnteA', 'float', 'Corrente medida, em A.'],
    ['pickupA', 'float', 'Corrente de partida (pickup), em A.'],
    ['tsMedida', 'long', 'Instante da medida (cópia do `ts` do 99/x).'],
  ]));
  o.push(tcap('Tabela 3.4.1.6: Formato do pacote de dados 101/2 (Módulo 2 → Módulo 4).'));
  o.push(table([2000, 1700, 5938], ['Campo', 'Valores', 'Significado'], [
    ['URI', '101/2', 'Fim do evento de proteção (opcional).'],
    ['idEvento', 'string', 'Identificador do evento encerrado.'],
    ['idMU', 'int', 'MU onde a proteção atuou.'],
    ['idAtivo', 'string', 'Ativo afetado.'],
  ]));
  o.push(tcap('Tabela 3.4.1.7: Formato do pacote de dados 102/1 (Módulo 6 → Módulo 4).'));
  o.push(table([2000, 1700, 5938], ['Campo', 'Valores', 'Significado'], [
    ['URI', '102/1', 'Estado da chave, a cada 1 s e a cada mudança.'],
    ['idChave', 'int', 'Identificador da chave; igual a `idOrigem`.'],
    ['idAtivo', 'string', 'Ativo associado.'],
    ['idMU', 'int', 'MU que mede o trecho.'],
    ['estado', 'string', '“ABERTA”, “FECHADA”, “INDEFINIDA” ou “FALHA”.'],
    ['estadoA, estadoB, estadoC', 'string (opc.)', 'Estado por fase, com os mesmos valores.'],
  ]));
  o.push(tcap('Tabela 3.4.1.8: Formato do pacote de dados 102/10 (Módulo 2 → Módulo 4).'));
  o.push(table([2000, 1700, 5938], ['Campo', 'Valores', 'Significado'], [
    ['URI', '102/10', 'Comando de chave.'],
    ['idComando', 'string', 'Identificador do comando, no formato “<modulo>-<seq>”.'],
    ['idChave', 'int', 'Chave de destino.'],
    ['acao', 'string', '“ABRIR” ou “FECHAR”.'],
    ['origemComando', 'string', '“PROTECAO” ou “OPERADOR”.'],
    ['idEvento', 'string (opc.)', 'Evento que originou o comando.'],
    ['tsMedida', 'long (opc.)', 'Instante da medida copiado do 101/1.'],
  ]));
  o.push(tcap('Tabela 3.4.1.9: Formato do pacote de dados 102/11 (Módulo 6 → Módulo 4).'));
  o.push(table([2000, 1700, 5938], ['Campo', 'Valores', 'Significado'], [
    ['URI', '102/11', 'Confirmação do comando de chave (uma por comando).'],
    ['idComando', 'string', 'O mesmo do 102/10.'],
    ['idChave', 'int', 'Chave que executou.'],
    ['resultado', 'string', '“EXECUTADO”, “JA_NO_ESTADO” ou “REJEITADO”.'],
    ['estado', 'string', 'Estado da chave após o comando.'],
    ['tsExecucao', 'long', 'Instante em que o relé foi acionado.'],
  ]));
  o.push(tcap('Tabela 3.4.1.10: Formato do pacote de dados 1/1 (heartbeat; todos os módulos).'));
  o.push(table([2000, 1700, 5938], ['Campo', 'Valores', 'Significado'], [
    ['URI', '1/1', 'Heartbeat, a cada 1 s, acompanha todos os fluxos.'],
    ['intervaloMs', 'int', 'Intervalo de envio (1000). Serve só para vivacidade; não é filtrável.'],
  ]));
  o.push(P('As enumerações aceitas pelo validador de condições são: `modo` (NORMAL, EVENTO); `funcao` (“50”, “51”); `acao` (ABRIR, FECHAR); `origemComando` (PROTECAO, OPERADOR); `estado`, `estadoA`, `estadoB` e `estadoC` (ABERTA, FECHADA, INDEFINIDA, FALHA); `resultado` (EXECUTADO, JA_NO_ESTADO, REJEITADO).', { before: 120 }));

  o.push(H(3, '3.4.2 – Cadastro e validação de condições'));
  o.push(P('A figura a seguir mostra a interação entre o operador, a interface, a gerência de condições e as threads quando uma nova condição é cadastrada.'));
  o.push(...fig('fig_3_4_2_seq_cadastro', 'Figura 3.4.2.1: Diagrama de sequência do cadastro de uma condição.', { maxHcm: 12 }));
  o.push(...fig('fig_3_4_6_fluxo_cadastro', 'Figura 3.4.2.2: Fluxograma da validação e do cadastro.', { maxHcm: 20 }));
  o.push(tcap('Tabela 3.4.2.1: Algoritmo equivalente ao evento visto nas Figuras 3.4.2.1 e 3.4.2.2 (Evento 3).'));
  o.push(table([1700, 7938], ['Evento/Ação', 'Algoritmo'], [[
    ['**Evento 3**', '(cadastro)'],
    code([
      '1) A cada alteração do texto na interface, chama Valida(texto):',
      '  a. Analisa (descida recursiva): se a gramática falha, erro SINTAXE com a posição',
      '  b. Para cada termo:',
      '      campo ∉ catálogo: CAMPO_DESCONHECIDO',
      '      literal de tipo incompatível, ou texto com operador diferente de == e !=: TIPO_INCOMPATIVEL',
      '      campo enumerado com valor fora da enumeração: VALOR_FORA_DA_ENUMERACAO',
      '  c. tiposInferidos = interseção dos tipos que contêm cada campo citado',
      '      (um termo tipo == "99/2" também restringe os tipos)',
      '      Se a interseção é vazia: CONDICAO_INATINGIVEL',
      '  d. Se o operador declarou tipos: se algum não está em tiposInferidos: TIPOS_CONTRADITORIOS',
      '      tiposAplicaveis = declarados; senão tiposAplicaveis = tiposInferidos',
      '2) Ao confirmar:',
      '  a. id = Interlocked.Increment(proximoId); texto canônico = termos separados por " && "',
      '  b. Cria a fila (4096) e a thread; estado = ATIVA',
      '  c. novoVetor = copia(vetor) + condição; Volatile.Write(vetorCondicoes, novoVetor)',
      '3) Ao remover (ou pausar):',
      '  a. Remover: estado = ENCERRANDO; publica vetor sem a condição; fila.CompleteAdding()',
      '  b. A thread drena a fila, termina e o gerente faz Join; estado = ENCERRADA',
      '  c. Pausar: estado = PAUSADA; o distribuidor deixa de publicar nessa fila',
    ]),
  ]], { size: 18 }));
  o.push(P('A gramática e as regras semânticas da linguagem são resumidas nas tabelas seguintes.', { before: 120 }));
  o.push(tcap('Tabela 3.4.2.2: Gramática das condições (v1.0).'));
  o.push(table([1700, 7938], ['Elemento', 'Definição'], [
    ['condicao', '`termo ( "&&" termo )*`; até 8 termos e 200 caracteres.'],
    ['termo', '`campo operador literal`.'],
    ['operador', '`>`, `<`, `>=`, `<=`, `==`, `!=`.'],
    ['campo', 'Identificador do catálogo de campos filtráveis (tabelas 3.4.1.3 a 3.4.1.10; cabeçalho comum incluído).'],
    ['literal', 'Número (`-`? dígitos com ponto decimal opcional) ou texto entre aspas duplas, sem aspas internas.'],
    ['Execução', 'Campo ausente no pacote: termo falso. Tipo inesperado do valor: termo falso e `anomaliasTipoCampo++`. `==` entre números usa tolerância de 1e-6.'],
    ['Forma canônica', 'Termos separados por “ && ”, um espaço em torno de cada operador e texto sempre entre aspas duplas. É o conteúdo do campo `descricao` do 104/1.'],
  ]));
  o.push(tcap('Tabela 3.4.2.3: Exemplos de condições e resultado da validação.'));
  o.push(table([3700, 2600, 3338], ['Texto', 'Resultado', 'Tipos'], [
    ['`ia > 15 && idMU == 3`', 'válida', '99/1, 99/2'],
    ['`estado == "ABERTA"`', 'válida', '102/1, 102/11'],
    ['`funcao == "50" && correnteA > 200`', 'válida', '101/1'],
    ['`ia > 15 && estado == "ABERTA"`', 'CONDICAO_INATINGIVEL', 'nenhum tipo contém os dois campos'],
    ['`ia > "15"`', 'TIPO_INCOMPATIVEL', '—'],
    ['`xyz > 3`', 'CAMPO_DESCONHECIDO', '—'],
    ['`modo == "ALERTA"`', 'VALOR_FORA_DA_ENUMERACAO', '—'],
    ['`ia > 15 || ib > 15`', 'SINTAXE (disjunção prevista para v1.1)', '—'],
  ]));

  o.push(H(3, '3.4.3 – Avaliação e envio do pacote 104/1'));
  o.push(P('A figura a seguir ilustra o comportamento temporal desde a chegada de um 99/2 até o envio do 104/1.'));
  o.push(...fig('fig_3_4_1_seq_disparo', 'Figura 3.4.3.1: Diagrama de sequência da recepção de um 99/2 e do envio do 104/1.', { maxHcm: 12 }));
  o.push(...fig('fig_3_4_5_fluxo_avaliacao', 'Figura 3.4.3.2: Fluxograma da thread de uma condição.', { maxHcm: 21 }));
  o.push(tcap('Tabela 3.4.3.1: Algoritmo equivalente ao evento visto nas Figuras 3.4.3.1 e 3.4.3.2 (Evento 2).'));
  o.push(table([1700, 7938], ['Evento/Ação', 'Algoritmo'], [[
    ['**Evento 2**', '(pacote na fila da condição)'],
    code([
      '1) Enquanto não houver cancelamento nem fila fechada:',
      '  a. (pacote, t0) = fila.Take(token)',
      '  b. resultado = verdadeiro',
      '  c. Para cada termo, em ordem (curto-circuito do &&):',
      '      valor = pacote[campo]',
      '      Se ausente: resultado = falso',
      '      Senão, se o tipo do valor é inesperado: anomaliasTipoCampo++; resultado = falso',
      '      Senão: resultado = compara(valor, operador, literal)',
      '      Se resultado = falso: interrompe',
      '  d. Se resultado = verdadeiro:',
      '      ocorrenciasTotal++; ocorrenciasPorCondicao[id]++; ocorrenciasPorIED[chaveIED]++',
      '      Se agora − ultimoEnvio[(id, origem)] ≥ intervaloMinimoMs:',
      '          monta o 104/1 com os dados do pacote; ultimoEnvio[(id, origem)] = agora',
      '          filaSaida.Publica(104/1); se cheia: descarta o mais antigo e descartadosFilaSaida++',
      '      Senão: suprimidos104++',
      '  e. Registra a latência (Stopwatch − t0) no histograma de avaliação',
      '2) Se ocorrer exceção: estado = FALHA; registra no log; a thread termina (as demais seguem)',
      '3) Ao terminar: estado = ENCERRADA',
    ]),
  ]], { size: 18 }));
  o.push(P('O formato do pacote enviado é mostrado a seguir. O pacote é um JSON plano em uma linha, com `modulo` “4” e `idOrigem` 1. Segundo o contrato v1.1, o 104/1 é opcional e enviado por condição atendida.', { before: 120 }));
  o.push(tcap('Tabela 3.4.3.2: Formato do pacote de dados 104/1 (Módulo 4 → Módulo 3, porta 5300).'));
  o.push(table([2000, 1700, 5938], ['Campo', 'Valores', 'Significado'], [
    ['URI (`tipo`)', '“104/1”', 'Condição atendida.'],
    ['versao', 'int (1)', 'Versão do contrato.'],
    ['modulo', 'string (“4”)', 'Módulo emissor.'],
    ['idOrigem', 'int (1)', 'Instância emissora.'],
    ['seq', 'long', 'Número do pacote de saída, crescente.'],
    ['ts', 'long', 'Instante do envio, em epoch ms UTC.'],
    ['idCondicao', 'int', 'Identificador da condição atendida (auto-incremento).'],
    ['descricao', 'string', 'Texto canônico da condição (ex.: “ia > 15 && idMU == 3”). O limite de 200 caracteres é do módulo, não do contrato.'],
    ['tipoDisparo', 'string', '`tipo` do pacote que satisfez a condição (ex.: “99/2”).'],
    ['moduloDisparo', 'string', '`modulo` do pacote que satisfez a condição (ex.: “1”).'],
    ['idOrigemDisparo', 'int', '`idOrigem` do pacote que satisfez a condição (ex.: 3).'],
    ['seqDisparo', 'long', '`seq` do pacote que satisfez a condição (ex.: 4530).'],
  ]));
  o.push(tcap('Exemplo de pacote 104/1 (uma linha NDJSON):'));
  o.push(table([W], null, [[mono([
    '{"tipo":"104/1","versao":1,"modulo":"4","idOrigem":1,"seq":15,"ts":1792790360330,',
    ' "idCondicao":7,"descricao":"ia > 15 && idMU == 3","tipoDisparo":"99/2",',
    ' "moduloDisparo":"1","idOrigemDisparo":3,"seqDisparo":4530}',
  ])]], { size: 16 }));
  o.push(P('**Controle de taxa (antirrajada).** Com 10 MUs a 1 ms e até 10 condições, o módulo poderia gerar até 100 000 pacotes/s ao Módulo 3. Por isso, para cada par (condição, origem) é enviado no máximo um 104/1 por `intervaloMinimoMs` (padrão 100 ms, faixa de 0 a 60 000 ms). Todas as ocorrências são contadas; as que não geram envio entram em `suprimidos104`. Com o padrão, o teto é de 1 000 mensagens/s para 10 condições e 10 origens. Este valor é uma decisão do módulo, confirmada.', { before: 120 }));

  o.push(H(3, '3.4.4 – Saúde das conexões, falhas e enlace com o Módulo 3'));
  o.push(P('A figura a seguir mostra o tratamento das principais falhas: linha inválida, emissor perdido, queda do Módulo 3 e exceção em uma condição.'));
  o.push(...fig('fig_3_4_3_seq_falhas', 'Figura 3.4.4.1: Diagrama de sequência do tratamento de falhas.', { maxHcm: 13 }));
  o.push(tcap('Tabela 3.4.4.1: Algoritmos equivalentes aos eventos vistos na Figura 3.4.4.1 (Eventos 4 e 5; o Evento 7 está na seção 3.4.6).'));
  o.push(table([1700, 7938], ['Evento/Ação', 'Algoritmo'], [
    [['**Evento 4**', '(thread de saída)'], code([
      '1) Repita até o cancelamento:',
      '  a. Se enlace = DESCONECTADO: tenta Connect(Módulo 3, 5300) com NoDelay = true',
      '      Se falhar: aguarda 500 ms; relatoriosDescartados++; volta ao passo 1',
      '      Se conectar: enlace = CONECTADO',
      '  b. pacote = filaSaida.TryTake(até o menor entre o próximo heartbeat e o próximo relatório)',
      '  c. Se há pacote: seq = ++seqSaida; serializa em uma linha; envia; enviados104++',
      '      Se der erro de escrita: fecha o socket; enlace = DESCONECTADO',
      '  d. Se agora − ultimoHeartbeat ≥ 1000 ms: envia o 1/1 (intervaloMs = 1000)',
      '  e. Se agora ≥ proximoRelatorio: executa o Evento 7 (relatório 104/2)',
      '2) Com o enlace caído, o módulo continua recebendo, avaliando e contando;',
      '    a fila de saída retém até 1024 itens (os mais antigos são descartados e contados)',
    ])],
    [['**Evento 5**', '(watchdog)'], code([
      '1) A cada 500 ms, para cada conexão:',
      '  a. idade = agora − ultimoVistoTicks',
      '  b. Se idade ≥ 3 s: estado = PERDIDA; fecha o socket (destrava o receptor); registra no log',
      '  c. Senão, se idade ≥ 2 s: estado = ATRASADA (alerta na interface)',
      '  d. Senão: estado = ATIVA',
      '2) A liveness é por conexão; as lacunas de seq são por emissor (modulo, idOrigem)',
    ])],
  ], { size: 18 }));
  o.push(tcap('Tabela 3.4.4.2: Formato do heartbeat 1/1 enviado pelo Módulo 4.'));
  o.push(table([2000, 1700, 5938], ['Campo', 'Valores', 'Significado'], [
    ['URI (`tipo`)', '“1/1”', 'Heartbeat.'],
    ['versao, modulo, idOrigem', '1, “4”, 1', 'Cabeçalho comum do Módulo 4.'],
    ['seq, ts', 'long', 'Número de saída crescente (contador único, compartilhado com o 104/1 e o 104/2) e instante de envio.'],
    ['intervaloMs', 'int (1000)', 'Intervalo entre heartbeats.'],
  ]));

  o.push(H(3, '3.4.5 – Contadores locais e interface'));
  o.push(P('Os contadores são mantidos no módulo, sem alterar a estrutura definida pelo Módulo 3. A interface os lê a cada 500 ms por cópia consistente (Evento 6) e o Emissor M3 envia o resumo dos totais no 104/2 a cada 0,5 s (Evento 7).'));
  o.push(tcap('Tabela 3.4.5.1: Contadores locais e proteção contra concorrência.'));
  o.push(table([2900, 4538, 2200], ['Contador', 'Significado', 'Proteção'], [
    ['recebidosTotal, recebidosPorTipo, recebidosPorOrigem', 'Pacotes válidos recebidos, por tipo e por emissor.', '`Interlocked`; mapas com `lock`'],
    ['descartadosInvalidos', 'Linhas inválidas descartadas (JSON ou cabeçalho).', '`Interlocked`'],
    ['ignoradosTipoDesconhecido', 'Pacotes de `tipo` não tratado.', '`Interlocked`'],
    ['anomaliasTipoCampo', 'Campos com tipo de valor inesperado.', '`Interlocked`'],
    ['ocorrenciasTotal, ocorrenciasPorCondicao, ocorrenciasPorIED', 'Ocorrências de condições, por condição e por IED (`chaveIED`).', '`Interlocked`; mapas com `lock`'],
    ['enviados104, suprimidos104', '104/1 enviados e ocorrências suprimidas pelo controle de taxa.', '`Interlocked`'],
    ['enviados104_2, relatoriosDescartados', '104/2 enviados e períodos de relatório perdidos com o enlace caído.', '`Interlocked`'],
    ['descartadosFilaCondicao, descartadosFilaSaida', 'Itens descartados por fila cheia.', '`Interlocked`'],
    ['pacotesPerdidos (por emissor)', 'Soma das lacunas de `seq`.', 'Escrito só pelo receptor do emissor'],
  ]));
  o.push(P('Invariantes verificadas no teste T12: (i) a soma de `ocorrenciasPorIED` é igual a `ocorrenciasTotal`; (ii) `enviados104` + `suprimidos104` + pendentes na fila de saída + `descartadosFilaSaida` é igual a `ocorrenciasTotal`.', { before: 120 }));
  o.push(tcap('Tabela 3.4.5.2: Algoritmo equivalente ao evento de atualização da interface da Figura 2.4.3.1 (Evento 6).'));
  o.push(table([1700, 7938], ['Evento/Ação', 'Algoritmo'], [[
    ['**Evento 6**', '(Timer da interface, 500 ms)'],
    code([
      '1) snapshot = copia consistente dos contadores, das condições, das conexões e do enlace',
      '2) Atualiza os painéis ❶ a ❻ e a barra ❽ a partir do snapshot',
      '3) Esvazia a fila do log para o painel ❼',
      '4) Se o NTP não está sincronizado: mostra o aviso em ❶',
    ]),
  ]], { size: 18 }));

  o.push(H(3, '3.4.6 – Relatório periódico ao Módulo 3 (104/2)'));
  o.push(P('O enunciado do Módulo 4 exige um relatório em pacote JSON ao Módulo 3 a cada 0,5 s. O Módulo 4 o entrega no pacote **104/2**, enviado pela mesma thread, conexão e fila de numeração do 104/1 e do 1/1, que permanecem como definidos no contrato v1.1. O relatório é enviado mesmo quando não há ocorrências, e traz os totais por IED e por condição para que o Módulo 3 acumule por evento e por dispositivo.'));
  o.push(...fig('fig_3_4_7_seq_relatorio', 'Figura 3.4.6.1: Diagrama de sequência do relatório periódico 104/2 (Evento 7).', { maxHcm: 9 }));
  o.push(tcap('Tabela 3.4.6.1: Algoritmo equivalente ao evento visto na Figura 3.4.6.1 (Evento 7).'));
  o.push(table([1700, 7938], ['Evento/Ação', 'Algoritmo'], [[
    ['**Evento 7**', '(thread de saída, 500 ms)'],
    code([
      '1) proximoRelatorio = t0 + 500 ms (Stopwatch; o k-ésimo relatório vence em t0 + k × 500 ms)',
      '2) Quando agora ≥ proximoRelatorio (chamado pelo passo 1.e do Evento 4):',
      '  a. proximoRelatorio += 500 ms; se ainda agora ≥ proximoRelatorio: proximoRelatorio = agora + 500 ms',
      '      (o atraso não se acumula: nunca se enviam dois relatórios em seguida)',
      '  b. snapshot = cópia consistente dos contadores, das condições e dos emissores (a mesma da interface)',
      '  c. Monta o 104/2: totais, ocorrências por IED e por condição, emissores ativos e perdidos',
      '  d. seq = ++seqSaida; serializa em uma linha; envia; enviados104_2++',
      '      Se der erro de escrita: fecha o socket; enlace = DESCONECTADO',
      '3) O relatório é enviado também quando não há ocorrências; sem enlace, o período é só contado',
      '    (relatoriosDescartados) e nada é enfileirado, para não enviar relatórios velhos ao reconectar',
    ]),
  ]], { size: 18 }));
  o.push(tcap('Tabela 3.4.6.2: Formato do pacote de dados 104/2 (Módulo 4 → Módulo 3, porta 5300).'));
  o.push(table([2200, 1700, 5738], ['Campo', 'Valores', 'Significado'], [
    ['URI (`tipo`)', '“104/2”', 'Relatório periódico do Módulo 4.'],
    ['versao, modulo, idOrigem', '1, “4”, 1', 'Cabeçalho comum do Módulo 4.'],
    ['seq, ts', 'long', 'Número de saída crescente (contador único com o 104/1 e o 1/1) e instante de envio, em epoch ms UTC.'],
    ['intervaloMs', 'int (500)', 'Intervalo nominal entre relatórios.'],
    ['pacotesRecebidos', 'long', 'Pacotes válidos recebidos desde o início do programa.'],
    ['totalOcorrencias', 'long', 'Ocorrências de todas as condições (inclusive as suprimidas pelo controle de taxa do 104/1).'],
    ['emissoresAtivos, emissoresPerdidos', 'int', 'Emissores com pacotes recentes e emissores declarados perdidos.'],
    ['porIED', 'lista de {chaveIED, ocorrencias}', 'Ocorrências por IED. A soma é igual a `totalOcorrencias`.'],
    ['condicoes', 'lista de {idCondicao, descricao, estado, ocorrencias, porIED}', 'Uma entrada por condição existente; `estado` é ATIVA, PAUSADA ou FALHA e `porIED` repete a lista, só para a condição. Condições removidas saem da lista, mas as suas ocorrências continuam em `totalOcorrencias` e `porIED`.'],
  ]));
  o.push(tcap('Exemplo de pacote 104/2 (uma linha NDJSON, quebrada aqui para leitura):'));
  o.push(table([W], null, [[mono([
    '{"tipo":"104/2","versao":1,"modulo":"4","idOrigem":1,"seq":16,"ts":1792790360500,',
    ' "intervaloMs":500,"pacotesRecebidos":212904,"totalOcorrencias":1482,',
    ' "emissoresAtivos":12,"emissoresPerdidos":0,',
    ' "porIED":[{"chaveIED":"3","ocorrencias":1204},{"chaveIED":"1","ocorrencias":58},',
    '           {"chaveIED":"7","ocorrencias":217},{"chaveIED":"6#3","ocorrencias":3}],',
    ' "condicoes":[',
    '  {"idCondicao":1,"descricao":"ia > 15 && idMU == 3","estado":"ATIVA","ocorrencias":1204,',
    '   "porIED":[{"chaveIED":"3","ocorrencias":1204}]},',
    '  {"idCondicao":2,"descricao":"funcao == \\"50\\" && correnteA > 200","estado":"PAUSADA","ocorrencias":3,',
    '   "porIED":[{"chaveIED":"6#3","ocorrencias":3}]},',
    '  {"idCondicao":4,"descricao":"ia > 15 && idMU != 3","estado":"ATIVA","ocorrencias":275,',
    '   "porIED":[{"chaveIED":"1","ocorrencias":58},{"chaveIED":"7","ocorrencias":217}]}]}',
  ])]], { size: 16 }));
  o.push(P('**Tamanho.** Com 10 condições e 12 IEDs, o pacote tem, por estimativa, cerca de 6 KiB, bem abaixo do limite de 64 KiB por linha do contrato. Para o Módulo 3, o 104/2 serve de visão acumulada e o 104/1 de aviso imediato de cada ocorrência. Os dois são independentes: o 104/1 continua opcional no contrato e o 104/2 existe por exigência do enunciado.', { before: 120 }));

  // 3.5 Plano de testes
  o.push(H(2, '3.5 – Plano de testes'));
  o.push(P('Os testes usam simuladores dos outros módulos: `sim_emissores.py` gera MUs (modo normal e evento), Módulo 2 e Módulo 6 e permite injetar linhas inválidas; `mock_modulo3.py` escuta na porta 5300, registra os pacotes recebidos e pode ser derrubado e religado. A tabela a seguir lista os testes e os requisitos validados por cada um.'));
  o.push(tcap('Tabela 3.5.1: Plano de testes.'));
  o.push(table([600, 1500, 3600, 2900, 1038], ['Id', 'Teste', 'Procedimento', 'Resultado esperado', 'Req.'], tests.map((t) => [t[0], t[1], t[2], t[3], t[4]]), { size: 16 }));

  // 3.6 Rastreabilidade
  o.push(H(2, '3.6 – Matriz de rastreabilidade'));
  o.push(P('A matriz relaciona cada requisito aos cenários da seção 2.1 e aos testes da seção 3.5, para que nenhum requisito fique sem validação.'));
  o.push(tcap('Tabela 3.6.1: Rastreabilidade entre requisitos, cenários e testes.'));
  const LAB = {"1.1": "Descartar linhas inválidas sem derrubar a conexão", "1.2": "Ignorar tipo e campos desconhecidos", "1.3": "Emissor perdido após 3 s sem pacote", "1.4": "Isolamento de falha por condição", "1.5": "Operar com o Módulo 3 fora do ar e reconectar a cada 500 ms", "1.6": "Porta 5400 ocupada: erro e nova tentativa", "1.7": "Filas limitadas com descarte do item mais antigo", "1.8": "Encerramento ordenado das threads", "2.1": "Servidor TCP 5400, NDJSON, uma thread por conexão", "2.2": "Interpretar os 8 tipos de pacote recebidos", "2.3": "Gramática de condições (&&, 6 operadores, literais)", "2.4": "Validação semântica com código e posição do erro", "2.5": "idCondicao por auto-incremento", "2.6": "Tipos declarados e inferidos (interseção)", "2.7": "Uma thread e uma fila por condição", "2.8": "Cadastro, pausa, retomada e remoção em operação", "2.9": "Envio do 104/1 conforme o contrato", "2.10": "Heartbeat 1/1 a cada 1 s", "2.11": "Contadores locais atômicos", "2.12": "Controle de taxa do 104/1 (padrão 100 ms)", "2.13": "Lacunas de seq por emissor", "2.14": "Interface gráfica", "2.15": "Persistência das condições (P3)", "2.16": "Contingência UDP (P3)", "2.17": "Relatório periódico 104/2 ao Módulo 3 a cada 0,5 s", "3.1": "Latência de avaliação ≤ 5 ms (p99)", "3.2": "Latência até o 104/1 ≤ 20 ms (p99)", "3.3": "Vazão de 10 000 pacotes/s por 60 s", "3.4": "Interface fluida (snapshot a cada 500 ms)", "3.5": "Reprodutibilidade em menos de 30 minutos", "3.6": "Aviso de relógio sem NTP"};
  o.push(table([700, 5300, 1738, 1900], ['Req.', 'Requisito', 'Cenários', 'Testes'], reqs.map((r) => [r[1], LAB[r[1]], r[6], r[7]]), { size: 16 }));

  // 3.7 Reprodutibilidade
  o.push(H(2, '3.7 – Metodologia, reprodutibilidade e roteiro de execução'));
  o.push(P('Este TR foi produzido com a metodologia **Spec-Driven Development** do projeto GitHub spec-kit: cada decisão fica registrada em um artefato versionado e o texto do TR cita a sua origem. A tabela a seguir relaciona os artefatos do repositório às seções deste documento.'));
  o.push(tcap('Tabela 3.7.1: Artefatos do spec-kit e seções do TR.'));
  o.push(table([3700, 5938], ['Artefato (`specs/001-filtros-tempo-real`)', 'Conteúdo e seção do TR'], [
    ['`.specify/memory/constitution.md`', 'Sete princípios: fidelidade ao contrato, tempo real e concorrência, robustez, independência, rastreabilidade, reprodutibilidade e simplicidade (base da seção 2.2).'],
    ['`spec.md`', 'Histórias de usuário, requisitos FR-001 a FR-019 e critérios SC-001 a SC-008 (seções 1.2, 2.1 e 2.2).'],
    ['`plan.md` e `research.md`', 'Contexto técnico e decisões R1 a R9: distribuição, filas, contadores, interface, gramática, tipos, antirrajada, conexão versus emissor e tempo (seções 2.4 e 3.1).'],
    ['`data-model.md`', 'Entidades e invariantes (seção 3.1 e Tabela 3.4.5.1).'],
    ['`contracts/`', 'Catálogo dos pacotes recebidos, esquema JSON do 104/1 e gramática das condições (seções 3.2 e 3.4).'],
    ['`quickstart.md`', 'Roteiro de execução ponta a ponta (a seguir).'],
    ['`tasks.md`', 'Lista de tarefas por fase, com o estado de cada uma.'],
  ]));
  o.push(P('**Roteiro de execução previsto** (a ser validado por um colega, como pede o requisito 3.5, quando o código for entregue):', { before: 120 }));
  [
    'Instalar o .NET 8 SDK e o Python 3.11; garantir as portas 5400 e 5300 livres e os computadores com NTP ativo;',
    'Compilar: `dotnet build src/Filtros.App`;',
    'Subir o mock do Módulo 3: `python tests/integracao/mock_modulo3.py --porta 5300`;',
    'Executar o módulo e conferir o estado ESCUTANDO em ❶;',
    'Cadastrar `ia > 15 && idMU == 3` e confirmar `idCondicao = 1` e os tipos 99/1 e 99/2;',
    'Enviar a carga: `python tests/integracao/sim_emissores.py --mus 10 --evento --taxa-ms 1`;',
    'Conferir no mock os pacotes 104/1, 104/2 (a cada 0,5 s) e 1/1 e, na interface, os contadores; repetir os testes T1 a T16.',
  ].forEach((t, i) => o.push(letter(t, i + 1)));
  o.push(P('Observação: o repositório contém hoje a especificação, o plano, os contratos e este TR; o código-fonte e os simuladores serão produzidos na etapa seguinte, a partir de `tasks.md`.', { before: 120, italics: true }));

  // Apêndices
  o.push(H1b('Apêndice A – Mapeamento para o padrão IEEE 830'));
  o.push(P('Para facilitar a avaliação segundo o padrão IEEE 830 (especificação de requisitos de software), a tabela a seguir relaciona as suas seções às seções deste TR.'));
  o.push(table([3300, 6338], ['Seção da IEEE 830', 'Onde está neste TR'], [
    ['1.1 Propósito e 1.2 Escopo', 'Seção 1.1'],
    ['1.3 Definições, siglas e abreviações', 'Apêndice C'],
    ['1.4 Referências', 'Apêndice C'],
    ['1.5 Visão geral do documento', 'Resumo geral e Sumário'],
    ['2.1 Perspectiva do produto', 'Seções 1.1, 1.2 e 2.5 (Figuras 1.1.1, 1.2.1, 2.5.1)'],
    ['2.2 Funções do produto', 'Seção 1.2 e Tabela 1.2.1 (casos de uso)'],
    ['2.3 Características dos usuários', 'Seção 1.1 (operador e demais módulos)'],
    ['2.4 Restrições', 'Seção 1.3'],
    ['2.5 Premissas e dependências', 'Seção 1.3 e Apêndice B'],
    ['3.1 Interfaces externas', 'Seções 2.4.3 (usuário), 2.5 (comunicação) e 3.4.1 a 3.4.4 (pacotes)'],
    ['3.2 Requisitos funcionais', 'Tabela 2.2.1 (classe 2) e Seção 3.4'],
    ['3.3 Requisitos de desempenho', 'Tabela 2.2.1 (requisitos 3.1 a 3.4)'],
    ['3.4 Restrições de projeto', 'Seção 2.4.1 e Tabela 2.4.1.1'],
    ['3.5 Atributos (confiabilidade, manutenção, portabilidade)', 'Tabela 2.2.1 (classes 1 e 3) e seção 3.7'],
    ['Verificação e rastreabilidade', 'Seções 3.5 e 3.6'],
  ]));

  o.push(H(1, 'Apêndice B – Decisões e itens em aberto'));
  o.push(tcap('Tabela B.1: Decisões confirmadas.'));
  o.push(table([500, 3300, 1500, 4338], ['Nº', 'Item', 'Situação', 'Descrição'], [
    ['1', 'Plataforma C# / .NET 8 com Windows Forms', 'Confirmado', 'Seguem a Prática 1; os outros módulos podem ser substituídos por simuladores em Python nos testes.'],
    ['2', 'Intervalo mínimo de 100 ms do 104/1 por (condição, origem)', 'Confirmado', 'Antirrajada do módulo; o contrato não fixa taxa para o 104/1. É configurável de 0 a 60 000 ms.'],
    ['3', 'Metas de latência de 5 ms (avaliação) e 20 ms (envio do 104/1) em p99', 'Confirmado', 'O contrato fixa só o caminho crítico de 42 ms, do qual o Módulo 4 está fora.'],
    ['4', 'Módulo 6 com uma conexão por instância e várias chaves', 'Confirmado', '`idOrigem` = `idChave`; o módulo separa conexão e emissor.'],
    ['5', 'Numeração do `seq` de saída', 'Confirmado', 'Um contador único por emissor (módulo 4, origem 1) para 104/1, 104/2 e 1/1.'],
    ['6', 'Relatório periódico 104/2 a cada 0,5 s', 'Requisito do enunciado', 'Obrigatório, por ser exigência do professor (item d), e mantido junto com o 104/1 e o 1/1 do contrato (requisito 2.17, teste T16). O formato está na Tabela 3.4.6.2.'],
    ['7', 'Módulo 3 receber e tratar o 104/1 e o 104/2', 'Confirmado', 'O Módulo 3 confirmou que receberá o 104/1 e o 104/2 nos formatos das Tabelas 3.4.3.2 e 3.4.6.2. O 104/1 é opcional no contrato; o 104/2 é extensão do Módulo 4 e entra na próxima versão do contrato (v1.2).'],
    ['8', 'Identificação do autor', 'Concluído', 'Nome, matrícula, e-mail e telefone preenchidos na ficha e no cabeçalho.'],
  ], { cantSplit: true }));

  o.push(H(1, 'Apêndice C – Definições e referências'));
  o.push(tcap('Tabela C.1: Siglas e termos.'));
  o.push(table([2200, 7438], ['Termo', 'Significado'], [
    ['IED', 'Dispositivo eletrônico inteligente (aqui, o MU ou a chave, identificados por `idMU` ou “modulo#idOrigem”).'],
    ['MU', 'Measurement unit (merge unit) da IEC 61850, que mede correntes e tensões e as publica na rede.'],
    ['NDJSON', 'JSON delimitado por linhas: um objeto JSON por linha.'],
    ['IPSO', 'Convenção `objeto/recurso` usada para identificar os pacotes.'],
    ['SE', 'Subestação de energia.'],
    ['p99', 'Percentil 99: valor abaixo do qual ficam 99 % das medições.'],
    ['Antirrajada', 'Controle de taxa que limita o 104/1 por condição e origem.'],
  ]));
  o.push(P('**Referências**', { before: 160, after: 60 }));
  [
    'Contrato de Pacotes v1.1 do grupo (diagrama drawio), versão completa e atual; Contrato de Pacotes – resumo v1.0 (desatualizado).',
    'Modelo de requisitos – exemplo Módulo 1 (Prof. Alan Petrônio Pinheiro); TR do Módulo 1 v1.1 (Victor), usado para alinhamento.',
    'Sugestões de trabalho para a disciplina de Sistemas em Tempo Real (Prof. Alan Petrônio Pinheiro).',
    'Prática 1 – threads, exclusão mútua e interface por temporizador (SCTR/UFU).',
    'IEC 61850 – redes e sistemas de comunicação para automação de subestações.',
    'IEEE Std 830-1998 – Recommended Practice for Software Requirements Specifications.',
    'GitHub spec-kit – Spec-Driven Development: https://github.com/github/spec-kit',
  ].forEach((t) => o.push(bullet(t)));
  return o;
}

module.exports = { secao3 };
