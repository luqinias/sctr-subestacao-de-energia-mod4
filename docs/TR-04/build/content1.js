const L = require('./lib');
const { D, P, H, H1b, bullet, letter, cell, table, tcap, fig, spacer, W } = L;
const { Paragraph, TextRun, Table, TableRow, WidthType, AlignmentType } = D;
const { reqs } = require('./reqs');

const DATA = '29-10-2026';
const DATA2 = '01-11-2026';
const NOME = 'José Lucas Lira Bizil';
const MAT = '12411ECP005';

function bx(label, value, w, o = {}) {
  return cell([
    new Paragraph({ children: [new TextRun({ text: label, bold: true, size: 15, font: 'Arial' })], spacing: { after: 40 } }),
    new Paragraph({ children: L.runs(value, { size: 19 }), spacing: { after: 40 } }),
  ], w, { span: o.span });
}

function capa(numPaginas) {
  const out = [];
  // ---- página 1: capa (como no modelo do professor)
  out.push(new Paragraph({ spacing: { before: 3200, after: 120 }, alignment: AlignmentType.CENTER, children: [new TextRun({ text: 'MÓDULO 4:', size: 64, color: '00B050', font: 'Arial' })] }));
  out.push(new Paragraph({ spacing: { after: 120 }, alignment: AlignmentType.CENTER, children: [new TextRun({ text: 'FILTRAGEM DE PARÂMETROS E EVENTOS EM TEMPO REAL', bold: true, size: 56, font: 'Arial' })] }));
  out.push(new Paragraph({ spacing: { before: 200, after: 3800 }, alignment: AlignmentType.CENTER, children: [new TextRun({ text: 'PARA SUPERVISÓRIO DE SUBESTAÇÕES DE ENERGIA', bold: true, size: 32, font: 'Arial' })] }));
  out.push(P('Documento TR-04', { align: AlignmentType.LEFT, after: 0, size: 18 }));
  out.push(P('Versão 1.1 de novembro de 2026', { align: AlignmentType.LEFT, after: 0, size: 18 }));
  out.push(P('**Projeto da disciplina STR**', { align: AlignmentType.LEFT, after: 0, size: 20 }));
  out.push(P('www.feelt.ufu.br', { align: AlignmentType.LEFT, after: 0, size: 18 }));

  // ---- página 2: execução, equipe e ficha
  const ctr = (t, o = {}) => new Paragraph({ alignment: AlignmentType.CENTER, spacing: { after: o.after ?? 0 }, children: [new TextRun({ text: t, bold: o.bold, size: o.size || 16, font: 'Arial' })] });
  out.push(new Paragraph({ pageBreakBefore: true, alignment: AlignmentType.CENTER, spacing: { after: 160 }, children: [new TextRun({ text: 'Instituição:', size: 20, font: 'Arial' })] }));
  out.push(ctr('UNIVERSIDADE FEDERAL DE UBERLÂNDIA', { bold: true }));
  out.push(ctr('FACULDADE DE ENGENHARIA ELÉTRICA – FEELT', { bold: true }));
  out.push(ctr('CURSO DE GRADUAÇÃO EM ENGENHARIA DE COMPUTAÇÃO', { bold: true }));
  out.push(ctr('www.feelt.ufu.br', { bold: true, after: 360 }));
  out.push(ctr('Orientação (disciplina de Sistemas em Tempo Real):', { size: 18, after: 60 }));
  out.push(ctr('Prof. Alan Petrônio Pinheiro', { size: 22 }));
  out.push(ctr('FEELT – UFU', { after: 240 }));
  out.push(ctr('Execução e pesquisa:', { size: 18, after: 60 }));
  out.push(new Paragraph({ alignment: AlignmentType.CENTER, spacing: { after: 0 }, children: [new TextRun({ text: NOME, size: 22, font: 'Arial' })] }));
  out.push(new Paragraph({ alignment: AlignmentType.CENTER, spacing: { after: 500 }, children: [new TextRun({ text: 'Matrícula ' + MAT + ' – Módulo 4', size: 16, font: 'Arial' })] }));

  const c3 = 3212, c3b = 3214;
  const mk = (label, value) => [
    new Paragraph({ children: [new TextRun({ text: label, bold: true, size: 15, font: 'Arial' })], spacing: { after: 20 } }),
    new Paragraph({ children: L.runs(value, { size: 17 }), spacing: { after: 40 } }),
  ];
  const bxm = (items, w, span) => cell(items.flat(), w, { span });
  const rows = [
    new TableRow({ children: [bxm([mk('1. DATA VERSÃO ORIGINAL', DATA)], c3), bxm([mk('2. DATA ÚLTIMA ATUALIZAÇÃO', DATA2)], c3), bxm([mk('3. DATA COBERTA', 'OUT–NOV/26 (1ª ETAPA DO SEMESTRE)')], c3b)] }),
    new TableRow({ children: [
      bxm([mk('4. TÍTULO DESTE DOCUMENTO', 'REPORTE TÉCNICO DO MÓDULO 4 – FILTRAGEM DE PARÂMETROS E EVENTOS EM TEMPO REAL')], c3 * 2, 2),
      bxm([mk('5a. PROCESSO SEI DO P&D', '-'), mk('5b. NÚMERO PROJETO P&D', '-')], c3b)] }),
    new TableRow({ children: [
      bxm([mk('6. AUTOR(ES)', NOME.toUpperCase() + ' (MATRÍCULA ' + MAT + '); ORIENTAÇÃO: PROF. ALAN PETRÔNIO PINHEIRO (UFU)')], c3 * 2, 2),
      bxm([mk('5c. ETAPA DO PROJETO', '1ª ETAPA: REQUISITOS E MODELAGEM'), mk('5d. TIPO DE PRODUTO', 'DOCUMENTAÇÃO TÉCNICA DE SOFTWARE DE DISCIPLINA STR')], c3b)] }),
    new TableRow({ children: [
      bxm([mk('7. ENDEREÇO', 'AV. JOÃO NAVES DE ÁVILA, 2121, BLOCO 3N – UBERLÂNDIA – MG')], c3 * 2, 2),
      bxm([mk('8. NÚMERO DO DOCUMENTO', '**TR-04**')], c3b)] }),
    new TableRow({ children: [bxm([mk('9. DISTRIBUIÇÃO DESTE DOCUMENTO', 'DISTRIBUIÇÃO ABERTA A TODOS OS INTERESSADOS.')], W, 3)] }),
    new TableRow({ children: [bxm([mk('10. NOTAS COMPLEMENTARES', 'Baseado no Contrato de Pacotes v1.1 do grupo, nas sugestões de trabalho e no modelo de requisitos do professor (Módulo 1). As decisões e os itens em aberto estão no Apêndice B. O relatório periódico de 0,5 s (pacote 104/2) atende ao enunciado do professor e é uma extensão do Módulo 4 ao contrato.')], W, 3)] }),
    new TableRow({ children: [bxm([mk('11. RESUMO', 'ESTE DOCUMENTO DESCREVE OS REQUISITOS E A MODELAGEM DO MÓDULO 4, QUE RECEBE CÓPIA DOS PACOTES DOS MÓDULOS 1, 2 E 6, AVALIA CONDIÇÕES DEFINIDAS PELO OPERADOR (CADA UMA EM UMA THREAD INDEPENDENTE), CONTABILIZA LOCALMENTE OS EVENTOS E NOTIFICA O SUPERVISÓRIO (MÓDULO 3) COM O PACOTE 104/1 (POR CONDIÇÃO ATENDIDA) E COM UM RELATÓRIO PERIÓDICO EM JSON (PACOTE 104/2) A CADA 0,5 S. OS DEMAIS PACOTES SÃO RETRATADOS NOS OUTROS REPORTES TÉCNICOS. TODOS OS MÓDULOS CONSTITUEM UM SISTEMA SUPERVISÓRIO PARA O SETOR ELÉTRICO.')], W, 3)] }),
    new TableRow({ children: [bxm([mk('12. PALAVRAS-CHAVE', 'P&D; SISTEMA EM TEMPO REAL; SISTEMA SUPERVISÓRIO; FILTRAGEM DE EVENTOS; THREADS; IEC 61850; MEDIÇÃO EM SUBESTAÇÕES DE ENERGIA.')], W, 3)] }),
    new TableRow({ children: [bxm([mk('13. CLASSIFICAÇÃO SEGURANÇA', 'ABERTA')], c3), bxm([mk('14. NÚMERO DE PÁGINAS', String(numPaginas))], c3), bxm([mk('15. NOME DO RESPONSÁVEL PRINCIPAL E CONTATO', NOME.toUpperCase() + '. EMAIL: LUC.ASLIRA@UFU.BR. TELEFONE: (34) 99176-7688')], c3b)] }),
  ];
  out.push(new Table({ width: { size: W, type: WidthType.DXA }, columnWidths: [c3, c3, c3b], rows }));
  return out;
}

