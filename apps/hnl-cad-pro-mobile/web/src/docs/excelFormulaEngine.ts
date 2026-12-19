import { ExcelCellStyle, formatExcelNumber } from './xlsxStyleReader';

export interface FormulaSheetInput {
  name: string;
  rawRows: string[][];
  cellStyles?: Record<string, ExcelCellStyle>;
  /** Original pre-computed values from Excel file (fallback for exotic UDF/VBA formulas when untouched) */
  cachedValues?: Record<string, string>;
  /** Cells edited by user in current session (always force live evaluation) */
  editedCells?: Set<string>;
  /** Currently hidden 0-indexed rows (used by SUBTOTAL 101..111 & AGGREGATE) */
  hiddenRows?: Set<number>;
}

interface WrappedArg {
  value: unknown;
  isArray?: boolean;
  isRangeRef?: boolean;
  isCellRef?: boolean;
  omitted?: boolean;
  ref?: {
    sheet?: string;
    row?: number;
    col?: number;
    from?: { row: number; col: number };
    to?: { row: number; col: number };
  };
}

const ERROR_STR_RE = /^#(DIV\/0!|N\/A|NAME\?|NULL!|NUM!|REF!|VALUE!|CALC!|SPILL!|ERR!|ERR)$/i;

function isFormulaErr(v: unknown): boolean {
  if (v === null || v === undefined) return false;
  if (typeof v === 'object' && ('_error' in v || 'error' in v)) return true;
  if (typeof v === 'string' && ERROR_STR_RE.test(v.trim())) return true;
  return false;
}

function unwrapVal(arg: unknown): unknown {
  if (arg && typeof arg === 'object' && 'value' in arg) {
    return (arg as WrappedArg).value;
  }
  return arg;
}

function toScalar(arg: unknown): unknown {
  let v = unwrapVal(arg);
  while (Array.isArray(v)) v = v[0];
  return v;
}

function toNum(v: unknown, fallback = 0): number {
  const s = toScalar(v);
  if (typeof s === 'number') return Number.isFinite(s) ? s : fallback;
  if (typeof s === 'boolean') return s ? 1 : 0;
  if (typeof s === 'string') {
    const t = s.trim().replace(/,/g, '');
    if (t === '') return fallback;
    const n = Number(t);
    return Number.isFinite(n) ? n : fallback;
  }
  return fallback;
}

function toStrictNum(v: unknown): number | null {
  const s = toScalar(v);
  if (typeof s === 'number' && Number.isFinite(s)) return s;
  if (typeof s === 'string') {
    const t = s.trim();
    if (t === '') return null;
    const n = Number(t);
    if (Number.isFinite(n)) return n;
  }
  return null;
}

function toBool(v: unknown, fallback = false): boolean {
  const s = toScalar(v);
  if (typeof s === 'boolean') return s;
  if (typeof s === 'number') return s !== 0;
  if (typeof s === 'string') {
    const u = s.trim().toUpperCase();
    if (u === 'TRUE' || u === '1') return true;
    if (u === 'FALSE' || u === '0' || u === '') return false;
  }
  return fallback;
}

function toStr(v: unknown): string {
  const s = toScalar(v);
  if (s === null || s === undefined) return '';
  if (typeof s === 'boolean') return s ? 'TRUE' : 'FALSE';
  return String(s);
}

function flattenArgs(args: unknown[]): unknown[] {
  const out: unknown[] = [];
  const push = (v: unknown) => {
    if (Array.isArray(v)) {
      for (const item of v) push(item);
    } else {
      out.push(v);
    }
  };
  for (const a of args) {
    if (a && typeof a === 'object' && (a as WrappedArg).omitted) continue;
    push(unwrapVal(a));
  }
  return out;
}

function collectNumbers(args: unknown[], includeTextBool = false): number[] {
  const out: number[] = [];
  const visit = (v: unknown, fromArray: boolean) => {
    if (Array.isArray(v)) {
      for (const x of v) visit(x, true);
      return;
    }
    if (v === null || v === undefined || v === '') return;
    if (typeof v === 'number' && Number.isFinite(v)) {
      out.push(v);
    } else if (typeof v === 'boolean') {
      if (includeTextBool || !fromArray) out.push(v ? 1 : 0);
    } else if (typeof v === 'string') {
      if (!fromArray) {
        const n = Number(v.trim());
        if (v.trim() !== '' && Number.isFinite(n)) out.push(n);
      } else if (includeTextBool) {
        out.push(0);
      }
    }
  };
  for (const a of args) {
    if (a && typeof a === 'object' && (a as WrappedArg).omitted) continue;
    const raw = unwrapVal(a);
    visit(raw, Array.isArray(raw));
  }
  return out;
}

function to2D(arg: unknown): unknown[][] {
  const v = unwrapVal(arg);
  if (Array.isArray(v)) {
    if (v.length === 0) return [[]];
    if (Array.isArray(v[0])) return v as unknown[][];
    return [v];
  }
  return [[v]];
}

function wildcardToRegex(pattern: string): RegExp {
  let out = '^';
  for (let i = 0; i < pattern.length; i++) {
    const ch = pattern[i];
    if (ch === '~' && i + 1 < pattern.length) {
      const next = pattern[++i];
      out += next.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
    } else if (ch === '*') {
      out += '.*';
    } else if (ch === '?') {
      out += '.';
    } else {
      out += ch.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
    }
  }
  out += '$';
  return new RegExp(out, 'i');
}

function matchesCriteria(cellVal: unknown, criteriaRaw: unknown): boolean {
  const crit = toScalar(criteriaRaw);
  if (crit === null || crit === undefined || crit === '') {
    return cellVal === null || cellVal === undefined || cellVal === '';
  }

  if (typeof crit === 'number') {
    const cn = toStrictNum(cellVal);
    return cn !== null && Math.abs(cn - crit) < 1e-10;
  }
  if (typeof crit === 'boolean') {
    return toBool(cellVal) === crit && typeof cellVal === 'boolean';
  }

  const cs = String(crit);
  const opMatch = /^(>=|<=|<>|=|>|<)(.*)$/.exec(cs);
  if (opMatch) {
    const op = opMatch[1];
    const rhsStr = opMatch[2];
    const rhsNum = rhsStr.trim() !== '' && Number.isFinite(Number(rhsStr)) ? Number(rhsStr) : null;
    const lhsNum = toStrictNum(cellVal);

    if (op === '=') {
      if (rhsStr === '') return cellVal === '' || cellVal === null || cellVal === undefined;
      if (rhsNum !== null && lhsNum !== null) return Math.abs(lhsNum - rhsNum) < 1e-10;
      return String(cellVal ?? '').toLowerCase() === rhsStr.toLowerCase();
    }
    if (op === '<>') {
      if (rhsStr === '') return cellVal !== '' && cellVal !== null && cellVal !== undefined;
      if (rhsNum !== null && lhsNum !== null) return Math.abs(lhsNum - rhsNum) >= 1e-10;
      return String(cellVal ?? '').toLowerCase() !== rhsStr.toLowerCase();
    }
    if (rhsNum !== null && lhsNum !== null) {
      if (op === '>') return lhsNum > rhsNum;
      if (op === '>=') return lhsNum >= rhsNum;
      if (op === '<') return lhsNum < rhsNum;
      if (op === '<=') return lhsNum <= rhsNum;
    }
    const lhsStr = String(cellVal ?? '').toLowerCase();
    const rLow = rhsStr.toLowerCase();
    if (op === '>') return lhsStr > rLow;
    if (op === '>=') return lhsStr >= rLow;
    if (op === '<') return lhsStr < rLow;
    if (op === '<=') return lhsStr <= rLow;
    return false;
  }

  // Exact numeric match if criteria is numeric string
  if (cs.trim() !== '' && Number.isFinite(Number(cs))) {
    const cn = toStrictNum(cellVal);
    if (cn !== null) return Math.abs(cn - Number(cs)) < 1e-10;
  }

  // Wildcard / case-insensitive string match
  const sVal = String(cellVal ?? '');
  if (cs.includes('*') || cs.includes('?') || cs.includes('~')) {
    return wildcardToRegex(cs).test(sVal);
  }
  return sVal.toLowerCase() === cs.toLowerCase();
}

