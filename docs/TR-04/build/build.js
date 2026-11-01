const fs = require('fs');
const path = require('path');
const L = require('./lib');
const { D, FONT, W } = L;
const { Document, Packer, Paragraph, TextRun, Footer, Header, Table, TableRow, TableCell, WidthType, BorderStyle: BS2, PageNumber, AlignmentType, LevelFormat, Tab, TabStopType, LeaderType, BorderStyle } = D;
const c1 = require('./content1');
const { secao3 } = require('./content2');

const pagesFile = path.join(__dirname, 'pages.json');
const pages = fs.existsSync(pagesFile) ? JSON.parse(fs.readFileSync(pagesFile, 'utf8')) : {};
const numPag = pages.__total || 0;

const toc = [
  [0, 'RESUMO GERAL'],
  [0, '1 – Introdução: visão geral da solução'], [1, '1.1 – Propósito e escopo'], [1, '1.2 – Produto: perspectivas e funções'], [1, '1.3 – Restrições do produto e considerações'],
  [0, '2 – Requisitos'], [1, '2.1 – Cenários de uso'], [1, '2.2 – Requisitos e validação'], [1, '2.3 – Versionamento'], [1, '2.4 – Elementos de projeto'],
  [2, '2.4.1 – Plataforma de software'], [2, '2.4.2 – Máquinas de estados'], [2, '2.4.3 – Interfaces de usuário'], [1, '2.5 – Interfaces de comunicação e infra de TIC'],
  [0, '3 – Modelagem'], [1, '3.1 – Blocos de elementos principais'], [1, '3.2 – Tabela geral de objetos IPSO e recursos de URI'], [1, '3.3 – Fluxo geral de mensagens'],
  [1, '3.4 – Modelagem detalhada dos recursos'],
  [2, '3.4.1 – Recepção e interpretação de pacotes'], [2, '3.4.2 – Cadastro e validação de condições'], [2, '3.4.3 – Avaliação e envio do pacote 104/1'],
  [2, '3.4.4 – Saúde das conexões, falhas e enlace com o Módulo 3'], [2, '3.4.5 – Contadores locais e interface'], [2, '3.4.6 – Relatório periódico ao Módulo 3 (104/2)'],
  [1, '3.5 – Plano de testes'], [1, '3.6 – Matriz de rastreabilidade'], [1, '3.7 – Metodologia, reprodutibilidade e roteiro de execução'],
  [0, 'Apêndice A – Mapeamento para o padrão IEEE 830'], [0, 'Apêndice B – Decisões e itens em aberto'], [0, 'Apêndice C – Definições e referências'],
];
fs.writeFileSync(path.join(__dirname, 'toc.json'), JSON.stringify(toc.map((t) => t[1])));

function tocParas() {
  const out = [new Paragraph({ spacing: { before: 200, after: 160 }, shading: { type: D.ShadingType.CLEAR, fill: '70A0DC', color: 'auto' }, alignment: AlignmentType.CENTER, children: [new TextRun({ text: 'SUMÁRIO', bold: true, size: 36, font: FONT })] })];
  toc.forEach(([lvl, text]) => {
    out.push(new Paragraph({
      tabStops: [{ type: TabStopType.RIGHT, position: W, leader: LeaderType.DOT }],
      indent: { left: lvl * 360 },
      spacing: { after: 30 },
      children: [new TextRun({ text, font: FONT, size: 18, bold: lvl === 0 }), new TextRun({ children: [new Tab(), String(pages[text] ?? '')], font: FONT, size: 18 })],
    }));
  });
  return out;
}


