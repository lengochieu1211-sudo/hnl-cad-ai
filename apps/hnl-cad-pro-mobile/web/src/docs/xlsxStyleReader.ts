import JSZip from 'jszip';

export interface ExcelCellStyle {
  bgColor?: string;
  color?: string;
  bold?: boolean;
  italic?: boolean;
  underline?: boolean;
  strike?: boolean;
  fontSize?: number; // in pt
  fontFamily?: string;
  align?: 'left' | 'center' | 'right' | 'justify';
  vAlign?: 'top' | 'middle' | 'bottom';
  wrapText?: boolean;
  borderTop?: string;
  borderRight?: string;
  borderBottom?: string;
  borderLeft?: string;
  numFmt?: string;
}

export interface SheetStyleData {
  /** Keyed by `${row0},${col0}` */
  cells: Record<string, ExcelCellStyle>;
  /** Exact Excel row heights in CSS pixels (0-indexed row) */
  rowHeights: Record<number, number>;
  /** OOXML widths mapped to CSS pixels using a Calibri-like digit metric (0-indexed). */
  colWidths: Record<number, number>;
  /** 0-indexed hidden row indices */
  hiddenRows: number[];
  /** 0-indexed hidden column indices */
  hiddenCols: number[];
  /** Outline grouping levels for rows (0-indexed row -> 1..7) */
  rowOutlineLevels: Record<number, number>;
  /** Outline grouping levels for columns (0-indexed col -> 1..7) */
  colOutlineLevels: Record<number, number>;
  /** Whether group summary row is below detail rows (default true in Excel) */
  outlineSummaryBelow: boolean;
  /** Whether group summary column is to the right of detail columns (default true in Excel) */
  outlineSummaryRight: boolean;
  /** Number of frozen top rows (0 = none) */
  frozenRows: number;
  /** Number of frozen left columns (0 = none) */
  frozenCols: number;
  /** Default row height in CSS px */
  defaultRowHeight?: number;
  defaultColWidth?: number;
  /** Whether gridlines are visible (default true) */
  showGridLines: boolean;
}

export interface WorkbookStyleBundle {
  sheets: Map<string, SheetStyleData>;
  /** Workbook defined names (Named Ranges) keyed by uppercase name -> formula/range expression */
  definedNames: Record<string, string>;
}

// Standard OOXML 64-entry indexed color palette
const INDEXED_COLORS: Record<number, string> = {
  0: '#000000', 1: '#FFFFFF', 2: '#FF0000', 3: '#00FF00', 4: '#0000FF', 5: '#FFFF00', 6: '#FF00FF', 7: '#00FFFF',
  8: '#000000', 9: '#FFFFFF', 10: '#FF0000', 11: '#00FF00', 12: '#0000FF', 13: '#FFFF00', 14: '#FF00FF', 15: '#00FFFF',
  16: '#800000', 17: '#008000', 18: '#000080', 19: '#808000', 20: '#800080', 21: '#008080', 22: '#C0C0C0', 23: '#808080',
  24: '#9999FF', 25: '#993366', 26: '#FFFFCC', 27: '#CCFFFF', 28: '#660066', 29: '#FF8080', 30: '#0066CC', 31: '#CCCCFF',
  32: '#000080', 33: '#FF00FF', 34: '#FFFF00', 35: '#00FFFF', 36: '#800080', 37: '#800000', 38: '#008080', 39: '#0000FF',
  40: '#00CCFF', 41: '#CCFFFF', 42: '#CCFFCC', 43: '#FFFF99', 44: '#99CCFF', 45: '#FF99CC', 46: '#CC99FF', 47: '#FFCC99',
  48: '#3366FF', 49: '#33CCCC', 50: '#99CC00', 51: '#FFCC00', 52: '#FF9900', 53: '#FF6600', 54: '#666699', 55: '#969696',
  56: '#003366', 57: '#339966', 58: '#003300', 59: '#333300', 60: '#993300', 61: '#993366', 62: '#333399', 63: '#333333',
};