function historico() {
  return [
    new Paragraph({ pageBreakBefore: true, alignment: AlignmentType.CENTER, spacing: { after: 160 }, children: [new TextRun({ text: 'HISTÓRICO DE VERSÕES DESTE TR', bold: true, size: 32, font: 'Arial' })] }),
    tcap('Tabela 1 – Histórico de versões deste reporte técnico.'),
    table([1100, 1700, 6838], ['Versão', 'Data', 'Modificações'], [
      ['1.0', 'outubro/2026', [
        '• Principais elementos de projeto, threads e modelo conceitual',
        '• Requerimentos (robustez, funcionais e não funcionais) e plano de testes T1–T16',
        '• Modelagem de pacotes (1/1, 99/1, 99/2, 101/1, 101/2, 102/1, 102/10, 102/11 e 104/1) e fluxo de pacotes, conforme o Contrato de Pacotes v1.1',
        '• Linguagem de condições v1.0, máquinas de estados e interfaces básicas',
      ]],
      ['1.1', 'novembro/2026', [
        '• Relatório periódico em JSON ao Módulo 3 a cada 0,5 s (pacote 104/2, Evento 7, requisito 2.17, teste T16), conforme o enunciado do professor',
        '• Dados do autor, adaptação do cabeçalho e da capa para trabalho de estudante',
        '• Decisões confirmadas: C#/.NET 8 com Windows Forms, antirrajada de 100 ms, metas de latência (5 ms e 20 ms), `seq` único de saída e recebimento do 104/1 e do 104/2 pelo Módulo 3',
      ]],
    ], { headFill: '8EAADB' }),
    spacer(300),
  ];
}