function calcMean(nums: number[]): number {
  return nums.reduce((a, b) => a + b, 0) / nums.length;
}

function calcVar(nums: number[], isPopulation: boolean): number {
  if (nums.length === 0 || (!isPopulation && nums.length < 2)) return NaN;
  const mean = calcMean(nums);
  const ss = nums.reduce((acc, v) => acc + (v - mean) * (v - mean), 0);
  return ss / (isPopulation ? nums.length : nums.length - 1);
}

function calcMedian(nums: number[]): number {
  if (nums.length === 0) return NaN;
  const s = [...nums].sort((a, b) => a - b);
  const m = Math.floor(s.length / 2);
  return s.length % 2 === 0 ? (s[m - 1] + s[m]) / 2 : s[m];
}

function calcPercentile(nums: number[], k: number, exclusive = false): number {
  if (nums.length === 0 || k < 0 || k > 1) return NaN;
  const s = [...nums].sort((a, b) => a - b);
  if (exclusive) {
    const pos = k * (s.length + 1) - 1;
    if (pos < 0 || pos > s.length - 1) return NaN;
    const lo = Math.floor(pos);
    const hi = Math.ceil(pos);
    return s[lo] + (s[hi] - s[lo]) * (pos - lo);
  }
  const pos = k * (s.length - 1);
  const lo = Math.floor(pos);
  const hi = Math.ceil(pos);
  return s[lo] + (s[hi] - s[lo]) * (pos - lo);
}

function excelColToIndex(letters: string): number {
  const u = letters.toUpperCase();
  let col = 0;
  for (let i = 0; i < u.length; i++) col = col * 26 + (u.charCodeAt(i) - 64);
  return col; // 1-based
}

function colIndexToLetters(idx1: number): string {
  let n = idx1;
  let out = '';
  while (n > 0) {
    const rem = (n - 1) % 26;
    out = String.fromCharCode(65 + rem) + out;
    n = Math.floor((n - 1) / 26);
  }
  return out;
}

/**
 * Normalizes modern Excel OOXML formula syntax so fast-formula-parser handles it seamlessly:
 * - Strips _xlfn., _xlws., _xlpm. prefixes (e.g. _xlfn.XLOOKUP -> XLOOKUP, _xlfn.IFS -> IFS)
 * - Strips implicit intersection operator '@'
 * - Strips array formula outer braces '{=...}'
 */