// Default Office 2013+ theme colors (fallback when xl/theme/theme1.xml is absent)
const DEFAULT_THEME_COLORS: string[] = [
  '#FFFFFF', // 0: lt1
  '#000000', // 1: dk1
  '#E7E6E6', // 2: lt2
  '#44546A', // 3: dk2
  '#4472C4', // 4: accent1
  '#ED7D31', // 5: accent2
  '#A5A5A5', // 6: accent3
  '#FFC000', // 7: accent4
  '#5B9BD5', // 8: accent5
  '#70AD47', // 9: accent6
  '#0563C1', // 10: hlink
  '#954F72', // 11: folHlink
];

// Built-in Excel numFmtId table
const BUILTIN_NUM_FMTS: Record<number, string> = {
  0: 'General',
  1: '0',
  2: '0.00',
  3: '#,##0',
  4: '#,##0.00',
  9: '0%',
  10: '0.00%',
  11: '0.00E+00',
  14: 'dd/mm/yyyy',
  15: 'd-mmm-yy',
  16: 'd-mmm',
  17: 'mmm-yy',
  20: 'h:mm',
  21: 'h:mm:ss',
  22: 'dd/mm/yyyy h:mm',
  37: '#,##0;(#,##0)',
  38: '#,##0;[Red](#,##0)',
  39: '#,##0.00;(#,##0.00)',
  40: '#,##0.00;[Red](#,##0.00)',
  41: '#,##0',
  42: '$#,##0',
  43: '#,##0.00',
  44: '$#,##0.00',
};

function applyTint(hex: string, tint: number): string {
  if (!tint || Math.abs(tint) < 0.001) return hex;
  const clean = hex.replace('#', '');
  if (clean.length !== 6) return hex;
  let r = parseInt(clean.slice(0, 2), 16) / 255;
  let g = parseInt(clean.slice(2, 4), 16) / 255;
  let b = parseInt(clean.slice(4, 6), 16) / 255;

  const max = Math.max(r, g, b);
  const min = Math.min(r, g, b);
  let h = 0;
  let s = 0;
  let l = (max + min) / 2;

  if (max !== min) {
    const d = max - min;
    s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
    switch (max) {
      case r:
        h = (g - b) / d + (g < b ? 6 : 0);
        break;
      case g:
        h = (b - r) / d + 2;
        break;
      case b:
        h = (r - g) / d + 4;
        break;
    }
    h /= 6;
  }

  if (tint < 0) {
    l = l * (1 + tint);
  } else {
    l = l * (1 - tint) + tint;
  }
  l = Math.max(0, Math.min(1, l));

  const hue2rgb = (p: number, q: number, t: number) => {
    let tt = t;
    if (tt < 0) tt += 1;
    if (tt > 1) tt -= 1;
    if (tt < 1 / 6) return p + (q - p) * 6 * tt;
    if (tt < 1 / 2) return q;
    if (tt < 2 / 3) return p + (q - p) * (2 / 3 - tt) * 6;
    return p;
  };

  if (s === 0) {
    r = g = b = l;
  } else {
    const q = l < 0.5 ? l * (1 + s) : l + s - l * s;
    const p = 2 * l - q;
    r = hue2rgb(p, q, h + 1 / 3);
    g = hue2rgb(p, q, h);
    b = hue2rgb(p, q, h - 1 / 3);
  }

  const toHex = (v: number) => Math.round(v * 255).toString(16).padStart(2, '0');
  return `#${toHex(r)}${toHex(g)}${toHex(b)}`.toUpperCase();
}

function resolveColorNode(el: Element | null | undefined, themeColors: string[]): string | undefined {
  if (!el) return undefined;
  const rgb = el.getAttribute('rgb');
  if (rgb) {
    const clean = rgb.trim();
    const hex6 = clean.length === 8 ? clean.slice(2) : clean.length === 6 ? clean : null;
    if (hex6 && /^[0-9a-fA-F]{6}$/.test(hex6)) {
      const tint = parseFloat(el.getAttribute('tint') || '0');
      return applyTint(`#${hex6.toUpperCase()}`, Number.isFinite(tint) ? tint : 0);
    }
  }
  const themeAttr = el.getAttribute('theme');
  if (themeAttr !== null) {
    const idx = parseInt(themeAttr, 10);
    const base = themeColors[idx] || DEFAULT_THEME_COLORS[idx];
    if (base) {
      const tint = parseFloat(el.getAttribute('tint') || '0');
      return applyTint(base, Number.isFinite(tint) ? tint : 0);
    }
  }
  const indexedAttr = el.getAttribute('indexed');
  if (indexedAttr !== null) {
    const idx = parseInt(indexedAttr, 10);
    if (idx === 64 || idx === 65) return undefined;
    if (INDEXED_COLORS[idx]) return INDEXED_COLORS[idx];
  }
  return undefined;
}