function resumoGeral() {
  return [
    H1b('RESUMO GERAL'),
    P('Este reporte técnico descreve o **Módulo 4 – Filtragem de parâmetros e eventos em tempo real** do sistema de software “mockup” que compõe a solução de supervisório para o setor elétrico, de uma subestação (SE) que segue a norma IEC 61850. O sistema completo é formado por seis módulos desenvolvidos em paralelo e de forma independente, que se comunicam por pacotes JSON sobre TCP (uma linha por pacote), segundo o Contrato de Pacotes v1.1: Módulo 1 (measurement units – MUs), Módulo 2 (proteção), Módulo 3 (supervisório), Módulo 4 (filtros), Módulo 5 (eventos geográficos e CEP) e Módulo 6 (chaves).'),
    P('O Módulo 4 recebe, na porta 5400, uma cópia dos pacotes de medição (99/1 e 99/2), de proteção (101/1, 101/2, 102/10) e de estado de chaves (102/1, 102/11). O operador cadastra, pela interface gráfica, condições como `ia > 15 && idMU == 3`. Cada condição é avaliada em **uma thread independente**, sobre os tipos de pacote a que se aplica. Quando uma condição é atendida, o módulo contabiliza a ocorrência localmente (total, por IED e por condição) e envia o pacote **104/1** ao Módulo 3, na porta 5300, identificando a condição e o pacote que a disparou. Além disso, a cada 0,5 s ele envia ao Módulo 3 o **relatório periódico 104/2**, um JSON com os totais de pacotes e de ocorrências, por IED e por condição, como pede o enunciado do professor. O módulo também envia o heartbeat 1/1 a cada 1 s, reconecta-se ao Módulo 3 a cada 500 ms e declara um emissor perdido após 3 s sem pacotes.'),
    P('O documento segue a estrutura do modelo de requisitos do Módulo 1: introdução e escopo (seção 1), cenários, requisitos, versionamento, elementos de projeto e interfaces de comunicação (seção 2) e modelagem com blocos, threads, modelo conceitual, tabela IPSO, formatos de pacote, algoritmos, diagramas de sequência e fluxogramas (seção 3). Outros reportes técnicos da solução podem ser consultados para informações sobre os demais módulos. Inclui ainda o plano de testes (T1 a T16), a matriz de rastreabilidade entre requisitos, cenários e testes, o roteiro de reprodução e os apêndices com o mapeamento para o padrão IEEE 830 e as decisões e os itens em aberto. O documento foi produzido com a metodologia Spec-Driven Development (spec-kit).'),
  ];
}