export function normalizeExcelFormula(rawExpr: string): string {
  let expr = rawExpr.trim();
  if (expr.startsWith('{') && expr.endsWith('}')) {
    expr = expr.slice(1, -1).trim();
  }
  if (expr.startsWith('=')) expr = expr.slice(1).trim();

  // Strip Excel XML function prefixes outside string literals
  let out = '';
  let inStr = false;
  let i = 0;
  while (i < expr.length) {
    const ch = expr[i];
    if (ch === '"') {
      inStr = !inStr;
      out += ch;
      i++;
      continue;
    }
    if (!inStr) {
      if (
        expr.startsWith('_xlfn._xlws.', i)
      ) {
        i += 12;
        continue;
      }
      if (
        expr.startsWith('_xlfn.', i) ||
        expr.startsWith('_xlws.', i) ||
        expr.startsWith('_xlpm.', i)
      ) {
        i += 6;
        continue;
      }
      // Strip implicit intersection '@' before cell/function identifiers
      if (ch === '@' && (i === 0 || /[(=,+\-*/^&<>;\s]/.test(expr[i - 1]))) {
        i++;
        continue;
      }
    }
    out += ch;
    i++;
  }
  return out;
}

function formatFormulaOutput(val: unknown, numFmt?: string): string {
  if (val === null || val === undefined) return '';
  if (typeof val === 'number') {
    if (!Number.isFinite(val)) return '#NUM!';
    return formatExcelNumber(val, numFmt);
  }
  if (typeof val === 'boolean') return val ? 'TRUE' : 'FALSE';
  if (Array.isArray(val)) {
    const first = toScalar(val);
    return formatFormulaOutput(first, numFmt);
  }
  if (typeof val === 'object' && val !== null) {
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    const anyVal = val as any;
    if (anyVal._error) return String(anyVal._error);
    if (anyVal.error) return String(anyVal.error);
  }
  return String(val);
}

/**
 * Full-featured Excel workbook formula evaluator:
 * - Evaluates all sheets with accurate cross-sheet references, Named Ranges, and cycle protection
 * - Polyfills ALL 56+ stubbed/missing functions in fast-formula-parser (SUMIFS, COUNTIFS, AVERAGEIFS,
 *   COUNTA, COUNTBLANK, MAXIFS, MINIFS, XLOOKUP, XMATCH, MATCH, INDEX, LOOKUP, CHOOSE, OFFSET,
 *   INDIRECT, SUBTOTAL 1..11 & 101..111 hidden-row aware, AGGREGATE, TEXTJOIN, SUBSTITUTE, UPPER,
 *   VALUE, TEXTBEFORE/AFTER/SPLIT, RANK, STDEV/VAR, MEDIAN, LARGE, SMALL, PMT/FV/PV/NPV/IRR/RATE/NPER,
 *   UNIQUE, FILTER, SORT, SEQUENCE, ISFORMULA, etc.)
 * - Falls back cleanly to Excel's pre-computed cached value for unedited exotic/VBA cells.
 */
export async function evaluateWorkbookSheets(
  sheets: FormulaSheetInput[],
  definedNames: Record<string, string> = {}
): Promise<string[][][]> {
  const mod = await import('fast-formula-parser');
  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  const FormulaParser = (mod as any).default || mod;

  const sheetIndexByName = new Map<string, number>();
  sheets.forEach((sh, i) => sheetIndexByName.set(sh.name.trim().toUpperCase(), i));

  const resolveSheetIdx = (sheetName: string | undefined, fallbackIdx: number): number => {
    if (!sheetName) return fallbackIdx;
    let clean = sheetName.trim();
    if (clean.startsWith("'") && clean.endsWith("'")) {
      clean = clean.slice(1, -1).replace(/''/g, "'");
    }
    return sheetIndexByName.get(clean.toUpperCase()) ?? fallbackIdx;
  };

  const cache = new Map<string, unknown>();
  const visiting = new Set<string>();
  let activeEvalSheetIdx = 0;

  const evalCell = (sheetIdx: number, row0: number, col0: number): unknown => {
    const sh = sheets[sheetIdx];
    if (!sh || row0 < 0 || col0 < 0) return '';
    const raw = sh.rawRows[row0]?.[col0] ?? '';
    if (raw === '') return '';
    if (!raw.startsWith('=')) {
      const trimmed = raw.trim();
      if (trimmed.toUpperCase() === 'TRUE') return true;
      if (trimmed.toUpperCase() === 'FALSE') return false;
      if (trimmed !== '' && !Number.isNaN(Number(trimmed))) return Number(trimmed);
      return raw;
    }
    const key = `${sheetIdx}:${row0}:${col0}`;
    if (cache.has(key)) return cache.get(key);
    if (visiting.has(key)) return '#REF!';
    visiting.add(key);
    const prevSheetIdx = activeEvalSheetIdx;
    activeEvalSheetIdx = sheetIdx;
    try {
      const normalized = normalizeExcelFormula(raw);
      const res = parser.parse(normalized, { sheet: sh.name, row: row0 + 1, col: col0 + 1 });
      if (isFormulaErr(res)) {
        const cellKey = `${row0},${col0}`;
        const cached = sh.cachedValues?.[cellKey];
        if (cached !== undefined && cached !== '' && !sh.editedCells?.has(cellKey)) {
          const n = Number(cached);
          const fallback = cached.trim() !== '' && Number.isFinite(n) ? n : cached;
          cache.set(key, fallback);
          return fallback;
        }
      }
      cache.set(key, res);
      return res;
    } catch {
      const cellKey = `${row0},${col0}`;
      const cached = sh.cachedValues?.[cellKey];
      if (cached !== undefined && cached !== '' && !sh.editedCells?.has(cellKey)) {
        const n = Number(cached);
        const fallback = cached.trim() !== '' && Number.isFinite(n) ? n : cached;
        cache.set(key, fallback);
        return fallback;
      }
      cache.set(key, '#VALUE!');
      return '#VALUE!';
    } finally {
      activeEvalSheetIdx = prevSheetIdx;
      visiting.delete(key);
    }
  };

  const readRangeValues = (
    sheetIdx: number,
    r1: number,
    c1: number,
    r2: number,
    c2: number,
    skipHiddenRows = false
  ): unknown[][] => {
    const sh = sheets[sheetIdx];
    if (!sh) return [[]];
    const maxR = sh.rawRows.length || 1;
    const maxC = sh.rawRows[0]?.length || 1;
    const sr = Math.max(1, Math.min(r1, r2));
    const er = Math.min(maxR, Math.max(r1, r2));
    const sc = Math.max(1, Math.min(c1, c2));
    const ec = Math.min(maxC, Math.max(c1, c2));
    const out: unknown[][] = [];
    for (let r = sr; r <= er; r++) {
      if (skipHiddenRows && sh.hiddenRows?.has(r - 1)) continue;
      const rowArr: unknown[] = [];
      for (let c = sc; c <= ec; c++) {
        rowArr.push(evalCell(sheetIdx, r - 1, c - 1));
      }
      out.push(rowArr);
    }
    return out;
  };

  // Parse a string reference like "'Sheet 1'!$A$1:$B$10" or "B5"
  const resolveStringRef = (refText: string, defaultSheetIdx: number): unknown => {
    let text = refText.trim();
    let sIdx = defaultSheetIdx;
    const bangIdx = text.lastIndexOf('!');
    if (bangIdx >= 0) {
      sIdx = resolveSheetIdx(text.slice(0, bangIdx), defaultSheetIdx);
      text = text.slice(bangIdx + 1).trim();
    }
    const clean = text.replace(/\$/g, '');
    const rangeM = /^([A-Z]+)(\d+):([A-Z]+)(\d+)$/i.exec(clean);
    if (rangeM) {
      return readRangeValues(
        sIdx,
        parseInt(rangeM[2], 10),
        excelColToIndex(rangeM[1]),
        parseInt(rangeM[4], 10),
        excelColToIndex(rangeM[3])
      );
    }
    const colRangeM = /^([A-Z]+):([A-Z]+)$/i.exec(clean);
    if (colRangeM) {
      return readRangeValues(
        sIdx,
        1,
        excelColToIndex(colRangeM[1]),
        sheets[sIdx]?.rawRows.length || 1,
        excelColToIndex(colRangeM[2])
      );
    }
    const cellM = /^([A-Z]+)(\d+)$/i.exec(clean);
    if (cellM) {
      return evalCell(sIdx, parseInt(cellM[2], 10) - 1, excelColToIndex(cellM[1]) - 1);
    }
    return '#REF!';
  };

  // Helper for SUBTOTAL / AGGREGATE numeric code dispatch
  const runAggregateOp = (code: number, values: unknown[], extraK?: number): unknown => {
    const nums = values
      .filter((v) => !isFormulaErr(v) && typeof v === 'number' && Number.isFinite(v))
      .map((v) => v as number);
    switch (code) {
      case 1:
        return nums.length ? calcMean(nums) : '#DIV/0!';
      case 2:
        return nums.length;
      case 3:
        return values.filter((v) => v !== '' && v !== null && v !== undefined).length;
      case 4:
        return nums.length ? Math.max(...nums) : 0;
      case 5:
        return nums.length ? Math.min(...nums) : 0;
      case 6:
        return nums.length ? nums.reduce((a, b) => a * b, 1) : 0;
      case 7:
        return nums.length >= 2 ? Math.sqrt(calcVar(nums, false)) : '#DIV/0!';
      case 8:
        return nums.length >= 1 ? Math.sqrt(calcVar(nums, true)) : '#DIV/0!';
      case 9:
        return nums.reduce((a, b) => a + b, 0);
      case 10:
        return nums.length >= 2 ? calcVar(nums, false) : '#DIV/0!';
      case 11:
        return nums.length >= 1 ? calcVar(nums, true) : '#DIV/0!';
      case 12:
        return nums.length ? calcMedian(nums) : '#NUM!';
      case 13: {
        // MODE.SNGL
        const counts = new Map<number, number>();
        let best = nums[0];
        let bestC = 0;
        for (const n of nums) {
          const c = (counts.get(n) || 0) + 1;
          counts.set(n, c);
          if (c > bestC) {
            bestC = c;
            best = n;
          }
        }
        return bestC > 1 ? best : '#N/A';
      }
      case 14: {
        // LARGE
        const k = Math.max(1, Math.round(extraK ?? 1));
        const s = [...nums].sort((a, b) => b - a);
        return k <= s.length ? s[k - 1] : '#NUM!';
      }
      case 15: {
        // SMALL
        const k = Math.max(1, Math.round(extraK ?? 1));
        const s = [...nums].sort((a, b) => a - b);
        return k <= s.length ? s[k - 1] : '#NUM!';
      }
      case 16:
        return calcPercentile(nums, extraK ?? 0.5, false);
      case 17:
        return calcPercentile(nums, (extraK ?? 1) / 4, false);
      case 18:
        return calcPercentile(nums, extraK ?? 0.5, true);
      case 19:
        return calcPercentile(nums, (extraK ?? 1) / 4, true);
      default:
        return '#VALUE!';
    }
  };

  // Multi-criteria matcher helper for SUMIFS / COUNTIFS / AVERAGEIFS / MAXIFS / MINIFS
  const collectMatchingValues = (
    target2D: unknown[][] | null,
    pairs: [unknown, unknown][]
  ): unknown[] => {
    const critGrids = pairs.map(([rArg, cArg]) => ({
      grid: to2D(rArg),
      crit: cArg,
    }));
    const rows = target2D ? target2D.length : critGrids[0]?.grid.length || 0;
    const cols = target2D ? (target2D[0]?.length || 0) : (critGrids[0]?.grid[0]?.length || 0);
    const matched: unknown[] = [];
    for (let r = 0; r < rows; r++) {
      for (let c = 0; c < cols; c++) {
        let ok = true;
        for (const cg of critGrids) {
          const v = cg.grid[r]?.[c] ?? '';
          if (!matchesCriteria(v, cg.crit)) {
            ok = false;
            break;
          }
        }
        if (ok) {
          matched.push(target2D ? (target2D[r]?.[c] ?? '') : 1);
        }
      }
    }
    return matched;
  };

  // Custom & polyfill Excel functions covering ALL missing + empty stubs in fast-formula-parser!
  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  const customFunctions: Record<string, (...args: any[]) => unknown> = {
    // --- Counting & Criteria Aggregation ---
    COUNTA: (...args) => flattenArgs(args).filter((v) => v !== '' && v !== null && v !== undefined).length,
    COUNTBLANK: (...args) => flattenArgs(args).filter((v) => v === '' || v === null || v === undefined).length,

    SUMIF: (rangeArg, critArg, sumRangeArg) => {
      const rGrid = to2D(rangeArg);
      const sGrid = sumRangeArg && !sumRangeArg.omitted ? to2D(sumRangeArg) : rGrid;
      const vals = collectMatchingValues(sGrid, [[{ value: rGrid }, critArg]]);
      return vals.reduce<number>((acc, v) => {
        const n = toStrictNum(v);
        return n !== null ? acc + n : acc;
      }, 0);
    },

    SUMIFS: (sumRangeArg, ...rest) => {
      const sGrid = to2D(sumRangeArg);
      const pairs: [unknown, unknown][] = [];
      for (let i = 0; i + 1 < rest.length; i += 2) pairs.push([rest[i], rest[i + 1]]);
      const vals = collectMatchingValues(sGrid, pairs);
      return vals.reduce<number>((acc, v) => {
        const n = toStrictNum(v);
        return n !== null ? acc + n : acc;
      }, 0);
    },

    COUNTIF: (rangeArg, critArg) => {
      return collectMatchingValues(null, [[rangeArg, critArg]]).length;
    },

    COUNTIFS: (...rest) => {
      const pairs: [unknown, unknown][] = [];
      for (let i = 0; i + 1 < rest.length; i += 2) pairs.push([rest[i], rest[i + 1]]);
      return collectMatchingValues(null, pairs).length;
    },

    AVERAGEIF: (rangeArg, critArg, avgRangeArg) => {
      const rGrid = to2D(rangeArg);
      const aGrid = avgRangeArg && !avgRangeArg.omitted ? to2D(avgRangeArg) : rGrid;
      const vals = collectMatchingValues(aGrid, [[{ value: rGrid }, critArg]])
        .map((v) => toStrictNum(v))
        .filter((n): n is number => n !== null);
      return vals.length ? calcMean(vals) : '#DIV/0!';
    },

    AVERAGEIFS: (avgRangeArg, ...rest) => {
      const aGrid = to2D(avgRangeArg);
      const pairs: [unknown, unknown][] = [];
      for (let i = 0; i + 1 < rest.length; i += 2) pairs.push([rest[i], rest[i + 1]]);
      const vals = collectMatchingValues(aGrid, pairs)
        .map((v) => toStrictNum(v))
        .filter((n): n is number => n !== null);
      return vals.length ? calcMean(vals) : '#DIV/0!';
    },

    MAXIFS: (maxRangeArg, ...rest) => {
      const mGrid = to2D(maxRangeArg);
      const pairs: [unknown, unknown][] = [];
      for (let i = 0; i + 1 < rest.length; i += 2) pairs.push([rest[i], rest[i + 1]]);
      const vals = collectMatchingValues(mGrid, pairs)
        .map((v) => toStrictNum(v))
        .filter((n): n is number => n !== null);
      return vals.length ? Math.max(...vals) : 0;
    },

    MINIFS: (minRangeArg, ...rest) => {
      const mGrid = to2D(minRangeArg);
      const pairs: [unknown, unknown][] = [];
      for (let i = 0; i + 1 < rest.length; i += 2) pairs.push([rest[i], rest[i + 1]]);
      const vals = collectMatchingValues(mGrid, pairs)
        .map((v) => toStrictNum(v))
        .filter((n): n is number => n !== null);
      return vals.length ? Math.min(...vals) : 0;
    },

    // --- Core Stats ---
    MAX: (...args) => {
      const nums = collectNumbers(args, false);
      return nums.length ? Math.max(...nums) : 0;
    },
    MIN: (...args) => {
      const nums = collectNumbers(args, false);
      return nums.length ? Math.min(...nums) : 0;
    },
    MAXA: (...args) => {
      const nums = collectNumbers(args, true);
      return nums.length ? Math.max(...nums) : 0;
    },
    MINA: (...args) => {
      const nums = collectNumbers(args, true);
      return nums.length ? Math.min(...nums) : 0;
    },
    MEDIAN: (...args) => {
      const nums = collectNumbers(args, false);
      return nums.length ? calcMedian(nums) : '#NUM!';
    },
    LARGE: (arrArg, kArg) => {
      const nums = collectNumbers([arrArg], false).sort((a, b) => b - a);
      const k = Math.round(toNum(kArg, 1));
      return k >= 1 && k <= nums.length ? nums[k - 1] : '#NUM!';
    },
    SMALL: (arrArg, kArg) => {
      const nums = collectNumbers([arrArg], false).sort((a, b) => a - b);
      const k = Math.round(toNum(kArg, 1));
      return k >= 1 && k <= nums.length ? nums[k - 1] : '#NUM!';
    },
    RANK: (numArg, refArg, orderArg) => {
      const target = toNum(numArg, NaN);
      const order = toNum(orderArg, 0);
      const nums = collectNumbers([refArg], false).sort((a, b) => (order === 0 ? b - a : a - b));
      const idx = nums.findIndex((n) => Math.abs(n - target) < 1e-10);
      return idx >= 0 ? idx + 1 : '#N/A';
    },
    'RANK.EQ': (numArg, refArg, orderArg) => customFunctions.RANK(numArg, refArg, orderArg),
    'RANK.AVG': (numArg, refArg, orderArg) => {
      const target = toNum(numArg, NaN);
      const order = toNum(orderArg, 0);
      const nums = collectNumbers([refArg], false).sort((a, b) => (order === 0 ? b - a : a - b));
      const matches: number[] = [];
      nums.forEach((n, i) => {
        if (Math.abs(n - target) < 1e-10) matches.push(i + 1);
      });
      return matches.length ? calcMean(matches) : '#N/A';
    },
    STDEV: (...args) => {
      const v = calcVar(collectNumbers(args, false), false);
      return Number.isFinite(v) ? Math.sqrt(v) : '#DIV/0!';
    },
    'STDEV.S': (...args) => customFunctions.STDEV(...args),
    STDEVA: (...args) => {
      const v = calcVar(collectNumbers(args, true), false);
      return Number.isFinite(v) ? Math.sqrt(v) : '#DIV/0!';
    },
    STDEVP: (...args) => {
      const v = calcVar(collectNumbers(args, false), true);
      return Number.isFinite(v) ? Math.sqrt(v) : '#DIV/0!';
    },
    'STDEV.P': (...args) => customFunctions.STDEVP(...args),
    STDEVPA: (...args) => {
      const v = calcVar(collectNumbers(args, true), true);
      return Number.isFinite(v) ? Math.sqrt(v) : '#DIV/0!';
    },
    VAR: (...args) => {
      const v = calcVar(collectNumbers(args, false), false);
      return Number.isFinite(v) ? v : '#DIV/0!';
    },
    'VAR.S': (...args) => customFunctions.VAR(...args),
    VARA: (...args) => {
      const v = calcVar(collectNumbers(args, true), false);
      return Number.isFinite(v) ? v : '#DIV/0!';
    },
    VARP: (...args) => {
      const v = calcVar(collectNumbers(args, false), true);
      return Number.isFinite(v) ? v : '#DIV/0!';
    },
    'VAR.P': (...args) => customFunctions.VARP(...args),
    VARPA: (...args) => {
      const v = calcVar(collectNumbers(args, true), true);
      return Number.isFinite(v) ? v : '#DIV/0!';
    },
    MODE: (...args) => runAggregateOp(13, collectNumbers(args, false)),
    'MODE.SNGL': (...args) => runAggregateOp(13, collectNumbers(args, false)),
    'MODE.MULT': (...args) => runAggregateOp(13, collectNumbers(args, false)),
    PERCENTILE: (arrArg, kArg) => {
      const r = calcPercentile(collectNumbers([arrArg], false), toNum(kArg, NaN), false);
      return Number.isFinite(r) ? r : '#NUM!';
    },
    'PERCENTILE.INC': (arrArg, kArg) => customFunctions.PERCENTILE(arrArg, kArg),
    'PERCENTILE.EXC': (arrArg, kArg) => {
      const r = calcPercentile(collectNumbers([arrArg], false), toNum(kArg, NaN), true);
      return Number.isFinite(r) ? r : '#NUM!';
    },
    QUARTILE: (arrArg, qArg) => {
      const q = toNum(qArg, NaN);
      if (q < 0 || q > 4) return '#NUM!';
      const r = calcPercentile(collectNumbers([arrArg], false), q / 4, false);
      return Number.isFinite(r) ? r : '#NUM!';
    },
    'QUARTILE.INC': (arrArg, qArg) => customFunctions.QUARTILE(arrArg, qArg),
    'QUARTILE.EXC': (arrArg, qArg) => {
      const q = toNum(qArg, NaN);
      if (q <= 0 || q >= 4) return '#NUM!';
      const r = calcPercentile(collectNumbers([arrArg], false), q / 4, true);
      return Number.isFinite(r) ? r : '#NUM!';
    },
    TRIMMEAN: (arrArg, pctArg) => {
      const nums = collectNumbers([arrArg], false).sort((a, b) => a - b);
      const pct = toNum(pctArg, 0);
      if (pct < 0 || pct >= 1 || nums.length === 0) return '#NUM!';
      const trim = Math.floor((nums.length * pct) / 2);
      const slice = nums.slice(trim, nums.length - trim);
      return slice.length ? calcMean(slice) : '#NUM!';
    },
    SLOPE: (yArg, xArg) => {
      const ys = collectNumbers([yArg], false);
      const xs = collectNumbers([xArg], false);
      const n = Math.min(xs.length, ys.length);
      if (n < 2) return '#DIV/0!';
      const mx = calcMean(xs.slice(0, n));
      const my = calcMean(ys.slice(0, n));
      let num = 0;
      let den = 0;
      for (let i = 0; i < n; i++) {
        num += (xs[i] - mx) * (ys[i] - my);
        den += (xs[i] - mx) * (xs[i] - mx);
      }
      return den === 0 ? '#DIV/0!' : num / den;
    },
    INTERCEPT: (yArg, xArg) => {
      const s = customFunctions.SLOPE(yArg, xArg);
      if (typeof s !== 'number') return s;
      const ys = collectNumbers([yArg], false);
      const xs = collectNumbers([xArg], false);
      const n = Math.min(xs.length, ys.length);
      return calcMean(ys.slice(0, n)) - s * calcMean(xs.slice(0, n));
    },
    PEARSON: (yArg, xArg) => {
      const ys = collectNumbers([yArg], false);
      const xs = collectNumbers([xArg], false);
      const n = Math.min(xs.length, ys.length);
      if (n < 2) return '#DIV/0!';
      const mx = calcMean(xs.slice(0, n));
      const my = calcMean(ys.slice(0, n));
      let num = 0;
      let dx = 0;
      let dy = 0;
      for (let i = 0; i < n; i++) {
        num += (xs[i] - mx) * (ys[i] - my);
        dx += (xs[i] - mx) ** 2;
        dy += (ys[i] - my) ** 2;
      }
      return dx === 0 || dy === 0 ? '#DIV/0!' : num / Math.sqrt(dx * dy);
    },
    CORREL: (a, b) => customFunctions.PEARSON(a, b),
    RSQ: (yArg, xArg) => {
      const r = customFunctions.PEARSON(yArg, xArg);
      return typeof r === 'number' ? r * r : r;
    },

    // --- Logical ---
    TRUE: () => true,
    FALSE: () => false,
    SWITCH: (exprArg, ...rest) => {
      const target = toScalar(exprArg);
      let i = 0;
      while (i + 1 < rest.length) {
        const candidate = toScalar(rest[i]);
        const eq =
          typeof target === 'string' && typeof candidate === 'string'
            ? target.toLowerCase() === candidate.toLowerCase()
            : target === candidate;
        if (eq) return toScalar(rest[i + 1]);
        i += 2;
      }
      if (rest.length % 2 === 1) return toScalar(rest[rest.length - 1]);
      return '#N/A';
    },

    // --- Lookup & Reference ---
    CHOOSE: (idxArg, ...values) => {
      const idx = Math.floor(toNum(idxArg, 0));
      if (idx < 1 || idx > values.length) return '#VALUE!';
      return toScalar(values[idx - 1]);
    },

    MATCH: (lookupArg, arrArg, matchTypeArg) => {
      const target = toScalar(lookupArg);
      const flat = flattenArgs([arrArg]);
      const matchType = matchTypeArg && !matchTypeArg.omitted ? toNum(matchTypeArg, 1) : 1;

      if (matchType === 0) {
        const tStr = typeof target === 'string' ? target : null;
        const rx = tStr && (tStr.includes('*') || tStr.includes('?') || tStr.includes('~')) ? wildcardToRegex(tStr) : null;
        for (let i = 0; i < flat.length; i++) {
          const v = flat[i];
          if (rx) {
            if (rx.test(String(v ?? ''))) return i + 1;
          } else if (typeof target === 'number' && typeof v === 'number') {
            if (Math.abs(target - v) < 1e-10) return i + 1;
          } else if (String(v ?? '').toLowerCase() === String(target ?? '').toLowerCase()) {
            return i + 1;
          }
        }
        return '#N/A';
      }

      if (matchType > 0) {
        let best = -1;
        for (let i = 0; i < flat.length; i++) {
          const v = flat[i];
          if (typeof target === 'number' && typeof v === 'number') {
            if (v <= target) best = i + 1;
          } else if (String(v ?? '').toLowerCase() <= String(target ?? '').toLowerCase()) {
            best = i + 1;
          }
        }
        return best >= 1 ? best : '#N/A';
      }

      let best = -1;
      for (let i = 0; i < flat.length; i++) {
        const v = flat[i];
        if (typeof target === 'number' && typeof v === 'number') {
          if (v >= target) best = i + 1;
        } else if (String(v ?? '').toLowerCase() >= String(target ?? '').toLowerCase()) {
          best = i + 1;
        }
      }
      return best >= 1 ? best : '#N/A';
    },

    XMATCH: (lookupArg, arrArg, matchModeArg, searchModeArg) => {
      const target = toScalar(lookupArg);
      const flat = flattenArgs([arrArg]);
      const matchMode = matchModeArg && !matchModeArg.omitted ? toNum(matchModeArg, 0) : 0;
      const searchMode = searchModeArg && !searchModeArg.omitted ? toNum(searchModeArg, 1) : 1;
      const indices = Array.from({ length: flat.length }, (_, i) => i);
      if (searchMode === -1) indices.reverse();

      const rx = matchMode === 2 ? wildcardToRegex(String(target ?? '')) : null;
      for (const i of indices) {
        const v = flat[i];
        if (rx) {
          if (rx.test(String(v ?? ''))) return i + 1;
        } else if (typeof target === 'number' && typeof v === 'number') {
          if (Math.abs(target - v) < 1e-10) return i + 1;
        } else if (String(v ?? '').toLowerCase() === String(target ?? '').toLowerCase()) {
          return i + 1;
        }
      }
      if (matchMode === -1 || matchMode === 1) {
        const tNum = toStrictNum(target);
        if (tNum !== null) {
          let bestIdx = -1;
          let bestVal = matchMode === -1 ? -Infinity : Infinity;
          for (const i of indices) {
            const vNum = toStrictNum(flat[i]);
            if (vNum === null) continue;
            if (matchMode === -1 && vNum <= tNum && vNum > bestVal) {
              bestVal = vNum;
              bestIdx = i + 1;
            } else if (matchMode === 1 && vNum >= tNum && vNum < bestVal) {
              bestVal = vNum;
              bestIdx = i + 1;
            }
          }
          if (bestIdx >= 1) return bestIdx;
        }
      }
      return '#N/A';
    },

    XLOOKUP: (lookupArg, lookupArrArg, returnArrArg, ifNotFoundArg, matchModeArg, searchModeArg) => {
      const pos = customFunctions.XMATCH(lookupArg, lookupArrArg, matchModeArg, searchModeArg);
      if (typeof pos !== 'number') {
        return ifNotFoundArg && !ifNotFoundArg.omitted ? toScalar(ifNotFoundArg) : '#N/A';
      }
      const retGrid = to2D(returnArrArg);
      if (retGrid.length === 1) return retGrid[0][pos - 1] ?? '';
      if (retGrid[0].length === 1) return retGrid[pos - 1]?.[0] ?? '';
      return retGrid[pos - 1]?.[0] ?? '';
    },

    LOOKUP: (lookupArg, lookupVecArg, resultVecArg) => {
      const pos = customFunctions.MATCH(lookupArg, lookupVecArg, { value: 1 });
      if (typeof pos !== 'number') return '#N/A';
      const targetFlat = flattenArgs([resultVecArg && !resultVecArg.omitted ? resultVecArg : lookupVecArg]);
      return targetFlat[pos - 1] ?? '#N/A';
    },

    INDIRECT: (refTextArg) => {
      const text = toStr(refTextArg);
      if (!text) return '#REF!';
      return resolveStringRef(text, activeEvalSheetIdx);
    },

    UNIQUE: (arrArg) => {
      const flat = flattenArgs([arrArg]);
      const seen = new Set<string>();
      const out: unknown[] = [];
      for (const v of flat) {
        const k = String(v ?? '').toLowerCase();
        if (!seen.has(k)) {
          seen.add(k);
          out.push(v);
        }
      }
      return out.length > 0 ? out[0] : '';
    },

    FILTER: (arrArg, includeArg, ifEmptyArg) => {
      const arr = flattenArgs([arrArg]);
      const inc = flattenArgs([includeArg]);
      const out: unknown[] = [];
      for (let i = 0; i < arr.length; i++) {
        if (toBool(inc[i])) out.push(arr[i]);
      }
      if (out.length === 0) return ifEmptyArg && !ifEmptyArg.omitted ? toScalar(ifEmptyArg) : '#CALC!';
      return out[0];
    },

    SORT: (arrArg, _sortIdxArg, orderArg) => {
      const arr = flattenArgs([arrArg]);
      const order = orderArg && !orderArg.omitted ? toNum(orderArg, 1) : 1;
      arr.sort((a, b) => {
        const na = toStrictNum(a);
        const nb = toStrictNum(b);
        if (na !== null && nb !== null) return order >= 0 ? na - nb : nb - na;
        return order >= 0 ? String(a ?? '').localeCompare(String(b ?? '')) : String(b ?? '').localeCompare(String(a ?? ''));
      });
      return arr[0] ?? '';
    },

    SEQUENCE: (rowsArg, _colsArg, startArg, stepArg) => {
      const rows = Math.max(1, Math.round(toNum(rowsArg, 1)));
      const start = startArg && !startArg.omitted ? toNum(startArg, 1) : 1;
      const step = stepArg && !stepArg.omitted ? toNum(stepArg, 1) : 1;
      return rows === 1 ? start : Array.from({ length: rows }, (_, i) => [start + i * step]);
    },

    // --- Text Functions ---
    UPPER: (txtArg) => toStr(txtArg).toUpperCase(),
    VALUE: (txtArg) => {
      const s = toStr(txtArg).trim().replace(/,/g, '').replace(/[₫$€\s]/g, '');
      if (s.endsWith('%')) {
        const n = Number(s.slice(0, -1));
        return Number.isFinite(n) ? n / 100 : '#VALUE!';
      }
      const n = Number(s);
      return s !== '' && Number.isFinite(n) ? n : '#VALUE!';
    },
    SUBSTITUTE: (textArg, oldArg, newArg, instanceArg) => {
      const text = toStr(textArg);
      const oldText = toStr(oldArg);
      const newText = toStr(newArg);
      if (!oldText) return text;
      if (instanceArg && !instanceArg.omitted) {
        const targetInst = Math.round(toNum(instanceArg, 0));
        if (targetInst < 1) return '#VALUE!';
        let count = 0;
        let idx = 0;
        while ((idx = text.indexOf(oldText, idx)) !== -1) {
          count++;
          if (count === targetInst) {
            return text.slice(0, idx) + newText + text.slice(idx + oldText.length);
          }
          idx += oldText.length;
        }
        return text;
      }
      return text.split(oldText).join(newText);
    },
    TEXTJOIN: (delimArg, ignoreEmptyArg, ...items) => {
      const delim = toStr(delimArg);
      const ignoreEmpty = toBool(ignoreEmptyArg, true);
      const flat = flattenArgs(items)
        .map((v) => toStr(v))
        .filter((s) => (!ignoreEmpty ? true : s !== ''));
      return flat.join(delim);
    },
    CONCAT: (...items) => flattenArgs(items).map((v) => toStr(v)).join(''),
    TEXTBEFORE: (textArg, delimArg, instArg) => {
      const text = toStr(textArg);
      const delim = toStr(delimArg);
      if (!delim) return '';
      const inst = instArg && !instArg.omitted ? Math.round(toNum(instArg, 1)) : 1;
      const parts = text.split(delim);
      if (inst > 0) {
        if (inst >= parts.length) return '#N/A';
        return parts.slice(0, inst).join(delim);
      }
      const idx = parts.length + inst;
      if (idx < 0 || idx >= parts.length) return '#N/A';
      return parts.slice(0, idx).join(delim);
    },
    TEXTAFTER: (textArg, delimArg, instArg) => {
      const text = toStr(textArg);
      const delim = toStr(delimArg);
      if (!delim) return text;
      const inst = instArg && !instArg.omitted ? Math.round(toNum(instArg, 1)) : 1;
      const parts = text.split(delim);
      if (inst > 0) {
        if (inst >= parts.length) return '#N/A';
        return parts.slice(inst).join(delim);
      }
      const idx = parts.length + inst;
      if (idx < 0 || idx >= parts.length) return '#N/A';
      return parts.slice(idx).join(delim);
    },
    TEXTSPLIT: (textArg, colDelimArg) => {
      const text = toStr(textArg);
      const delim = toStr(colDelimArg);
      return delim ? text.split(delim)[0] : text;
    },

    // --- Financial Functions (PMT, PV, FV, NPV, IRR, RATE, NPER, SLN, DDB, IPMT, PPMT) ---
    PMT: (rateArg, nperArg, pvArg, fvArg, typeArg) => {
      const rate = toNum(rateArg, 0);
      const nper = toNum(nperArg, 0);
      const pv = toNum(pvArg, 0);
      const fv = fvArg && !fvArg.omitted ? toNum(fvArg, 0) : 0;
      const type = typeArg && !typeArg.omitted ? toNum(typeArg, 0) : 0;
      if (nper === 0) return '#NUM!';
      if (Math.abs(rate) < 1e-12) return -(pv + fv) / nper;
      const pvif = Math.pow(1 + rate, nper);
      let pmt = (rate / (pvif - 1)) * -(pv * pvif + fv);
      if (type === 1) pmt /= 1 + rate;
      return pmt;
    },
    PV: (rateArg, nperArg, pmtArg, fvArg, typeArg) => {
      const rate = toNum(rateArg, 0);
      const nper = toNum(nperArg, 0);
      const pmt = toNum(pmtArg, 0);
      const fv = fvArg && !fvArg.omitted ? toNum(fvArg, 0) : 0;
      const type = typeArg && !typeArg.omitted ? toNum(typeArg, 0) : 0;
      if (Math.abs(rate) < 1e-12) return -pmt * nper - fv;
      const pvif = Math.pow(1 + rate, nper);
      return (-pmt * (1 + rate * type) * ((pvif - 1) / rate) - fv) / pvif;
    },
    FV: (rateArg, nperArg, pmtArg, pvArg, typeArg) => {
      const rate = toNum(rateArg, 0);
      const nper = toNum(nperArg, 0);
      const pmt = toNum(pmtArg, 0);
      const pv = pvArg && !pvArg.omitted ? toNum(pvArg, 0) : 0;
      const type = typeArg && !typeArg.omitted ? toNum(typeArg, 0) : 0;
      if (Math.abs(rate) < 1e-12) return -pv - pmt * nper;
      const pvif = Math.pow(1 + rate, nper);
      return -pv * pvif - pmt * (1 + rate * type) * ((pvif - 1) / rate);
    },
    NPV: (rateArg, ...vals) => {
      const rate = toNum(rateArg, 0);
      const nums = collectNumbers(vals, false);
      let total = 0;
      for (let i = 0; i < nums.length; i++) {
        total += nums[i] / Math.pow(1 + rate, i + 1);
      }
      return total;
    },
    IRR: (valsArg, guessArg) => {
      const nums = collectNumbers([valsArg], false);
      if (nums.length < 2) return '#NUM!';
      let r = guessArg && !guessArg.omitted ? toNum(guessArg, 0.1) : 0.1;
      for (let iter = 0; iter < 60; iter++) {
        let npv = 0;
        let dnpv = 0;
        for (let t = 0; t < nums.length; t++) {
          const denom = Math.pow(1 + r, t);
          npv += nums[t] / denom;
          if (t > 0) dnpv -= (t * nums[t]) / (denom * (1 + r));
        }
        if (Math.abs(npv) < 1e-7) return r;
        if (Math.abs(dnpv) < 1e-12) break;
        r -= npv / dnpv;
      }
      return Number.isFinite(r) ? r : '#NUM!';
    },
    NPER: (rateArg, pmtArg, pvArg, fvArg, typeArg) => {
      const rate = toNum(rateArg, 0);
      const pmt = toNum(pmtArg, 0);
      const pv = toNum(pvArg, 0);
      const fv = fvArg && !fvArg.omitted ? toNum(fvArg, 0) : 0;
      const type = typeArg && !typeArg.omitted ? toNum(typeArg, 0) : 0;
      if (Math.abs(rate) < 1e-12) return pmt === 0 ? '#DIV/0!' : -(pv + fv) / pmt;
      const num = pmt * (1 + rate * type) - fv * rate;
      const den = pv * rate + pmt * (1 + rate * type);
      if (num / den <= 0) return '#NUM!';
      return Math.log(num / den) / Math.log(1 + rate);
    },
    RATE: (nperArg, pmtArg, pvArg, fvArg, typeArg, guessArg) => {
      const nper = toNum(nperArg, 0);
      const pmt = toNum(pmtArg, 0);
      const pv = toNum(pvArg, 0);
      const fv = fvArg && !fvArg.omitted ? toNum(fvArg, 0) : 0;
      const type = typeArg && !typeArg.omitted ? toNum(typeArg, 0) : 0;
      let r = guessArg && !guessArg.omitted ? toNum(guessArg, 0.1) : 0.1;
      for (let i = 0; i < 60; i++) {
        const f =
          pv * Math.pow(1 + r, nper) +
          pmt * (1 + r * type) * ((Math.pow(1 + r, nper) - 1) / (r || 1e-9)) +
          fv;
        const eps = 1e-6;
        const r2 = r + eps;
        const f2 =
          pv * Math.pow(1 + r2, nper) +
          pmt * (1 + r2 * type) * ((Math.pow(1 + r2, nper) - 1) / (r2 || 1e-9)) +
          fv;
        const df = (f2 - f) / eps;
        if (Math.abs(f) < 1e-7) return r;
        if (Math.abs(df) < 1e-12) break;
        r -= f / df;
      }
      return Number.isFinite(r) ? r : '#NUM!';
    },
    SLN: (costArg, salvageArg, lifeArg) => {
      const life = toNum(lifeArg, 0);
      return life === 0 ? '#DIV/0!' : (toNum(costArg, 0) - toNum(salvageArg, 0)) / life;
    },
    DDB: (costArg, salvageArg, lifeArg, periodArg, factorArg) => {
      const cost = toNum(costArg, 0);
      const salvage = toNum(salvageArg, 0);
      const life = toNum(lifeArg, 1);
      const period = Math.max(1, Math.floor(toNum(periodArg, 1)));
      const factor = factorArg && !factorArg.omitted ? toNum(factorArg, 2) : 2;
      if (life <= 0 || cost < 0 || salvage < 0) return '#NUM!';
      let book = cost;
      let dep = 0;
      for (let p = 1; p <= period; p++) {
        dep = Math.min(book - salvage, (book * factor) / life);
        dep = Math.max(0, dep);
        book -= dep;
      }
      return dep;
    },
    IPMT: (rateArg, perArg, nperArg, pvArg, fvArg, typeArg) => {
      const rate = toNum(rateArg, 0);
      const per = Math.round(toNum(perArg, 1));
      const pmt = customFunctions.PMT(rateArg, nperArg, pvArg, fvArg, typeArg);
      if (typeof pmt !== 'number') return pmt;
      const pv = toNum(pvArg, 0);
      const type = typeArg && !typeArg.omitted ? toNum(typeArg, 0) : 0;
      if (per === 1 && type === 1) return 0;
      const fvPrev = customFunctions.FV(rateArg, { value: per - 1 }, { value: pmt }, { value: pv }, { value: type });
      if (typeof fvPrev !== 'number') return fvPrev;
      const interest = fvPrev * rate;
      return type === 1 ? interest / (1 + rate) : interest;
    },
    PPMT: (rateArg, perArg, nperArg, pvArg, fvArg, typeArg) => {
      const pmt = customFunctions.PMT(rateArg, nperArg, pvArg, fvArg, typeArg);
      const ipmt = customFunctions.IPMT(rateArg, perArg, nperArg, pvArg, fvArg, typeArg);
      return typeof pmt === 'number' && typeof ipmt === 'number' ? pmt - ipmt : '#VALUE!';
    },

    // --- Context/Reference aware helpers ---
    ADDRESS: (rowArg, colArg, absArg, _a1Arg, sheetArg) => {
      const r = Math.round(toNum(rowArg, 1));
      const c = Math.round(toNum(colArg, 1));
      const absNum = absArg && !absArg.omitted ? Math.round(toNum(absArg, 1)) : 1;
      const colL = colIndexToLetters(c);
      const prefix = sheetArg && !sheetArg.omitted && toStr(sheetArg) ? `${toStr(sheetArg)}!` : '';
      if (absNum === 2) return `${prefix}${colL}$${r}`;
      if (absNum === 3) return `${prefix}$${colL}${r}`;
      if (absNum === 4) return `${prefix}${colL}${r}`;
      return `${prefix}$${colL}$${r}`;
    },
  };

  // Functions that need raw reference metadata (SUBTOTAL 101..111 hidden-row awareness, AGGREGATE, OFFSET, ISFORMULA)
  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  const contextFunctions: Record<string, (ctx: any, ...args: any[]) => unknown> = {
    SUBTOTAL: (ctx, funcNumArg, ...refArgs) => {
      const funcNum = Math.round(toNum(ctx.utils.extractRefValue(funcNumArg).val, 0));
      const skipHidden = funcNum >= 101 && funcNum <= 111;
      const opCode = skipHidden ? funcNum - 100 : funcNum;
      const vals: unknown[] = [];

      for (const rawArg of refArgs) {
        if (!rawArg) continue;
        if (rawArg.ref && rawArg.ref.from && rawArg.ref.to) {
          const sIdx = resolveSheetIdx(rawArg.ref.sheet, activeEvalSheetIdx);
          const grid = readRangeValues(
            sIdx,
            rawArg.ref.from.row,
            rawArg.ref.from.col,
            rawArg.ref.to.row,
            rawArg.ref.to.col,
            skipHidden
          );
          for (const row of grid) for (const v of row) vals.push(v);
        } else if (rawArg.ref && rawArg.ref.row !== undefined && rawArg.ref.col !== undefined) {
          const sIdx = resolveSheetIdx(rawArg.ref.sheet, activeEvalSheetIdx);
          if (!(skipHidden && sheets[sIdx]?.hiddenRows?.has(rawArg.ref.row - 1))) {
            vals.push(evalCell(sIdx, rawArg.ref.row - 1, rawArg.ref.col - 1));
          }
        } else {
          const ex = ctx.utils.extractRefValue(rawArg);
          for (const v of flattenArgs([{ value: ex.val }])) vals.push(v);
        }
      }
      return runAggregateOp(opCode, vals);
    },

    AGGREGATE: (ctx, funcNumArg, optionsArg, ...refArgs) => {
      const opCode = Math.round(toNum(ctx.utils.extractRefValue(funcNumArg).val, 0));
      const options = Math.round(toNum(ctx.utils.extractRefValue(optionsArg).val, 0));
      const skipHidden = options === 1 || options === 3 || options === 5 || options === 7;
      const ignoreErrors = options === 2 || options === 3 || options === 6 || options === 7;

      const needsK = opCode >= 14 && opCode <= 19;
      const kRaw = needsK && refArgs.length >= 2 ? refArgs[refArgs.length - 1] : undefined;
      const dataRefs = needsK && refArgs.length >= 2 ? refArgs.slice(0, -1) : refArgs;
      const extraK = kRaw ? toNum(ctx.utils.extractRefValue(kRaw).val, 1) : undefined;

      const vals: unknown[] = [];
      for (const rawArg of dataRefs) {
        if (!rawArg) continue;
        if (rawArg.ref && rawArg.ref.from && rawArg.ref.to) {
          const sIdx = resolveSheetIdx(rawArg.ref.sheet, activeEvalSheetIdx);
          const grid = readRangeValues(
            sIdx,
            rawArg.ref.from.row,
            rawArg.ref.from.col,
            rawArg.ref.to.row,
            rawArg.ref.to.col,
            skipHidden
          );
          for (const row of grid) {
            for (const v of row) {
              if (ignoreErrors && isFormulaErr(v)) continue;
              vals.push(v);
            }
          }
        } else {
          const ex = ctx.utils.extractRefValue(rawArg);
          for (const v of flattenArgs([{ value: ex.val }])) {
            if (ignoreErrors && isFormulaErr(v)) continue;
            vals.push(v);
          }
        }
      }
      return runAggregateOp(opCode, vals, extraK);
    },

    OFFSET: (ctx, baseRefArg, rowsOffArg, colsOffArg, heightArg, widthArg) => {
      const rOff = Math.round(toNum(ctx.utils.extractRefValue(rowsOffArg).val, 0));
      const cOff = Math.round(toNum(ctx.utils.extractRefValue(colsOffArg).val, 0));
      const ref = baseRefArg?.ref;
      if (!ref) return '#VALUE!';
      const sIdx = resolveSheetIdx(ref.sheet, activeEvalSheetIdx);
      const baseR = ref.from ? ref.from.row : ref.row ?? 1;
      const baseC = ref.from ? ref.from.col : ref.col ?? 1;
      const baseH = ref.from && ref.to ? ref.to.row - ref.from.row + 1 : 1;
      const baseW = ref.from && ref.to ? ref.to.col - ref.from.col + 1 : 1;
      const h = heightArg ? Math.round(toNum(ctx.utils.extractRefValue(heightArg).val, baseH)) : baseH;
      const w = widthArg ? Math.round(toNum(ctx.utils.extractRefValue(widthArg).val, baseW)) : baseW;
      const sr = baseR + rOff;
      const sc = baseC + cOff;
      if (sr < 1 || sc < 1 || h < 1 || w < 1) return '#REF!';
      if (h === 1 && w === 1) return evalCell(sIdx, sr - 1, sc - 1);
      return readRangeValues(sIdx, sr, sc, sr + h - 1, sc + w - 1);
    },

    ISFORMULA: (_ctx, refArg) => {
      const ref = refArg?.ref;
      if (!ref) return false;
      const sIdx = resolveSheetIdx(ref.sheet, activeEvalSheetIdx);
      const r0 = (ref.from ? ref.from.row : ref.row ?? 1) - 1;
      const c0 = (ref.from ? ref.from.col : ref.col ?? 1) - 1;
      const raw = sheets[sIdx]?.rawRows[r0]?.[c0] ?? '';
      return raw.startsWith('=');
    },
  };

  const parser = new FormulaParser({
    functions: customFunctions,
    functionsNeedContext: contextFunctions,
    onVariable: (name: string) => {
      const expr = definedNames[name.trim().toUpperCase()];
      if (!expr) return null;
      let text = expr.trim();
      if (text.startsWith('=')) text = text.slice(1).trim();
      let sheetName = sheets[activeEvalSheetIdx]?.name;
      const bangIdx = text.lastIndexOf('!');
      if (bangIdx >= 0) {
        let sn = text.slice(0, bangIdx).trim();
        if (sn.startsWith("'") && sn.endsWith("'")) sn = sn.slice(1, -1).replace(/''/g, "'");
        sheetName = sn;
        text = text.slice(bangIdx + 1).trim();
      }
      const clean = text.replace(/\$/g, '');
      const rangeM = /^([A-Z]+)(\d+):([A-Z]+)(\d+)$/i.exec(clean);
      if (rangeM) {
        return {
          sheet: sheetName,
          from: { row: parseInt(rangeM[2], 10), col: excelColToIndex(rangeM[1]) },
          to: { row: parseInt(rangeM[4], 10), col: excelColToIndex(rangeM[3]) },
        };
      }
      const cellM = /^([A-Z]+)(\d+)$/i.exec(clean);
      if (cellM) {
        return {
          sheet: sheetName,
          row: parseInt(cellM[2], 10),
          col: excelColToIndex(cellM[1]),
        };
      }
      return null;
    },
    onCell: (ref: { sheet?: string; row: number; col: number }) => {
      const idx = resolveSheetIdx(ref.sheet, activeEvalSheetIdx);
      return evalCell(idx, ref.row - 1, ref.col - 1);
    },
    onRange: (ref: { sheet?: string; from: { row: number; col: number }; to: { row: number; col: number } }) => {
      const idx = resolveSheetIdx(ref.sheet, activeEvalSheetIdx);
      return readRangeValues(idx, ref.from.row, ref.from.col, ref.to.row, ref.to.col, false);
    },
  });

  // Register contextFunctions to skip pre-evaluation so they receive raw .ref objects!
  if (Array.isArray(parser.funsNeedContextAndNoDataRetrieve)) {
    for (const fnName of Object.keys(contextFunctions)) {
      if (!parser.funsNeedContextAndNoDataRetrieve.includes(fnName)) {
        parser.funsNeedContextAndNoDataRetrieve.push(fnName);
      }
    }
  }

  return sheets.map((sh, sIdx) =>
    sh.rawRows.map((row, r) =>
      row.map((raw, c) => {
        if (!raw) return '';
        const st = sh.cellStyles?.[`${r},${c}`];
        if (raw.startsWith('=')) return formatFormulaOutput(evalCell(sIdx, r, c), st?.numFmt);
        if (st?.numFmt && !Number.isNaN(Number(raw.trim())) && raw.trim() !== '') {
          return formatExcelNumber(Number(raw.trim()), st.numFmt);
        }
        return raw;
      })
    )
  );
}