function borderSideToCss(sideEl: Element | null | undefined, themeColors: string[]): string | undefined {
  if (!sideEl) return undefined;
  const st = sideEl.getAttribute('style');
  if (!st || st === 'none') return undefined;
  const colorEl = Array.from(sideEl.children).find((c) => c.localName === 'color');
  const col = resolveColorNode(colorEl, themeColors) || '#334155';
  switch (st) {
    case 'hair':
    case 'thin':
      return `1px solid ${col}`;
    case 'medium':
      return `2px solid ${col}`;
    case 'thick':
      return `3px solid ${col}`;
    case 'dashed':
    case 'mediumDashed':
    case 'dashDot':
    case 'mediumDashDot':
    case 'dashDotDot':
      return `1px dashed ${col}`;
    case 'dotted':
      return `1px dotted ${col}`;
    case 'double':
      return `3px double ${col}`;
    default:
      return `1px solid ${col}`;
  }
}

function parseCellRef(ref: string): { r: number; c: number } | null {
  const m = /^([A-Z]+)(\d+)$/i.exec(ref);
  if (!m) return null;
  const letters = m[1].toUpperCase();
  let col = 0;
  for (let i = 0; i < letters.length; i++) {
    col = col * 26 + (letters.charCodeAt(i) - 64);
  }
  return { r: parseInt(m[2], 10) - 1, c: col - 1 };
}

function childByLocal(el: Element | Document, name: string): Element | undefined {
  return Array.from(el.children || []).find((c) => c.localName === name);
}

function childrenByLocal(el: Element, name: string): Element[] {
  return Array.from(el.children || []).filter((c) => c.localName === name);
}

/**
 * Formats a numeric value using an Excel number format string (numFmt),
 * matching Desktop Excel presentation for thousands separators, decimals,
 * accounting negatives, percentages, scientific notation, and dates/times.
 */