function secao1() {
  const o = [];
  o.push(H(1, '1 – Introdução: visão geral da solução'));
  o.push(H(2, '1.1 – Propósito e escopo'));
  o.push(P('O propósito do Módulo 4 é **observar o tráfego de dados do supervisório e destacar, em tempo real, o que interessa ao operador**. Em vez de olhar todos os pacotes, o operador descreve em uma expressão simples (por exemplo, `ia > 15 && idMU == 3`) o que considera relevante. O módulo avalia a expressão a cada pacote recebido, conta quantas vezes ela ocorreu e avisa o Módulo 3 quando ocorre. O foco deste módulo é, portanto, a **filtragem e a contabilização de parâmetros e eventos**, e não a medição, a proteção nem o comando de chaves, que pertencem a outros módulos.'));
  o.push(...fig('fig_1_1_1_escopo', 'Figura 1.1.1: Visão geral de escopo do Módulo 4 no sistema supervisório.'));
  o.push(P('O Módulo 4 trabalha com cópias dos pacotes que os outros módulos já trocam entre si. Por isso ele atende aos requisitos de outros subsistemas:'));
  o.push(letter('Módulo 3 (supervisório): recebe o 104/1 e o relatório periódico 104/2 e identifica graficamente os eventos gerados pelo Módulo 4, por evento (acumulado) e por dispositivo;', 1));
  o.push(letter('Módulos 1, 2 e 6 (emissores): enviam ao Módulo 4 a mesma informação que enviam aos seus destinatários, sem esperar resposta;', 2));
  o.push(letter('operador: cadastra e acompanha as condições e os contadores pela interface gráfica.', 3));
  o.push(P('Dentro de uma mesma subestação podem existir vários MUs (até 10 neste projeto), cada um medindo uma parte do circuito (ver diagrama unifilar). Existe apenas uma instância do supervisório e dos serviços complementares, que devem processar as informações de todos os MUs. O Módulo 4 mantém uma conexão persistente por MU e trata cada conexão em uma thread própria.'));
  o.push(...fig('fig_1_1_2_cenario_se', 'Figura 1.1.2: Visão geral do cenário em uma subestação, com MUs, proteção, chaves, switch e supervisório.', { maxHcm: 13 }));

  o.push(H(2, '1.2 – Produto: perspectivas e funções'));
  o.push(P('O Módulo 4 é um aplicativo de desktop que atua como **servidor TCP na porta 5400** (os emissores são clientes) e como **cliente TCP do Módulo 3 na porta 5300**. Ele não participa do caminho crítico de 42 ms do contrato (99/2 → Módulo 2 → 102/10 → Módulo 6), mas deve seguir o requisito de tempo real da disciplina: cada condição é uma thread independente e a recepção nunca é bloqueada por uma condição lenta. As principais funções são:'));
  ['Receber e interpretar os pacotes 1/1, 99/1, 99/2, 101/1, 101/2, 102/1, 102/10 e 102/11, com tolerância a erros;',
   'Permitir ao operador cadastrar, validar, pausar, retomar e remover condições em tempo de execução;',
   'Avaliar cada condição em uma thread independente, sobre os tipos de pacote aplicáveis;',
   'Contabilizar localmente as ocorrências (total, por IED, por condição e por tipo);',
   'Enviar o pacote 104/1 ao Módulo 3 quando uma condição for atendida, com controle de taxa;',
   'Enviar ao Módulo 3 o relatório periódico 104/2 a cada 0,5 s, o heartbeat 1/1 a cada 1 s e reconectar-se a cada 500 ms;',
   'Supervisionar as conexões (3 s sem pacote = emissor perdido) e as lacunas de `seq`;',
   'Apresentar tudo em uma interface gráfica com log.'].forEach((t, i) => o.push(letter(t, i + 1)));
  o.push(...fig('fig_1_2_1_blocos_m4', 'Figura 1.2.1: Principais elementos de projeto do Módulo 4.', { maxHcm: 19 }));
  o.push(P('Descrevem-se agora os elementos da Figura 1.2.1:'));
  [
    '**Receptor TCP (porta 5400)**: aceita as conexões dos emissores e cria uma thread de leitura por conexão.',
    '**Decodificador e validador NDJSON**: separa as linhas, valida o cabeçalho comum (`tipo`, `versao`, `modulo`, `idOrigem`, `seq`, `ts`) e descarta o que for inválido, registrando em log.',
    '**Distribuidor**: lê o vetor imutável de condições e publica o pacote na fila das condições cujo tipo aplicável coincide com o do pacote.',
    '**Condições 1..N**: uma thread e uma fila por condição; avaliam os termos da expressão, contam as ocorrências e aplicam o controle de taxa do 104/1.',
    '**Emissor do Módulo 3**: thread única que envia o 104/1, o relatório 104/2 (a cada 0,5 s), o heartbeat 1/1 (a cada 1 s) e reconecta-se a cada 500 ms.',
    '**Contadores locais**: totais por tipo, por emissor, por condição e por IED, com atualização atômica.',
    '**Gerência de condições**: analisa a expressão (parser), valida, infere os tipos de pacote e cria, pausa ou remove as threads das condições.',
    '**Supervisão (watchdog)**: marca emissores como atrasados (2 s) ou perdidos (3 s) e libera os recursos.',
    '**Interface gráfica (Windows Forms)**: atualizada por temporizador de 500 ms a partir de cópias dos contadores e do estado.',
  ].forEach((t) => o.push(bullet(t)));
  o.push(P('A Figura 1.2.2 apresenta o diagrama de casos de uso. Os atores são o operador, os módulos emissores (1, 2 e 6) e o Módulo 3.', { before: 120 }));
  o.push(...fig('fig_1_2_2_casos_uso', 'Figura 1.2.2: Diagrama de casos de uso do Módulo 4.', { maxHcm: 18 }));
  o.push(tcap('Tabela 1.2.1: Casos de uso do Módulo 4.'));
  o.push(table([800, 2700, 1700, 4438], ['Id', 'Caso de uso', 'Ator', 'Descrição'], [
    ['UC01', 'Cadastrar condição', 'Operador', 'Digita a expressão e, opcionalmente, os tipos declarados e o intervalo mínimo do 104/1; confirma e recebe o `idCondicao`.'],
    ['UC02', 'Validar condição', 'Operador', 'Validação de sintaxe, campos, tipos e enumerações, com inferência dos tipos de pacote (incluído em UC01).'],
    ['UC03', 'Pausar / retomar condição', 'Operador', 'Suspende ou retoma a avaliação sem perder a condição.'],
    ['UC04', 'Remover condição', 'Operador', 'Encerra a thread da condição de forma ordenada; o id não é reutilizado.'],
    ['UC05', 'Receber pacotes', 'Módulos 1, 2 e 6', 'Recebe e valida os pacotes; inclui a distribuição às condições (UC06).'],
    ['UC06', 'Avaliar condições', '—', 'Cada thread de condição avalia os termos sobre os pacotes dos seus tipos.'],
    ['UC07', 'Emitir 104/1', 'Módulo 3', 'Estende UC06: quando a condição é atendida e o intervalo mínimo decorreu, envia o 104/1.'],
    ['UC08', 'Emitir heartbeat 1/1', 'Módulo 3', 'Envia o 1/1 a cada 1 s.'],
    ['UC09', 'Consultar contadores', 'Operador', 'Visualiza totais por IED, condição e tipo.'],
    ['UC10', 'Monitorar conexões e enlace', 'Operador', 'Vê o estado de cada emissor e do enlace com o Módulo 3.'],
    ['UC11', 'Consultar log', 'Operador', 'Vê descartes, erros e mudanças de estado.'],
    ['UC13', 'Emitir relatório periódico 104/2', 'Módulo 3', 'Inclui UC09: a cada 0,5 s lê os contadores e envia o relatório JSON, mesmo sem ocorrências.'],
    ['UC12', 'Persistir e carregar condições (P3)', 'Operador', 'Grava e recarrega as condições entre execuções.'],
  ]));

  o.push(P('A Tabela 1.2.2 confronta o enunciado do Módulo 4 (documento de sugestões de trabalho do professor) com este TR. Todos os itens do enunciado são atendidos; o que o contrato v1.1 do grupo define é mantido sem alteração e o relatório periódico entra como pacote adicional.', { before: 120 }));
  o.push(tcap('Tabela 1.2.2: Atendimento ao enunciado do Módulo 4.'));
  o.push(table([3000, 4338, 2300], ['Enunciado do professor', 'Como este TR atende', 'Requisitos'], [
    ['1. O usuário insere n regras dinamicamente: parâmetro (dentre as variáveis do Módulo 1), operador (<, = ou >) e valor numérico; ex.: `IA > 300`.', 'Atendido e ampliado: seis operadores (`>`, `<`, `>=`, `<=`, `==`, `!=`), literais numéricos ou de texto e conjunção `&&`; vale para os campos de todos os tipos do contrato v1.1 (ex.: `ia > 15 && idMU == 3`).', '2.3, 2.4, 2.6'],
    ['2. (a) Permitir que o usuário crie eventos dinâmicos.', 'Atendido: cadastro, pausa, retomada e remoção em operação, cada condição em uma thread independente.', '2.5, 2.7, 2.8'],
    ['3. (b) Contabilizar a quantidade de eventos total e por IED individualmente.', 'Atendido: contadores locais por IED, por condição e por tipo, visíveis na interface.', '2.11'],
    ['4. (c) Identificar os eventos com base no recebimento dos dados do Módulo 1.', 'Atendido para 99/1 e 99/2; ampliado a 101/1, 101/2, 102/1, 102/10 e 102/11, que o contrato v1.1 também entrega à porta 5400.', '2.1, 2.2, 2.7'],
    ['5. (d) Emitir um relatório em formato de pacote JSON ao Módulo 3 a cada 0,5 s.', 'Atendido: o pacote **104/2** é enviado ao Módulo 3 a cada 500 ms (± 50 ms), mesmo sem ocorrências, com totais de pacotes e de ocorrências, por IED e por condição (Evento 7, Tabela 3.4.6.1). O 104/1 por condição atendida e o heartbeat 1/1 do contrato v1.1 continuam como estão.', '2.9, 2.10, 2.11, 2.17, 3.4'],
    ['6. O Módulo 3 identifica graficamente os eventos do Módulo 4, por evento (acumulado) e por dispositivo.', 'O 104/1 traz `idCondicao`, `tipoDisparo`, `moduloDisparo` e `idOrigemDisparo`, o que permite ao Módulo 3 acumular por condição e por dispositivo.', '2.9'],
    ['7. Entregar relatório técnico em PDF (requerimentos de STR, diagramas, algoritmos) no modelo da sala ou no IEEE 830.', 'Este documento segue o modelo do professor e traz o mapeamento para o IEEE 830 no Apêndice A.', 'seções 2 e 3'],
  ], { size: 17 }));

  o.push(H(2, '1.3 – Restrições do produto e considerações'));
  o.push(P('A solução foi pensada para condições específicas e, nelas, identificaram-se as restrições e limitações da tabela a seguir.'));
  o.push(tcap('Tabela 1.3.1: Restrições e limitações previstas para o sistema.'));
  o.push(table([500, 3000, 6138], ['Nº', 'Restrição/limitação', 'Descrição/detalhamento'], [
    ['1', 'Depende do Contrato de Pacotes v1.1 (em revisão)', 'Portas, tipos e campos seguem a v1.1 do grupo (diagrama de 7 páginas), que prevalece sobre o resumo v1.0; os requisitos do enunciado do professor são todos atendidos (Tabela 1.2.2). O pacote 104/2 é uma extensão do Módulo 4, exigida pelo enunciado do professor, e não altera nenhum pacote do contrato. Mudanças futuras do contrato entram como nova versão deste TR.'],
    ['2', 'Transporte TCP com NDJSON', 'Um JSON plano por linha e conexão persistente com `TCP_NODELAY`. O UDP broadcast é só contingência (P3).'],
    ['3', 'Linguagem de condições v1.0', 'Apenas conjunção `&&`, seis operadores de comparação, literais número e texto. Sem `||`, parênteses nem funções (previstos para v1.1). Campos de lista (`harmA`, `harmB`, `harmC`, `fasesDiscrepantes`, `fases`) não são filtráveis.'],
    ['4', 'Dimensionamento', 'Até 10 MUs (12 conexões) e testado com até 10 condições ativas. Cerca de 10 000 pacotes/s em rajada.'],
    ['5', 'Contadores mantidos no módulo', 'Os contadores ficam no módulo, sem alterar a estrutura de dados do Módulo 3; só os totais do relatório 104/2 são transmitidos. Zeram ao fechar o programa.'],
    ['6', 'Fora do caminho crítico de 42 ms', 'O Módulo 4 só observa; falhas ou atrasos aqui não impedem a proteção. As metas de latência (≤ 5 ms e ≤ 20 ms) são do módulo.'],
    ['7', 'Sem redundância nem watchdog do processo', 'Se o aplicativo cair, nenhum mecanismo de contingência o reinicia.'],
    ['8', 'Plataforma Windows / .NET 8', 'C# com Windows Forms, como na Prática 1. Os outros módulos podem ser substituídos por simuladores em Python.'],
    ['9', 'Relógio sincronizado por NTP', 'A latência fim a fim usa `ts` do emissor; sem NTP, ela fica imprecisa (aviso na interface).'],
    ['10', 'Switch ethernet L3 e rede dedicada', 'Valem as mesmas condições de rede do Módulo 1 (VLAN, boa capacidade de tráfego).'],
    ['11', 'Módulo 6 com várias chaves por conexão', 'Confirmado: o Módulo 6 usa uma conexão por instância do programa, com várias chaves (`idOrigem` = `idChave`). O módulo trata conexão e emissor separadamente: uma conexão pode trazer vários `idOrigem`.'],
    ['12', '104/1 opcional no contrato e 104/2 adicional', 'O contrato v1.1 define o 104/1 como opcional (“por condição atendida”, porta 5300). O Módulo 4 implementa os dois: o 104/1 por condição atendida e o relatório periódico 104/2 a cada 0,5 s, exigido pelo enunciado do professor. O 104/2 usa a mesma conexão, o mesmo cabeçalho comum e o mesmo `seq` de saída; o Módulo 3 confirmou o seu recebimento (Apêndice B, item 7).'],
  ], { cantSplit: true }));
  return o;
}