const nb = { style: BS2.NONE, size: 0, color: 'FFFFFF' };
const noB = { top: nb, bottom: nb, left: nb, right: nb };
const hp = (t, o = {}) => new Paragraph({ spacing: { after: 0 }, children: [new TextRun({ text: t, font: FONT, size: 14, color: '7F7F7F', ...o })] });
const pageHeader = new Header({ children: [
  new Table({ width: { size: W, type: WidthType.DXA }, columnWidths: [1000, W - 1000], rows: [new TableRow({ children: [
    new TableCell({ width: { size: 1000, type: WidthType.DXA }, borders: { ...noB, right: { style: BS2.SINGLE, size: 6, color: '7F7F7F' } }, children: [hp('MÓDULO 4'), hp('FILTROS'), hp('TR-04')] }),
    new TableCell({ width: { size: W - 1000, type: WidthType.DXA }, borders: noB, margins: { left: 160 }, children: [hp('TR-04: Reporte técnico do Módulo 4 (Filtros em tempo real) – disciplina de STR', { size: 15 }), hp('Autor: José Lucas Lira Bizil (12411ECP005) – Eng. de Computação – FEELT/UFU'), hp('Orientação: Prof. Alan Petrônio Pinheiro – Versão 1.1 de novembro de 2026')] }),
  ] })] }),
  new Paragraph({ spacing: { after: 120 }, border: { bottom: { style: BS2.SINGLE, size: 12, color: '8C8C8C', space: 1 } }, children: [] }),
] });

const doc = new Document({
  footnotes: { 1: { children: [new Paragraph({ children: [new TextRun({ text: 'https://www.avsystem.com/blog/IPSO-smart-objects/', font: FONT, size: 16 })] })] } },
  creator: 'Módulo 4 – STR/SCTR – UFU', title: 'TR-04 – Módulo 4: Filtragem de parâmetros e eventos em tempo real',
  styles: {
    default: { document: { run: { font: FONT, size: 21 } } },
    paragraphStyles: [
      { id: 'Heading1', name: 'Heading 1', basedOn: 'Normal', next: 'Normal', quickFormat: true, run: { size: 28, bold: true, font: FONT, color: '1F3864' }, paragraph: { spacing: { before: 240, after: 160 }, outlineLevel: 0, border: { bottom: { style: BorderStyle.SINGLE, size: 6, color: '1F3864', space: 2 } } } },
      { id: 'Heading2', name: 'Heading 2', basedOn: 'Normal', next: 'Normal', quickFormat: true, run: { size: 24, bold: true, font: FONT, color: '1F3864' }, paragraph: { spacing: { before: 240, after: 120 }, outlineLevel: 1 } },
      { id: 'Heading3', name: 'Heading 3', basedOn: 'Normal', next: 'Normal', quickFormat: true, run: { size: 22, bold: true, font: FONT, color: '2F5496' }, paragraph: { spacing: { before: 200, after: 100 }, outlineLevel: 2 } },
    ],
  },
  numbering: { config: [{ reference: 'bul', levels: [
    { level: 0, format: LevelFormat.BULLET, text: '•', alignment: AlignmentType.LEFT, style: { paragraph: { indent: { left: 720, hanging: 360 } } } },
    { level: 1, format: LevelFormat.BULLET, text: '–', alignment: AlignmentType.LEFT, style: { paragraph: { indent: { left: 1260, hanging: 360 } } } },
  ] }] },
  sections: [{
    properties: { page: { size: { width: 11906, height: 16838 }, margin: { top: 1134, bottom: 1134, left: 1134, right: 1134 } } },
    headers: { default: pageHeader },
    footers: { default: new Footer({ children: [new Paragraph({
      alignment: AlignmentType.CENTER,
      border: { top: { style: BorderStyle.SINGLE, size: 4, color: '8C8C8C', space: 4 } },
      children: [new TextRun({ text: 'TR-04 – Módulo 4: Filtragem de parâmetros e eventos em tempo real – v1.1   |   Página ', font: FONT, size: 16 }),
        new TextRun({ children: [PageNumber.CURRENT], font: FONT, size: 16 }), new TextRun({ text: ' de ', font: FONT, size: 16 }), new TextRun({ children: [PageNumber.TOTAL_PAGES], font: FONT, size: 16 })],
    })] }) },
    children: [
      ...c1.capa(numPag || '-'), ...c1.historico(), ...tocParas(),
      ...c1.resumoGeral(), ...c1.secao1(), ...c1.secao2(), ...secao3(),
    ],
  }],
});

const out = process.argv[2] || path.join(__dirname, '..', 'TR-04_Modulo4.docx');
Packer.toBuffer(doc).then((b) => { fs.writeFileSync(out, b); console.log('ok', out, b.length); });