export function formatExcelNumber(val: number, numFmt?: string): string {
  if (!Number.isFinite(val)) return String(val);
  const fmt = (numFmt || '').trim();
  if (!fmt || fmt === 'General' || fmt === '@') {
    if (Number.isInteger(val)) return val.toLocaleString('en-US');
    return Number(val.toFixed(6)).toString();
  }

  const sections = fmt.split(';');
  const isNeg = val < 0;
  const isZero = val === 0;
  const rawSection = isNeg && sections[1] ? sections[1] : isZero && sections[2] ? sections[2] : sections[0];
  const primary = rawSection.replace(/\[[^\]]*\]/g, '').replace(/"[^"]*"/g, '').replace(/_./g, '').trim();

  // Zero display as "-" in accounting formats like `_(* "-"??_)`
  if (isZero && sections[2] && rawSection.includes('-')) {
    return '-';
  }

  // Date / Time format detection
  if (/[ymd]/i.test(primary) && !/#|0/.test(primary.replace(/[hms]/gi, ''))) {
    const utcMs = Math.round((val - 25569) * 86400 * 1000);
    const d = new Date(utcMs);
    if (!Number.isNaN(d.getTime())) {
      const dd = String(d.getUTCDate()).padStart(2, '0');
      const mm = String(d.getUTCMonth() + 1).padStart(2, '0');
      const yyyy = d.getUTCFullYear();
      if (/h/i.test(primary)) {
        const hh = String(d.getUTCHours()).padStart(2, '0');
        const mi = String(d.getUTCMinutes()).padStart(2, '0');
        return `${dd}/${mm}/${yyyy} ${hh}:${mi}`;
      }
      return `${dd}/${mm}/${yyyy}`;
    }
  }

  // Time-only format (h:mm or h:mm:ss)
  if (/h.*m/i.test(primary) && !/[yd]/i.test(primary)) {
    const totalSec = Math.round(((val % 1) + 1) % 1 * 86400);
    const hh = String(Math.floor(totalSec / 3600)).padStart(2, '0');
    const mi = String(Math.floor((totalSec % 3600) / 60)).padStart(2, '0');
    const ss = String(totalSec % 60).padStart(2, '0');
    return /s/i.test(primary) ? `${hh}:${mi}:${ss}` : `${hh}:${mi}`;
  }

  // Percentage format
  if (primary.includes('%')) {
    const decMatch = /\.([0#]+)/.exec(primary);
    const decimals = decMatch ? decMatch[1].length : 0;
    return `${(val * 100).toFixed(decimals)}%`;
  }

  // Scientific notation
  if (/E[+-]/i.test(primary)) {
    const decMatch = /\.([0#]+)/.exec(primary);
    const decimals = decMatch ? decMatch[1].length : 2;
    return val.toExponential(decimals).toUpperCase();
  }

  const useParens = isNeg && rawSection.includes('(') && rawSection.includes(')');
  const absVal = useParens ? Math.abs(val) : val;

  // Numeric with optional decimal places and thousands separator
  const hasComma = primary.includes(',');
  const decMatch = /\.([0#]+)/.exec(primary);
  const decimals = decMatch ? decMatch[1].length : 0;

  let formatted: string;
  if (hasComma) {
    formatted = absVal.toLocaleString('en-US', {
      minimumFractionDigits: decimals,
      maximumFractionDigits: decimals,
    });
  } else if (decMatch) {
    formatted = absVal.toFixed(decimals);
  } else {
    formatted = Number.isInteger(absVal) ? String(absVal) : Number(absVal.toFixed(6)).toString();
  }

  // Preserve currency symbol if present
  if (rawSection.includes('₫') || rawSection.includes('VND')) formatted = `${formatted} ₫`;
  else if (rawSection.includes('$')) formatted = `$${formatted}`;
  else if (rawSection.includes('€')) formatted = `€${formatted}`;

  return useParens ? `(${formatted})` : formatted;
}

function excelStoredWidthToPx(width: number): number | undefined {
  const mdw = 7; // Calibri-like max digit width at the workbook's default text size.
  if (!Number.isFinite(width) || width <= 0 || width > 255) return undefined;
  return Math.max(1, Math.floor((256 * width + Math.floor(128 / mdw)) / 256 * mdw));
}

/**
 * Extracts full desktop-grade OOXML styling AND structural metadata:
 * colors, themes+tints, fonts, borders, alignments, number formats,
 * column widths, row heights, hidden rows/cols, outline grouping levels,
 * freeze panes (<pane state="frozen"/>), and workbook Defined Names.
 */
export async function extractXlsxStyles(ab: ArrayBuffer): Promise<WorkbookStyleBundle> {
  const sheets = new Map<string, SheetStyleData>();
  const definedNames: Record<string, string> = {};
  try {
    const zip = await JSZip.loadAsync(ab);
    const parser = new DOMParser();

    // 1. Parse theme colors (xl/theme/theme1.xml)
    const themeColors = [...DEFAULT_THEME_COLORS];
    const themeFile = zip.files['xl/theme/theme1.xml'];
    if (themeFile) {
      const themeXml = parser.parseFromString(await themeFile.async('text'), 'application/xml');
      const clrScheme = Array.from(themeXml.getElementsByTagName('*')).find((e) => e.localName === 'clrScheme');
      if (clrScheme) {
        const slotOrder = ['lt1', 'dk1', 'lt2', 'dk2', 'accent1', 'accent2', 'accent3', 'accent4', 'accent5', 'accent6', 'hlink', 'folHlink'];
        slotOrder.forEach((slotName, idx) => {
          const slotEl = childByLocal(clrScheme, slotName);
          if (!slotEl) return;
          const srgb = childByLocal(slotEl, 'srgbClr');
          const sys = childByLocal(slotEl, 'sysClr');
          const hex = srgb?.getAttribute('val') || sys?.getAttribute('lastClr');
          if (hex && /^[0-9a-fA-F]{6}$/.test(hex)) {
            themeColors[idx] = `#${hex.toUpperCase()}`;
          }
        });
      }
    }

    // 2. Parse xl/styles.xml
    const xfStyles: ExcelCellStyle[] = [];
    const stylesFile = zip.files['xl/styles.xml'];
    if (stylesFile) {
      const sXml = parser.parseFromString(await stylesFile.async('text'), 'application/xml');
      const root = sXml.documentElement;

      const numFmtMap: Record<number, string> = { ...BUILTIN_NUM_FMTS };
      const numFmtsEl = childByLocal(root, 'numFmts');
      if (numFmtsEl) {
        for (const nf of childrenByLocal(numFmtsEl, 'numFmt')) {
          const id = parseInt(nf.getAttribute('numFmtId') || '-1', 10);
          const code = nf.getAttribute('formatCode') || '';
          if (id >= 0 && code) numFmtMap[id] = code;
        }
      }

      const fonts: Partial<ExcelCellStyle>[] = [];
      const fontsEl = childByLocal(root, 'fonts');
      if (fontsEl) {
        for (const f of childrenByLocal(fontsEl, 'font')) {
          const st: Partial<ExcelCellStyle> = {};
          const b = childByLocal(f, 'b');
          if (b && b.getAttribute('val') !== '0' && b.getAttribute('val') !== 'false') st.bold = true;
          const i = childByLocal(f, 'i');
          if (i && i.getAttribute('val') !== '0' && i.getAttribute('val') !== 'false') st.italic = true;
          const u = childByLocal(f, 'u');
          if (u && u.getAttribute('val') !== 'none') st.underline = true;
          const strike = childByLocal(f, 'strike');
          if (strike && strike.getAttribute('val') !== '0') st.strike = true;
          const sz = childByLocal(f, 'sz');
          if (sz) {
            const pt = parseFloat(sz.getAttribute('val') || '');
            if (Number.isFinite(pt) && pt > 0) st.fontSize = pt;
          }
          const nameEl = childByLocal(f, 'name');
          if (nameEl) {
            const fam = nameEl.getAttribute('val');
            if (fam) st.fontFamily = fam;
          }
          const colEl = childByLocal(f, 'color');
          const resolved = resolveColorNode(colEl, themeColors);
          if (resolved) st.color = resolved;
          fonts.push(st);
        }
      }

      const fills: (string | undefined)[] = [];
      const fillsEl = childByLocal(root, 'fills');
      if (fillsEl) {
        for (const fl of childrenByLocal(fillsEl, 'fill')) {
          const pf = childByLocal(fl, 'patternFill');
          if (!pf) {
            fills.push(undefined);
            continue;
          }
          const pt = pf.getAttribute('patternType') || 'none';
          if (pt === 'none' || pt === 'gray125') {
            fills.push(undefined);
            continue;
          }
          const fg = childByLocal(pf, 'fgColor');
          const bg = childByLocal(pf, 'bgColor');
          const resolved = resolveColorNode(fg, themeColors) || resolveColorNode(bg, themeColors);
          fills.push(resolved);
        }
      }

      const borders: Partial<ExcelCellStyle>[] = [];
      const bordersEl = childByLocal(root, 'borders');
      if (bordersEl) {
        for (const bd of childrenByLocal(bordersEl, 'border')) {
          borders.push({
            borderLeft: borderSideToCss(childByLocal(bd, 'left'), themeColors),
            borderRight: borderSideToCss(childByLocal(bd, 'right'), themeColors),
            borderTop: borderSideToCss(childByLocal(bd, 'top'), themeColors),
            borderBottom: borderSideToCss(childByLocal(bd, 'bottom'), themeColors),
          });
        }
      }

      const cellXfsEl = childByLocal(root, 'cellXfs');
      if (cellXfsEl) {
        for (const xf of childrenByLocal(cellXfsEl, 'xf')) {
          const st: ExcelCellStyle = {};
          const fontId = parseInt(xf.getAttribute('fontId') || '-1', 10);
          if (fontId >= 0 && fonts[fontId]) Object.assign(st, fonts[fontId]);

          const fillId = parseInt(xf.getAttribute('fillId') || '-1', 10);
          if (fillId >= 0 && fills[fillId]) st.bgColor = fills[fillId];

          const borderId = parseInt(xf.getAttribute('borderId') || '-1', 10);
          if (borderId >= 0 && borders[borderId]) Object.assign(st, borders[borderId]);

          const numFmtId = parseInt(xf.getAttribute('numFmtId') || '-1', 10);
          if (numFmtId > 0 && numFmtMap[numFmtId]) st.numFmt = numFmtMap[numFmtId];

          const alignEl = childByLocal(xf, 'alignment');
          if (alignEl) {
            const h = alignEl.getAttribute('horizontal');
            if (h === 'center' || h === 'centerContinuous') st.align = 'center';
            else if (h === 'right') st.align = 'right';
            else if (h === 'left') st.align = 'left';
            else if (h === 'justify') st.align = 'justify';

            const v = alignEl.getAttribute('vertical');
            if (v === 'top') st.vAlign = 'top';
            else if (v === 'center') st.vAlign = 'middle';
            else if (v === 'bottom') st.vAlign = 'bottom';

            const wrap = alignEl.getAttribute('wrapText');
            if (wrap === '1' || wrap === 'true') st.wrapText = true;
          }
          xfStyles.push(st);
        }
      }
    }

    // 3. Map workbook sheet names -> worksheet XML paths & parse Defined Names
    const sheetEntries: { name: string; target: string }[] = [];
    const wbFile = zip.files['xl/workbook.xml'];
    const relsFile = zip.files['xl/_rels/workbook.xml.rels'];
    const relMap = new Map<string, string>();

    if (relsFile) {
      const rXml = parser.parseFromString(await relsFile.async('text'), 'application/xml');
      for (const rel of Array.from(rXml.getElementsByTagName('*'))) {
        if (rel.localName !== 'Relationship') continue;
        const id = rel.getAttribute('Id') || '';
        const target = rel.getAttribute('Target') || '';
        if (id && target) {
          const norm = target.startsWith('/') ? target.slice(1) : target.startsWith('xl/') ? target : `xl/${target.replace(/^\.\//, '')}`;
          relMap.set(id, norm);
        }
      }
    }

    if (wbFile) {
      const wbXml = parser.parseFromString(await wbFile.async('text'), 'application/xml');
      for (const node of Array.from(wbXml.getElementsByTagName('*'))) {
        if (node.localName === 'sheet') {
          const name = node.getAttribute('name') || '';
          const rId = node.getAttribute('r:id') || node.getAttributeNS('http://schemas.openxmlformats.org/officeDocument/2006/relationships', 'id') || '';
          const target = relMap.get(rId);
          if (name && target && zip.files[target]) {
            sheetEntries.push({ name, target });
          }
        } else if (node.localName === 'definedName') {
          const dnName = (node.getAttribute('name') || '').trim();
          const expr = (node.textContent || '').trim();
          if (dnName && expr && !dnName.startsWith('_xlnm.')) {
            definedNames[dnName.toUpperCase()] = expr;
          }
        }
      }
    }

    // 4. Parse each worksheet XML for styles, hidden rows/cols, outline levels, freeze panes & gridlines
    for (const entry of sheetEntries) {
      const wsXml = parser.parseFromString(await zip.files[entry.target].async('text'), 'application/xml');
      const wsRoot = wsXml.documentElement;
      const cells: Record<string, ExcelCellStyle> = {};
      const rowHeights: Record<number, number> = {};
      const colWidths: Record<number, number> = {};
      const hiddenRowsSet = new Set<number>();
      const hiddenColsSet = new Set<number>();
      const rowOutlineLevels: Record<number, number> = {};
      const colOutlineLevels: Record<number, number> = {};
      let showGridLines = true;
      let defaultRowHeight: number | undefined;
      let defaultColWidth: number | undefined;
      let outlineSummaryBelow = true;
      let outlineSummaryRight = true;
      let frozenRows = 0;
      let frozenCols = 0;

      // Sheet properties: outline summary direction
      const sheetPr = childByLocal(wsRoot, 'sheetPr');
      if (sheetPr) {
        const outlinePr = childByLocal(sheetPr, 'outlinePr');
        if (outlinePr) {
          if (outlinePr.getAttribute('summaryBelow') === '0' || outlinePr.getAttribute('summaryBelow') === 'false') {
            outlineSummaryBelow = false;
          }
          if (outlinePr.getAttribute('summaryRight') === '0' || outlinePr.getAttribute('summaryRight') === 'false') {
            outlineSummaryRight = false;
          }
        }
      }

      // Sheet views: gridlines + Freeze Panes (<pane xSplit="..." ySplit="..." state="frozen|frozenSplit"/>)
      const sheetViews = childByLocal(wsRoot, 'sheetViews');
      if (sheetViews) {
        const sv = childByLocal(sheetViews, 'sheetView');
        if (sv) {
          if (sv.getAttribute('showGridLines') === '0' || sv.getAttribute('showGridLines') === 'false') {
            showGridLines = false;
          }
          const pane = childByLocal(sv, 'pane');
          if (pane) {
            const pState = (pane.getAttribute('state') || '').toLowerCase();
            if (pState === 'frozen' || pState === 'frozensplit') {
              const xSplit = parseInt(pane.getAttribute('xSplit') || '0', 10);
              const ySplit = parseInt(pane.getAttribute('ySplit') || '0', 10);
              if (Number.isFinite(xSplit) && xSplit > 0) frozenCols = Math.min(20, xSplit);
              if (Number.isFinite(ySplit) && ySplit > 0) frozenRows = Math.min(30, ySplit);
            }
          }
        }
      }

      const sheetFormatPr = childByLocal(wsRoot, 'sheetFormatPr');
      if (sheetFormatPr) {
        const drh = parseFloat(sheetFormatPr.getAttribute('defaultRowHeight') || '');
        if (Number.isFinite(drh) && drh > 0) defaultRowHeight = Math.round(drh * 1.333);
        defaultColWidth = excelStoredWidthToPx(parseFloat(sheetFormatPr.getAttribute('defaultColWidth') || ''));
      }

      const colsEl = childByLocal(wsRoot, 'cols');
      if (colsEl) {
        for (const col of childrenByLocal(colsEl, 'col')) {
          const min = Math.max(1, parseInt(col.getAttribute('min') || '1', 10));
          const max = Math.min(16_384, parseInt(col.getAttribute('max') || String(min), 10));
          const w = parseFloat(col.getAttribute('width') || '');
          const hidden = w === 0 || col.getAttribute('hidden') === '1' || col.getAttribute('hidden') === 'true';
          const outlineLvl = parseInt(col.getAttribute('outlineLevel') || '0', 10);

          const px = excelStoredWidthToPx(w);
          for (let c = min - 1; c < max; c++) {
            if (px !== undefined) colWidths[c] = px;
            if (hidden) hiddenColsSet.add(c);
            if (Number.isFinite(outlineLvl) && outlineLvl > 0) colOutlineLevels[c] = Math.min(7, outlineLvl);
          }
        }
      }

      const sheetData = childByLocal(wsRoot, 'sheetData');
      if (sheetData) {
        for (const rowEl of childrenByLocal(sheetData, 'row')) {
          const rAttr = parseInt(rowEl.getAttribute('r') || '0', 10);
          const r0 = rAttr > 0 ? rAttr - 1 : -1;
          if (r0 < 0 || r0 > 2500) continue;

          const ht = parseFloat(rowEl.getAttribute('ht') || '');
          if (Number.isFinite(ht) && ht > 0) {
            rowHeights[r0] = Math.max(18, Math.min(260, Math.round(ht * 1.333)));
          }
          if (rowEl.getAttribute('hidden') === '1' || rowEl.getAttribute('hidden') === 'true') {
            hiddenRowsSet.add(r0);
          }
          const rOutline = parseInt(rowEl.getAttribute('outlineLevel') || '0', 10);
          if (Number.isFinite(rOutline) && rOutline > 0) {
            rowOutlineLevels[r0] = Math.min(7, rOutline);
          }

          for (const cEl of childrenByLocal(rowEl, 'c')) {
            const sIdx = parseInt(cEl.getAttribute('s') || '-1', 10);
            if (sIdx < 0 || !xfStyles[sIdx]) continue;
            const ref = cEl.getAttribute('r') || '';
            const pos = parseCellRef(ref);
            if (!pos || pos.r > 2500 || pos.c > 120) continue;
            cells[`${pos.r},${pos.c}`] = { ...xfStyles[sIdx] };
          }
        }
      }

      sheets.set(entry.name, {
        cells,
        rowHeights,
        colWidths,
        hiddenRows: Array.from(hiddenRowsSet).sort((a, b) => a - b),
        hiddenCols: Array.from(hiddenColsSet).sort((a, b) => a - b),
        rowOutlineLevels,
        colOutlineLevels,
        outlineSummaryBelow,
        outlineSummaryRight,
        frozenRows,
        frozenCols,
        defaultRowHeight,
        defaultColWidth,
        showGridLines,
      });
    }
  } catch (err) {
    console.warn('extractXlsxStyles skipped:', err);
  }
  return { sheets, definedNames };
}
