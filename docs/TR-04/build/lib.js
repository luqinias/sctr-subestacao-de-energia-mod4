const fs = require('fs');
const path = require('path');
const D = require('/opt/npm-tools/node_modules/docx');
const {
  Paragraph, TextRun, Table, TableRow, TableCell, WidthType, ShadingType, BorderStyle, ImageRun,
  AlignmentType, HeadingLevel, PageBreak, Tab, TabStopType, LeaderType, VerticalAlign,
} = D;

const FONT = 'Arial';
const W = 9638; // largura útil (A4, margens 2 cm) em DXA
const PNG = path.join(__dirname, '..', 'figuras', 'png');

function runs(text, o = {}) {
  // **negrito** e `código` inline
  const out = [];
  const re = /(\*\*[^*]+\*\*|`[^`]+`)/g;
  let last = 0, m;
  while ((m = re.exec(text)) !== null) {
    if (m.index > last) out.push(new TextRun({ text: text.slice(last, m.index), font: FONT, ...o }));
    const tok = m[0];
    if (tok.startsWith('**')) out.push(new TextRun({ text: tok.slice(2, -2), bold: true, font: FONT, ...o }));
    else out.push(new TextRun({ text: tok.slice(1, -1), font: 'Consolas', ...o, size: (o.size || 21) - 1 }));
    last = m.index + tok.length;
  }
  if (last < text.length) out.push(new TextRun({ text: text.slice(last), font: FONT, ...o }));
  return out;
}

const P = (text, o = {}) => new Paragraph({
  children: runs(text, { size: o.size || 21, italics: o.italics, color: o.color }),
  alignment: o.align || AlignmentType.JUSTIFIED,
  spacing: { after: o.after ?? 120, before: o.before ?? 0, line: 276 },
  indent: o.indent,
  keepNext: o.keepNext,
});

const H = (level, text) => new Paragraph({
  heading: [null, HeadingLevel.HEADING_1, HeadingLevel.HEADING_2, HeadingLevel.HEADING_3][level],
  children: [new TextRun({ text, font: FONT })],
  keepNext: true,
  pageBreakBefore: false,
});
const H1b = (text) => new Paragraph({ heading: HeadingLevel.HEADING_1, pageBreakBefore: true, keepNext: true, children: [new TextRun({ text, font: FONT })] });

const bullet = (text, lvl = 0) => new Paragraph({
  numbering: { reference: 'bul', level: lvl },
  children: runs(text, { size: 21 }),
  spacing: { after: 60, line: 276 },
});
const letter = (txt, n) => new Paragraph({
  children: runs(`${n}) ${txt}`, { size: 21 }),
  indent: { left: 567, hanging: 340 },
  spacing: { after: 80, line: 276 },
  alignment: AlignmentType.JUSTIFIED,
});

const border = { style: BorderStyle.SINGLE, size: 4, color: '8C8C8C' };
const borders = { top: border, bottom: border, left: border, right: border };

function cell(content, w, o = {}) {
  const paras = (Array.isArray(content) ? content : [content]).map((c) => {
    if (c instanceof Paragraph) return c;
    const t = String(c);
    return new Paragraph({
      children: runs(t, { size: o.size || 18, bold: o.bold }),
      spacing: { after: 40, line: 252 },
      alignment: o.align || AlignmentType.LEFT,
    });
  });
  return new TableCell({
    width: { size: w, type: WidthType.DXA },
    borders,
    shading: o.fill ? { type: ShadingType.CLEAR, fill: o.fill, color: 'auto' } : undefined,
    margins: { top: 50, bottom: 50, left: 90, right: 90 },
    columnSpan: o.span,
    verticalAlign: o.valign || VerticalAlign.TOP,
    children: paras,
  });
}

function table(widths, header, rows, o = {}) {
  const sum = widths.reduce((a, b) => a + b, 0);
  const trs = [];
  if (header) {
    trs.push(new TableRow({
      tableHeader: true, cantSplit: true,
      children: header.map((h, i) => cell(h, widths[i], { fill: o.headFill || 'DAE3F3', bold: true, size: o.size || 18 })),
    }));
  }
  rows.forEach((r, ri) => {
    trs.push(new TableRow({
      cantSplit: o.cantSplit ?? false,
      children: r.map((c, i) => {
        let opts = { size: o.size || 18 };
        if (o.firstBold && i === 0) opts.bold = true;
        if (o.fills && o.fills[ri]) opts.fill = o.fills[ri];
        return cell(c, widths[i], opts);
      }),
    }));
  });
  return new Table({ width: { size: sum, type: WidthType.DXA }, columnWidths: widths, rows: trs });
}

function capRuns(text) {
  const m = text.match(/^((?:Figura|Tabela)[^:–]*?[:–])\s*(.*)$/);
  if (!m) return runs(text, { size: 18, italics: true });
  return [new TextRun({ text: m[1] + ' ', font: FONT, size: 18, bold: true }), ...runs(m[2], { size: 18, italics: true })];
}
// legenda de figura: barra cinza, como no modelo do professor
const cap = (text) => new Paragraph({
  children: capRuns(text),
  alignment: AlignmentType.LEFT, spacing: { before: 0, after: 200 },
  shading: { type: ShadingType.CLEAR, fill: 'D9D9D9', color: 'auto' },
  border: { bottom: { style: BorderStyle.SINGLE, size: 12, color: '8C8C8C', space: 2 } },
  indent: { left: 100, right: 100 },
});
const tcap = (text) => new Paragraph({
  children: capRuns(text),
  alignment: AlignmentType.LEFT, spacing: { before: 120, after: 80 }, keepNext: true,
});

function pngSize(file) {
  const b = fs.readFileSync(file);
  return { w: b.readUInt32BE(16), h: b.readUInt32BE(20) };
}
function fig(name, caption, o = {}) {
  const f = path.join(PNG, name + '.png');
  const { w, h } = pngSize(f);
  const maxW = (o.maxWcm || 17) / 2.54 * 96;
  const maxH = (o.maxHcm || 20.5) / 2.54 * 96;
  const s = Math.min(maxW / w, maxH / h);
  return [
    new Paragraph({
      alignment: AlignmentType.CENTER, spacing: { before: 120, after: 40 }, keepNext: true,
      border: { top: { style: BorderStyle.SINGLE, size: 12, color: '8C8C8C', space: 6 } },
      children: [new ImageRun({ type: 'png', data: fs.readFileSync(f), transformation: { width: Math.round(w * s), height: Math.round(h * s) },
        altText: { title: caption, description: caption, name } })],
    }),
    cap(caption),
  ];
}

const pb = () => new Paragraph({ children: [new PageBreak()] });
const spacer = (n = 120) => new Paragraph({ spacing: { after: n }, children: [] });

module.exports = { D, FONT, W, P, H, H1b, bullet, letter, cell, table, cap, tcap, fig, pb, spacer, runs, borders };