function secao2() {
  const o = [];
  o.push(H(1, '2 – Requisitos'));
  o.push(H(2, '2.1 – Cenários de uso'));
  o.push(P('Os seguintes cenários foram identificados para o Módulo 4.'));
  const cen = [
    ['Cenário 1 – operação em condições normais', 'chegam pacotes 99/1 (até um a cada 100 ms por MU), 1/1 e 102/1; nenhuma condição é atendida. O módulo valida, distribui, avalia, atualiza os contadores de recebidos e envia ao Módulo 3 o heartbeat 1/1 (a cada 1 s) e o relatório periódico 104/2 (a cada 0,5 s, com ocorrências zeradas ou já acumuladas).', 'fig_2_1_1_cenario1', 'Figura 2.1.1: Cenário 1 – operação em condições normais.'],
    ['Cenário 2 – condição atendida (ocorrência isolada)', 'chega um 99/2 com `ia = 18` e `idMU = 3` e a condição `ia > 15 && idMU == 3` está ativa. O módulo conta a ocorrência e, passado o intervalo mínimo, envia o 104/1 ao Módulo 3.', 'fig_2_1_2_cenario2', 'Figura 2.1.2: Cenário 2 – condição atendida.'],
    ['Cenário 3 – rajada de 10 MUs em modo evento', 'os MUs enviam 99/2 a cada 1 ms (cerca de 10 000 pacotes/s). As threads das condições avaliam em paralelo, o limitador de taxa evita inundar o Módulo 3 e as ocorrências excedentes são contadas como suprimidas.', 'fig_2_1_3_cenario3', 'Figura 2.1.3: Cenário 3 – rajada de pacotes.'],
    ['Cenário 4 – falhas de comunicação e de entrada', 'linhas inválidas são descartadas; um emissor sem pacotes por 3 s é declarado perdido; o Módulo 3 cai e o módulo reconecta a cada 500 ms mantendo a contagem; uma condição com falha não afeta as demais.', 'fig_2_1_4_cenario4', 'Figura 2.1.4: Cenário 4 – falhas.'],
    ['Cenário 5 – cadastro dinâmico de condição', 'o operador digita uma nova expressão durante a operação. O módulo valida, infere os tipos, gera o `idCondicao`, cria a fila e a thread e publica o novo vetor de condições sem interromper a recepção.', 'fig_2_1_5_cenario5', 'Figura 2.1.5: Cenário 5 – cadastro dinâmico.'],
  ];
  cen.forEach(([t, d, f, c], i) => {
    o.push(letter(`**${t}**: ${d}`, 'abcde'[i]));
    o.push(...fig(f, c, { maxHcm: 9 }));
  });

  o.push(H(2, '2.2 – Requisitos e validação'));
  o.push(P('Com base no enunciado do Módulo 4, no Contrato de Pacotes v1.1, na Prática 1 e nas decisões tomadas pelo grupo, desenvolveu-se a lista de requisitos da tabela a seguir. A coluna “Prio” usa 1 (essencial), 2 (importante) e 3 (desejável); a coluna “Tipo de validação” aponta o teste do plano da seção 3.5.'));
  o.push(tcap('Tabela 2.2.1: Mapa de requerimentos.'));
  const rows = reqs.map((r) => [r[0], r[1], r[2], r[3], String(r[4]), r[5]]);
  o.push(table([1050, 560, 3150, 1750, 560, 2568], ['Classe', 'Nº req.', 'Requisito', 'Origem requisito', 'Prio', 'Tipo validação'], rows, { size: 16, headFill: 'B4C6E7' }));

  o.push(H(2, '2.3 – Versionamento'));
  o.push(P('Os recursos do software são distribuídos em versões conforme a tabela a seguir (■ = previsto para a versão; □ = recursos desejáveis).'));
  o.push(tcap('Tabela 2.3.1: Tabela de recursos do sistema e versão.'));
  o.push(table([1500, 8138], ['Versão', 'Recurso'], [
    ['1.0\n(1ª etapa)'.split('\n'), [
      '■ Servidor TCP na porta 5400, NDJSON, uma thread por conexão (req. 2.1, 2.2)',
      '■ Linguagem de condições com `&&`, validação, inferência de tipos e `idCondicao` automático (req. 2.3 a 2.6)',
      '■ Uma thread independente por condição, com cadastro dinâmico (req. 2.7, 2.8)',
      '■ Envio de 104/1 (com controle de taxa), relatório periódico 104/2 e heartbeat 1/1 (req. 2.9, 2.10, 2.12, 2.17)',
      '■ Contadores locais, supervisão de conexões e interface gráfica (req. 2.11, 2.13, 2.14)',
      '■ Robustez básica: descarte de linhas inválidas, filas limitadas, reconexão (req. 1.1 a 1.8)',
    ]],
    ['1.1\n(2ª etapa)'.split('\n'), [
      '□ Persistência das condições em arquivo local (req. 2.15)',
      '□ Escuta de datagramas UDP na porta 5400 (req. 2.16)',
      '□ Disjunção `||` e parênteses na linguagem de condições',
      '□ Medidas fim a fim com `ts` do emissor e exibição de histogramas de latência',
    ]],
    ['1.2\n(3ª etapa)'.split('\n'), [
      '□ Filtros sobre campos de lista (harmônicas e fases discrepantes)',
      '□ Exportação do log e dos contadores',
      '□ Watchdog externo do processo',
    ]],
  ]));

  o.push(H(2, '2.4 – Elementos de projeto'));
  o.push(H(3, '2.4.1 – Plataforma de software'));
  o.push(P('A arquitetura de software do Módulo 4 é registrada na figura a seguir. Observe que o processo roda em um único computador, com a rede ethernet de um lado (emissores) e o Módulo 3 do outro.'));
  o.push(...fig('fig_2_4_1_plataforma', 'Figura 2.4.1.1: Elementos da plataforma de software do Módulo 4.', { maxHcm: 12 }));
  o.push(P('Para cada elemento, a tabela a seguir traz a referência de implementação adotada.'));
  o.push(tcap('Tabela 2.4.1.1: Referências de implementação.'));
  o.push(table([2600, 3300, 3738], ['Elemento', 'Tecnologia', 'Observação'], [
    ['Linguagem e plataforma', 'C# 12 / .NET 8', 'Mesma família da Prática 1.'],
    ['Interface gráfica', 'Windows Forms (`System.Windows.Forms`)', '`Timer` de 500 ms; sem chamadas à interface a partir das threads de trabalho.'],
    ['Rede', '`System.Net.Sockets` (`TcpListener`, `TcpClient`)', '`NoDelay = true`; leitura por linha com limite de 64 KiB.'],
    ['JSON', '`System.Text.Json`', 'Leitura tolerante: ignora campos extras.'],
    ['Threads e filas', '`Thread`, `BlockingCollection<T>` limitada, `CancellationToken`', 'Uma thread por conexão e por condição; `Join` no encerramento.'],
    ['Sincronização', '`Interlocked`, `lock` (Monitor), `Volatile.Read`', 'Equivalente ao Mutex da Prática 1, com custo menor.'],
    ['Medição de tempo', '`Stopwatch`', 'Monotônico; não sofre ajustes de relógio.'],
    ['Testes', 'xUnit e simuladores em Python', '`sim_emissores.py` e `mock_modulo3.py`.'],
  ]));

  o.push(H(3, '2.4.2 – Máquinas de estados'));
  o.push(P('Com base nos cenários e requisitos, propõem-se três máquinas de estados: a da aplicação, a de cada condição e a de cada conexão.'));
  o.push(...fig('fig_2_4_2_fsm_app', 'Figura 2.4.2.1: Máquina de estados da aplicação.', { maxHcm: 14 }));
  o.push(tcap('Tabela 2.4.2.1: Estados e transições da aplicação.'));
  o.push(table([1900, 3300, 4438], ['Estado', 'Ações', 'Transições'], [
    ['E1 – Inicialização', 'Carrega configuração; verifica NTP e a porta 5400; (P3) carrega condições.', 'ok → E3; falha → E2.'],
    ['E2 – Erro de inicialização', 'Mostra o erro e tenta de novo a cada 500 ms.', 'retenta → E1.'],
    ['E3 – Inicia serviços', 'Inicia a thread aceitadora, a thread de saída, o watchdog e o temporizador da interface.', 'automática → E4.'],
    ['E4 – Operação normal', 'Aceita conexões, recebe, distribui, avalia, conta; envia 104/1, 104/2 e 1/1.', 'enlace com o Módulo 3 cai → E5; fechar → E6.'],
    ['E5 – Operação degradada', 'Módulo 3 indisponível: continua recebendo e contando; reconecta a cada 500 ms.', 'enlace restabelecido → E4; fechar → E6.'],
    ['E6 – Encerramento ordenado', 'Para a aceitação, drena as filas, `Join` das threads; (P3) grava as condições.', 'fim do processo.'],
  ]));
  o.push(...fig('fig_2_4_3_fsm_condicao', 'Figura 2.4.2.2: Máquina de estados de uma condição.', { maxHcm: 13 }));
  o.push(tcap('Tabela 2.4.2.2: Estados e transições de uma condição.'));
  o.push(table([1800, 3600, 4238], ['Estado', 'Significado', 'Transições'], [
    ['CRIADA', 'Texto recebido do operador.', 'validada com id gerado → ATIVA; inválida → RECUSADA (não ganha id).'],
    ['ATIVA', 'Thread viva; fila recebendo; avalia e conta.', 'pausar → PAUSADA; exceção → FALHA; remover → ENCERRANDO.'],
    ['PAUSADA', 'Thread bloqueada na fila; o distribuidor deixa de publicar.', 'retomar → ATIVA; remover → ENCERRANDO.'],
    ['FALHA', 'Exceção na thread; isolada das demais.', 'remover → ENCERRANDO.'],
    ['ENCERRANDO', 'Fila fechada; a thread drena e termina.', 'thread terminou → ENCERRADA.'],
    ['ENCERRADA', 'Thread terminada (`Join`); o `idCondicao` não é reutilizado.', '—'],
  ]));
  o.push(...fig('fig_2_4_4_fsm_conexao', 'Figura 2.4.2.3: Máquina de estados de uma conexão.', { maxHcm: 14, maxWcm: 12 }));
  o.push(tcap('Tabela 2.4.2.3: Estados e transições de uma conexão.'));
  o.push(table([1800, 3600, 4238], ['Estado', 'Significado', 'Transições'], [
    ['CONECTADA', 'Aceita pelo servidor; thread criada.', 'primeiro pacote válido → IDENTIFICADA; fechou antes → PERDIDA.'],
    ['IDENTIFICADA', 'Primeiro pacote válido: `modulo` e `idOrigem` conhecidos.', 'automática → ATIVA.'],
    ['ATIVA', 'Pacotes chegando há menos de 2 s.', '2 s sem pacote → ATRASADA; FIN/RST → PERDIDA.'],
    ['ATRASADA', 'De 2 s a 3 s sem pacote; alerta na interface.', 'chegou pacote → ATIVA; 3 s → PERDIDA.'],
    ['PERDIDA', '3 s sem pacote ou conexão fechada.', 'libera recursos → ENCERRADA.'],
    ['ENCERRADA', 'Socket fechado e thread liberada.', '—'],
  ]));
  o.push(P('Além da máquina de estados, o módulo deve prever os seguintes recursos, detalhados na seção 3:', { before: 120 }));
  ['Criação e remoção dinâmica de threads de condição;', 'Supervisão de emissores (watchdog) e das lacunas de `seq`;', 'Limitador de taxa do 104/1 por condição e origem;', 'Enlace resiliente com o Módulo 3 (reconexão e heartbeat);', 'Medição de latências e de tempos de resposta (`Stopwatch`).'].forEach((t, i) => o.push(letter(t, 'abcde'[i])));

  o.push(H(3, '2.4.3 – Interfaces de usuário'));
  o.push(P('Para caracterizar o sistema, a figura a seguir ilustra a interface principal indicando os recursos previstos. A interface é atualizada por um temporizador de 500 ms, que copia um instantâneo dos contadores e do estado; as threads de trabalho nunca acessam os controles diretamente.'));
  o.push(...fig('fig_2_4_5_gui', 'Figura 2.4.3.1: Interface principal da aplicação (protótipo).', { maxHcm: 14 }));
  o.push(P('Na sequência, uma breve descrição dos principais elementos:'));
  const guiRows = [
    ['❶', 'Barra de estado: servidor :5400 (ESCUTANDO/ERRO), enlace com o Módulo 3 :5300, número de conexões, pacotes por segundo, ocorrências e situação do NTP.'],
    ['❷', 'Lista de condições: id, texto, tipos aplicáveis, estado, thread, ocorrências, suprimidas e intervalo mínimo; uma linha por condição.'],
    ['❸', 'Botões Adicionar, Pausar/Retomar, Remover e Zerar contadores, aplicados à condição selecionada.'],
    ['❹', 'Editor de condição: campo da expressão com validação em tempo real (erros com posição), tipos inferidos, tipos declarados, intervalo mínimo do 104/1, Validar e Confirmar.'],
    ['❺', 'Contadores locais por IED (`idMU` ou origem): recebidos, ocorrências e ocorrências por condição, com totais.'],
    ['❻', 'Conexões e emissores: módulo, `idOrigem`, estado (ativo, atrasado, perdido), tempo do último pacote e `seq` perdidos.'],
    ['❼', 'Log: descartes, avisos, erros e mudanças de estado, com data e hora.'],
    ['❽', 'Barra de status: latência p99 da avaliação e do envio do 104/1, ocupação da fila de saída, descartes de fila e relógio.'],
  ];
  o.push(table([700, 8938], null, guiRows, { size: 19 }));

  o.push(H(2, '2.5 – Interfaces de comunicação e infra de TIC'));
  o.push(P('O módulo usa uma interface de rede ethernet, com dois sockets: um servidor TCP em `0.0.0.0:5400` para os emissores e um cliente TCP para o Módulo 3 (porta 5300). Todos os módulos estão na mesma rede (VLAN do supervisório) ligada por switch L3; o tráfego do Módulo 4 é, em sua maior parte, de entrada. A figura a seguir mostra a ligação básica.'));
  o.push(...fig('fig_2_5_1_rede', 'Figura 2.5.1 – Ligação básica das interfaces de rede do Módulo 4.', { maxHcm: 9 }));
  o.push(tcap('Tabela 2.5.1: Portas e conexões do Módulo 4 (Contrato v1.1).'));
  o.push(table([1500, 1300, 2300, 4538], ['Conexão', 'Sentido', 'Origem → destino', 'Pacotes e regras'], [
    ['Porta 5400 (servidor)', 'Entrada', 'Módulo 1 → Módulo 4', '99/1, 99/2 e 1/1; uma conexão TCP por MU (até 10).'],
    ['Porta 5400 (servidor)', 'Entrada', 'Módulo 2 → Módulo 4', '101/1, 101/2, 102/10 e 1/1.'],
    ['Porta 5400 (servidor)', 'Entrada', 'Módulo 6 → Módulo 4', '102/1, 102/11 e 1/1; uma conexão por instância, com várias chaves (`idOrigem` = `idChave`).'],
    ['Porta 5300 (cliente)', 'Saída', 'Módulo 4 → Módulo 3', '104/1, 104/2 (a cada 0,5 s) e 1/1; `modulo` “4”, `idOrigem` 1; reconexão a cada 500 ms.'],
    ['Porta 5400 UDP (P3)', 'Entrada', 'Emissores → Módulo 4', 'Contingência: um JSON por datagrama, se o grupo comutar o transporte.'],
  ]));
  o.push(P('As regras do contrato aplicam-se a todas as conexões: TCP com NDJSON (um JSON por linha), conexão persistente, `TCP_NODELAY = true`, reconexão a cada 500 ms e 3 s sem pacotes significa emissor perdido. Os demais módulos usam as portas 5100 (Módulo 1), 5200 (Módulo 2), 5300 (Módulo 3), 5500 (Módulo 5a) e 5600 (Módulo 6).', { before: 120 }));
  return o;
}

module.exports = { capa, historico, resumoGeral, secao1, secao2 };
