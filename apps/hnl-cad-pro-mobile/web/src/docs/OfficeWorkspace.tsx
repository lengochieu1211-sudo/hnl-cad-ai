import React, { useEffect, useMemo, useRef, useState } from 'react';
import {
  AlignCenter,
  AlignLeft,
  AlignRight,
  ArrowLeft,
  Bold,
  Download,
  Edit3,
  Eye,
  EyeOff,
  FileSpreadsheet,
  FileText,
  FolderMinus,
  FolderPlus,
  Image as ImageIcon,
  Italic,
  List,
  Maximize2,
  PaintBucket,
  Plus,
  Printer,
  Search,
  Snowflake,
  Type,
  Underline,
  X,
  ZoomIn,
  ZoomOut,
} from 'lucide-react';
import { notifyUser, registerAndroidBackHandler, saveOrDownloadFile } from '../bridge/androidBridge';
import {
  ExcelCellStyle,
  WorkbookStyleBundle,
  extractXlsxStyles,
} from './xlsxStyleReader';
import { evaluateWorkbookSheets } from './excelFormulaEngine';

interface OfficeWorkspaceProps {
  fileName: string;
  bytes: Uint8Array;
  onBack: () => void;
}

type OfficeMode = 'word' | 'excel' | 'slides' | 'text';

interface SlideItem {
  index: number;
  title: string;
  texts: string[];
  images: string[];
}

const EXCEL_FILL_PRESETS = ['', '#FEF08A', '#DCFCE7', '#DBEAFE', '#FCE7F3', '#FED7AA', '#E2E8F0'];
const EXCEL_TEXT_PRESETS = ['#111827', '#DC2626', '#1D4ED8', '#15803D', '#7C3AED', '#B45309'];

function decodeRtfToHtml(raw: string): string {
  const text = raw
    .replace(/\\par[d]?/g, '\n')
    .replace(/\\tab/g, '\t')
    .replace(/\\u(-?\d+)\??/g, (_, code) => {
      const n = parseInt(code, 10);
      return String.fromCharCode(n < 0 ? n + 65536 : n);
    })
    .replace(/\\'([0-9a-fA-F]{2})/g, (_, hex) => String.fromCharCode(parseInt(hex, 16)))
    .replace(/\{\\\*?[^{}]*\}/g, '')
    .replace(/\\[a-zA-Z]+-?\d* ?/g, '')
    .replace(/[{}]/g, '')
    .trim();
  return text
    .split(/\n+/)
    .filter(Boolean)
    .map((p) => `<p style="margin:0 0 8px 0">${p.replace(/</g, '&lt;')}</p>`)
    .join('');
}

async function parseOdtToHtml(ab: ArrayBuffer, createdUrls: string[]): Promise<string> {
  const JSZip = (await import('jszip')).default;
  const zip = await JSZip.loadAsync(ab);
  const contentFile = zip.files['content.xml'];
  if (!contentFile) return '<p>Không tìm thấy nội dung trong tệp ODT.</p>';
  const xmlText = await contentFile.async('text');
  const parser = new DOMParser();
  const xml = parser.parseFromString(xmlText, 'application/xml');

  const imgUrlMap = new Map<string, string>();
  for (const key of Object.keys(zip.files)) {
    if (/^Pictures\//i.test(key) && !zip.files[key].dir) {
      const blob = await zip.files[key].async('blob');
      const url = URL.createObjectURL(blob);
      createdUrls.push(url);
      imgUrlMap.set(key, url);
    }
  }

  const out: string[] = [];
  const walk = (node: Element) => {
    const tag = node.localName;
    if (tag === 'h') {
      const lvl = Math.min(4, Math.max(1, parseInt(node.getAttribute('text:outline-level') || '2', 10) || 2));
      const txt = (node.textContent || '').trim();
      if (txt) out.push(`<h${lvl} style="font-weight:700;margin:12px 0 6px 0">${txt.replace(/</g, '&lt;')}</h${lvl}>`);
      return;
    }
    if (tag === 'p') {
      const imgs = Array.from(node.getElementsByTagName('*')).filter((el) => el.localName === 'image');
      let imgHtml = '';
      for (const im of imgs) {
        const href = im.getAttribute('xlink:href') || im.getAttribute('href') || '';
        const url = imgUrlMap.get(href);
        if (url) imgHtml += `<img src="${url}" style="max-width:100%;margin:8px 0;border-radius:4px"/>`;
      }
      const txt = (node.textContent || '').trim();
      if (txt || imgHtml) {
        out.push(`<p style="margin:0 0 8px 0">${txt.replace(/</g, '&lt;')}${imgHtml}</p>`);
      }
      return;
    }
    if (tag === 'table') {
      const rows = Array.from(node.children).filter((c) => c.localName === 'table-row');
      let tbl = '<table style="border-collapse:collapse;width:100%;margin:10px 0;font-size:12px">';
      for (const r of rows) {
        tbl += '<tr>';
        const cells = Array.from(r.children).filter((c) => c.localName === 'table-cell');
        for (const c of cells) {
          const cs = c.getAttribute('table:number-columns-spanned');
          const rs = c.getAttribute('table:number-rows-spanned');
          tbl += `<td${cs ? ` colspan="${cs}"` : ''}${rs ? ` rowspan="${rs}"` : ''} style="border:1px solid #94a3b8;padding:4px 6px">${(c.textContent || '').trim().replace(/</g, '&lt;')}</td>`;
        }
        tbl += '</tr>';
      }
      tbl += '</table>';
      out.push(tbl);
      return;
    }
    for (const child of Array.from(node.children)) walk(child);
  };

  const body = Array.from(xml.getElementsByTagName('*')).find((el) => el.localName === 'text');
  if (body) walk(body);
  return out.join('') || '<p>(Tài liệu trống)</p>';
}

async function parseSlidesDeck(ab: ArrayBuffer, ext: string, createdUrls: string[]): Promise<SlideItem[]> {
  const JSZip = (await import('jszip')).default;
  const zip = await JSZip.loadAsync(ab);
  const slides: SlideItem[] = [];

  if (ext === 'pptx') {
    const mediaUrls = new Map<string, string>();
    for (const k of Object.keys(zip.files)) {
      if (/^ppt\/media\/.+\.(png|jpe?g|gif|webp|bmp)$/i.test(k)) {
        const blob = await zip.files[k].async('blob');
        const url = URL.createObjectURL(blob);
        createdUrls.push(url);
        mediaUrls.set(k.split('/').pop() || k, url);
      }
    }
    const slideFiles = Object.keys(zip.files)
      .filter((k) => /^ppt\/slides\/slide\d+\.xml$/i.test(k))
      .sort((a, b) => {
        const na = parseInt(a.match(/slide(\d+)\.xml/i)?.[1] || '0', 10);
        const nb = parseInt(b.match(/slide(\d+)\.xml/i)?.[1] || '0', 10);
        return na - nb;
      });

    for (let i = 0; i < slideFiles.length; i++) {
      const sf = slideFiles[i];
      const xml = await zip.files[sf].async('text');
      const paras = Array.from(xml.matchAll(/<a:p\b[^>]*>([\s\S]*?)<\/a:p>/g))
        .map((m) =>
          Array.from(m[1].matchAll(/<a:t[^>]*>([^<]*)<\/a:t>/g))
            .map((t) => t[1])
            .join('')
            .trim()
        )
        .filter(Boolean);

      const relPath = sf.replace('ppt/slides/', 'ppt/slides/_rels/') + '.rels';
      const imgs: string[] = [];
      if (zip.files[relPath]) {
        const relXml = await zip.files[relPath].async('text');
        const targets = Array.from(relXml.matchAll(/Target="\.\.\/media\/([^"]+)"/g)).map((m) => m[1]);
        for (const t of targets) {
          const u = mediaUrls.get(t);
          if (u) imgs.push(u);
        }
      }
      slides.push({
        index: i + 1,
        title: paras[0] || `Slide ${i + 1}`,
        texts: paras.slice(1),
        images: imgs,
      });
    }
  } else {
    const contentFile = zip.files['content.xml'];
    if (contentFile) {
      const xmlText = await contentFile.async('text');
      const parser = new DOMParser();
      const xml = parser.parseFromString(xmlText, 'application/xml');
      const imgUrlMap = new Map<string, string>();
      for (const k of Object.keys(zip.files)) {
        if (/^Pictures\//i.test(k) && !zip.files[k].dir) {
          const blob = await zip.files[k].async('blob');
          const url = URL.createObjectURL(blob);
          createdUrls.push(url);
          imgUrlMap.set(k, url);
        }
      }
      const pages = Array.from(xml.getElementsByTagName('*')).filter((el) => el.localName === 'page');
      pages.forEach((pg, idx) => {
        const paras = Array.from(pg.getElementsByTagName('*'))
          .filter((el) => el.localName === 'p')
          .map((el) => (el.textContent || '').trim())
          .filter(Boolean);
        const imgs = Array.from(pg.getElementsByTagName('*'))
          .filter((el) => el.localName === 'image')
          .map((el) => imgUrlMap.get(el.getAttribute('xlink:href') || el.getAttribute('href') || ''))
          .filter((u): u is string => !!u);
        slides.push({
          index: idx + 1,
          title: paras[0] || `Trang chiếu ${idx + 1}`,
          texts: paras.slice(1),
          images: imgs,
        });
      });
    }
  }
  return slides;
}

interface MergeRange {
  sr: number;
  sc: number;
  er: number;
  ec: number;
}

interface SheetModel {
  name: string;
  /** Raw input per cell: formula string starting with '=' OR literal string/number */
  rawRows: string[][];
  /** Computed display value per cell (formatted with Excel numFmt when available) */
  displayRows: string[][];
  /** Original Excel cached values for formulas (fallback when untouched) */
  cachedValues: Record<string, string>;
  /** Cells modified by user in this session */
  editedCells: Set<string>;
  merges: MergeRange[];
  colWidths: number[];
  rowHeights: Record<number, number>;
  cellStyles: Record<string, ExcelCellStyle>;
  showGridLines: boolean;
  /** Hidden 0-indexed row indices (manual hide OR collapsed outline group) */
  hiddenRows: Set<number>;
  /** Hidden 0-indexed column indices (manual hide OR collapsed outline group) */
  hiddenCols: Set<number>;
  /** Outline grouping levels for rows (0-indexed -> 1..7) */
  rowOutlineLevels: Record<number, number>;
  /** Outline grouping levels for columns (0-indexed -> 1..7) */
  colOutlineLevels: Record<number, number>;
  outlineSummaryBelow: boolean;
  outlineSummaryRight: boolean;
  frozenRows: number;
  frozenCols: number;
}

interface OutlineGroupRange {
  level: number;
  start: number;
  end: number;
  summaryIdx: number;
  collapsed: boolean;
}

function computeOutlineGroups(
  levels: Record<number, number>,
  total: number,
  hiddenSet: Set<number>,
  summaryAfter: boolean
): { groups: OutlineGroupRange[]; maxLevel: number; bySummary: Map<number, OutlineGroupRange[]> } {
  let maxLevel = 0;
  for (const v of Object.values(levels)) {
    if (v > maxLevel) maxLevel = v;
  }
  const groups: OutlineGroupRange[] = [];
  const bySummary = new Map<number, OutlineGroupRange[]>();
  if (maxLevel === 0) return { groups, maxLevel, bySummary };

  for (let lvl = 1; lvl <= maxLevel; lvl++) {
    let i = 0;
    while (i < total) {
      if ((levels[i] || 0) >= lvl) {
        const start = i;
        while (i < total && (levels[i] || 0) >= lvl) i++;
        const end = i - 1;
        const summaryIdx = summaryAfter
          ? Math.min(total - 1, end + 1)
          : Math.max(0, start - 1);
        let allHidden = true;
        for (let k = start; k <= end; k++) {
          if (!hiddenSet.has(k)) {
            allHidden = false;
            break;
          }
        }
        const grp: OutlineGroupRange = { level: lvl, start, end, summaryIdx, collapsed: allHidden };
        groups.push(grp);
        const list = bySummary.get(summaryIdx) || [];
        list.push(grp);
        bySummary.set(summaryIdx, list);
      } else {
        i++;
      }
    }
  }
  return { groups, maxLevel, bySummary };
}

interface EmbeddedAsset {
  kind: 'image' | 'shape';
  label: string;
  url?: string;
  text?: string;
}

function colIndexToLetter(idx: number): string {
  let n = idx + 1;
  let out = '';
  while (n > 0) {
    const rem = (n - 1) % 26;
    out = String.fromCharCode(65 + rem) + out;
    n = Math.floor((n - 1) / 26);
  }
  return out;
}

export const OfficeWorkspace: React.FC<OfficeWorkspaceProps> = ({ fileName, bytes, onBack }) => {
  const ext = (fileName.split('.').pop() || '').toLowerCase();
  const mode: OfficeMode =
    ext === 'xlsx' || ext === 'xls' || ext === 'csv' || ext === 'ods'
      ? 'excel'
      : ext === 'pptx' || ext === 'odp'
        ? 'slides'
        : ext === 'docx' || ext === 'doc' || ext === 'odt' || ext === 'rtf' || ext === 'html' || ext === 'htm'
          ? 'word'
          : 'text';

  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  // Shared Print Layout vs Normal/Simple mode + Zoom
  const [viewMode, setViewMode] = useState<'print' | 'edit'>(mode === 'word' ? 'print' : 'edit');
  const [zoom, setZoom] = useState(1);
  const zoomRef = useRef(1);
  zoomRef.current = zoom;

  // Word state
  const [wordHtml, setWordHtml] = useState('');
  const [wordFitScale, setWordFitScale] = useState(0.5);
  const docxHostRef = useRef<HTMLDivElement | null>(null);
  const docxViewportRef = useRef<HTMLDivElement | null>(null);
  const editorRef = useRef<HTMLDivElement | null>(null);

  // Excel state (fast-formula-parser + OOXML Styles + Merges + Inline Editing + Images/Shapes)
  const [sheets, setSheets] = useState<SheetModel[]>([]);
  const [activeSheetIdx, setActiveSheetIdx] = useState(0);
  const [selectedCell, setSelectedCell] = useState<{ r: number; c: number }>({ r: 0, c: 0 });
  const [inlineEditingCell, setInlineEditingCell] = useState<{ r: number; c: number } | null>(null);
  const [searchQuery, setSearchQuery] = useState('');
  const [embeddedAssets, setEmbeddedAssets] = useState<EmbeddedAsset[]>([]);
  const [assetsModalOpen, setAssetsModalOpen] = useState(false);
  const definedNamesRef = useRef<Record<string, string>>({});

  // Slides state (PPTX / ODP)
  const [slides, setSlides] = useState<SlideItem[]>([]);
  const [activeSlideIdx, setActiveSlideIdx] = useState(0);

  // Plain text state
  const [plainText, setPlainText] = useState('');

  useEffect(() => {
    return registerAndroidBackHandler(() => {
      if (assetsModalOpen) {
        setAssetsModalOpen(false);
        return true;
      }
      if (inlineEditingCell) {
        setInlineEditingCell(null);
        return true;
      }
      onBack();
      return true;
    });
  }, [assetsModalOpen, inlineEditingCell, onBack]);

  // Native 2-finger pinch-to-zoom on Word / Excel / Slides viewport
  useEffect(() => {
    const vp = docxViewportRef.current;
    if (!vp) return;
    let pinchStartDist = 0;
    let pinchStartZoom = 1;

    const onTouchStart = (e: TouchEvent) => {
      if (e.touches.length === 2) {
        pinchStartDist = Math.hypot(
          e.touches[1].clientX - e.touches[0].clientX,
          e.touches[1].clientY - e.touches[0].clientY
        );
        pinchStartZoom = zoomRef.current;
      }
    };

    const onTouchMove = (e: TouchEvent) => {
      if (e.touches.length === 2 && pinchStartDist > 12) {
        e.preventDefault();
        const dist = Math.hypot(
          e.touches[1].clientX - e.touches[0].clientX,
          e.touches[1].clientY - e.touches[0].clientY
        );
        const next = Math.max(0.45, Math.min(3.0, Number((pinchStartZoom * (dist / pinchStartDist)).toFixed(2))));
        setZoom(next);
      }
    };

    const onTouchEnd = () => {
      pinchStartDist = 0;
    };

    vp.addEventListener('touchstart', onTouchStart, { passive: true });
    vp.addEventListener('touchmove', onTouchMove, { passive: false });
    vp.addEventListener('touchend', onTouchEnd, { passive: true });
    return () => {
      vp.removeEventListener('touchstart', onTouchStart);
      vp.removeEventListener('touchmove', onTouchMove);
      vp.removeEventListener('touchend', onTouchEnd);
    };
  }, []);

  // Compute responsive fit-to-width scale for Word A4 print layout
  useEffect(() => {
    const updateFit = () => {
      const vw = docxViewportRef.current?.clientWidth || window.innerWidth;
      setWordFitScale(Math.max(0.35, Math.min(1.2, (vw - 16) / 820)));
    };
    updateFit();
    window.addEventListener('resize', updateFit);
    return () => window.removeEventListener('resize', updateFit);
  }, [viewMode]);

  // Render Word (.docx) true A4 Print Layout via docx-preview AND enable direct inline editing on A4 pages!
  useEffect(() => {
    if (mode !== 'word' || viewMode !== 'print' || ext !== 'docx') return;
    let cancelled = false;
    (async () => {
      try {
        setLoading(true);
        const host = docxHostRef.current;
        if (!host) return;
        host.innerHTML = '';
        const docxPreview = await import('docx-preview');
        const ab = bytes.buffer.slice(bytes.byteOffset, bytes.byteOffset + bytes.byteLength) as ArrayBuffer;
        await docxPreview.renderAsync(ab, host, undefined, {
          className: 'hnl-docx',
          inWrapper: true,
          ignoreWidth: false,
          ignoreHeight: false,
          ignoreFonts: false,
          breakPages: true,
          renderHeaders: true,
          renderFooters: true,
          renderFootnotes: true,
          renderEndnotes: true,
          useBase64URL: true,
        });
        if (!cancelled) {
          // Make every rendered A4 page directly editable inline!
          const pages = host.querySelectorAll('section.hnl-docx, .hnl-docx-wrapper > section');
          if (pages.length > 0) {
            pages.forEach((sec) => {
              const el = sec as HTMLElement;
              el.contentEditable = 'true';
              el.spellcheck = false;
              el.style.outline = 'none';
              el.style.caretColor = '#0284c7';
              el.setAttribute('data-hnl-word-editable', 'true');
            });
          } else {
            host.contentEditable = 'true';
            host.spellcheck = false;
            host.style.outline = 'none';
            host.setAttribute('data-hnl-word-editable', 'true');
          }
          setLoading(false);
        }
      } catch (err) {
        if (!cancelled) {
          console.warn('docx-preview fallback:', err);
          setViewMode('edit');
          setLoading(false);
        }
      }
    })();
    return () => {
      cancelled = true;
    };
  }, [bytes, ext, mode, viewMode]);

  // Load Word Edit HTML, Excel (SheetJS + OOXML Style Reader + fast-formula-parser + JSZip images/shapes), Slides, or Plain Text
  useEffect(() => {
    let cancelled = false;
    const createdUrls: string[] = [];

    (async () => {
      try {
        setError(null);
        const ab = bytes.buffer.slice(bytes.byteOffset, bytes.byteOffset + bytes.byteLength) as ArrayBuffer;

        if (mode === 'slides') {
          setLoading(true);
          const deck = await parseSlidesDeck(ab, ext, createdUrls);
          if (!cancelled) {
            setSlides(deck);
            setActiveSlideIdx(0);
            setLoading(false);
          }
          return;
        }

        if (mode === 'word') {
          if (ext === 'docx') {
            const mammoth = await import('mammoth');
            const res = await mammoth.convertToHtml({ arrayBuffer: ab });
            if (!cancelled) setWordHtml(res.value || '<p></p>');
          } else if (ext === 'odt') {
            const html = await parseOdtToHtml(ab, createdUrls);
            if (!cancelled) {
              setWordHtml(html);
              setViewMode('edit');
              setLoading(false);
            }
          } else if (ext === 'rtf') {
            const txt = new TextDecoder('utf-8', { fatal: false }).decode(bytes);
            if (!cancelled) {
              setWordHtml(decodeRtfToHtml(txt));
              setViewMode('edit');
              setLoading(false);
            }
          } else {
            const txt = new TextDecoder('utf-8', { fatal: false }).decode(bytes);
            if (!cancelled) {
              setWordHtml(
                ext === 'html' || ext === 'htm'
                  ? txt
                  : `<pre style="white-space:pre-wrap;font-family:CADSans,sans-serif">${txt.replace(/</g, '&lt;')}</pre>`
              );
              setViewMode('edit');
              setLoading(false);
            }
          }
          return;
        }

        if (mode === 'excel') {
          setLoading(true);
          setSheets([]);
          const emptyBundle: WorkbookStyleBundle = { sheets: new Map(), definedNames: {} };
          const [XLSX, styleBundle] = await Promise.all([
            import('xlsx'),
            ext === 'xlsx' ? extractXlsxStyles(ab) : Promise.resolve(emptyBundle),
          ]);

          const wb =
            ext === 'csv'
              ? XLSX.read(new TextDecoder('utf-8', { fatal: false }).decode(bytes), { type: 'string' })
              : XLSX.read(ab, { type: 'array', cellFormula: true, cellStyles: true });

          const mergedNames: Record<string, string> = { ...styleBundle.definedNames };
          // eslint-disable-next-line @typescript-eslint/no-explicit-any
          const sheetJsNames = (wb.Workbook as any)?.Names;
          if (Array.isArray(sheetJsNames)) {
            for (const dn of sheetJsNames) {
              if (dn?.Name && dn?.Ref && !String(dn.Name).startsWith('_xlnm.')) {
                mergedNames[String(dn.Name).trim().toUpperCase()] = String(dn.Ref).trim();
              }
            }
          }
          definedNamesRef.current = mergedNames;

          const rawModels: Omit<SheetModel, 'displayRows'>[] = [];
          // The model evaluates the complete rectangular grid. Refuse an oversized
          // workbook rather than presenting/editing/exporting a silently truncated copy.
          const maxModelCells = 180_000;
          let modelCells = 0;

          for (const name of wb.SheetNames) {
            const ws = wb.Sheets[name];
            const sStyle = styleBundle.sheets.get(name);
            const ref = ws['!ref'] ? XLSX.utils.decode_range(ws['!ref']) : { s: { r: 0, c: 0 }, e: { r: 19, c: 7 } };
            const totalRows = Math.max(20, ref.e.r + 1);
            const totalCols = Math.max(8, ref.e.c + 1);
            modelCells += totalRows * totalCols;
            if (!Number.isSafeInteger(modelCells) || modelCells > maxModelCells) {
              throw new Error(`Trang “${name}” (${totalRows} dòng × ${totalCols} cột) làm sổ vượt giới hạn 180.000 ô để mở an toàn trên thiết bị. Tệp gốc không bị cắt hoặc thay đổi.`);
            }

            const rawRows: string[][] = [];
            const cachedValues: Record<string, string> = {};
            for (let r = 0; r < totalRows; r++) {
              const rRow: string[] = [];
              for (let c = 0; c < totalCols; c++) {
                const addr = XLSX.utils.encode_cell({ r, c });
                const cell = ws[addr];
                let rawStr = '';
                if (cell) {
                  if (cell.f) {
                    rawStr = `=${cell.f}`;
                    if (cell.v !== undefined && cell.v !== null) {
                      cachedValues[`${r},${c}`] = String(cell.v);
                    }
                  } else if (cell.v !== undefined && cell.v !== null) {
                    rawStr = String(cell.v);
                  }
                }
                rRow.push(rawStr);
              }
              rawRows.push(rRow);
            }

            const merges: MergeRange[] = (ws['!merges'] || []).map((m) => ({
              sr: m.s.r,
              sc: m.s.c,
              er: m.e.r,
              ec: m.e.c,
            }));

            const hiddenRows = new Set<number>(sStyle?.hiddenRows || []);
            const hiddenCols = new Set<number>(sStyle?.hiddenCols || []);
            const rowOutlineLevels: Record<number, number> = { ...(sStyle?.rowOutlineLevels || {}) };
            const colOutlineLevels: Record<number, number> = { ...(sStyle?.colOutlineLevels || {}) };
            const rowHeights: Record<number, number> = { ...(sStyle?.rowHeights || {}) };

            // Also merge SheetJS !rows / !cols metadata (supports .xls, .ods, and fallback .xlsx)
            // eslint-disable-next-line @typescript-eslint/no-explicit-any
            const wsRows = ws['!rows'] as any[] | undefined;
            if (Array.isArray(wsRows)) {
              wsRows.forEach((ri, rIdx) => {
                if (!ri || rIdx >= totalRows) return;
                if (ri.hidden) hiddenRows.add(rIdx);
                if (ri.level && ri.level > 0 && !rowOutlineLevels[rIdx]) rowOutlineLevels[rIdx] = Math.min(7, ri.level);
                if (ri.hpx && !rowHeights[rIdx]) rowHeights[rIdx] = Math.max(18, Math.min(260, Math.round(ri.hpx)));
                else if (ri.hpt && !rowHeights[rIdx]) rowHeights[rIdx] = Math.max(18, Math.min(260, Math.round(ri.hpt * 1.333)));
              });
            }

            // eslint-disable-next-line @typescript-eslint/no-explicit-any
            const wsCols = ws['!cols'] as any[] | undefined;
            const colWidths: number[] = Array.from({ length: totalCols }, (_, ci) => {
              const cw = wsCols?.[ci];
              if (cw?.hidden) hiddenCols.add(ci);
              if (cw?.level && cw.level > 0 && !colOutlineLevels[ci]) colOutlineLevels[ci] = Math.min(7, cw.level);
              if (sStyle?.colWidths[ci] !== undefined && sStyle.colWidths[ci] > 0) return sStyle.colWidths[ci];
              if (Number.isFinite(cw?.wpx) && cw.wpx > 0) return Math.max(1, Math.round(cw.wpx));
              if (Number.isFinite(cw?.wch) && cw.wch > 0) return Math.round(cw.wch * 7 + 5);
              return sStyle?.defaultColWidth ?? 96;
            });

            rawModels.push({
              name,
              rawRows,
              cachedValues,
              editedCells: new Set<string>(),
              merges,
              colWidths,
              rowHeights,
              cellStyles: sStyle?.cells || {},
              showGridLines: sStyle?.showGridLines ?? true,
              hiddenRows,
              hiddenCols,
              rowOutlineLevels,
              colOutlineLevels,
              outlineSummaryBelow: sStyle?.outlineSummaryBelow ?? true,
              outlineSummaryRight: sStyle?.outlineSummaryRight ?? true,
              frozenRows: sStyle?.frozenRows ?? 0,
              frozenCols: sStyle?.frozenCols ?? 0,
            });
          }

          const allDisplay = await evaluateWorkbookSheets(rawModels, definedNamesRef.current);
          const evaluatedSheets: SheetModel[] = rawModels.map((m, idx) => ({
            ...m,
            displayRows: allDisplay[idx] || m.rawRows,
          }));

          // Extract embedded images (xl/media/*) & DrawingML shapes/textboxes (xl/drawings/*.xml)
          const foundAssets: EmbeddedAsset[] = [];
          if (ext === 'xlsx') {
            try {
              const JSZip = (await import('jszip')).default;
              const zip = await JSZip.loadAsync(ab);
              const mediaFiles = Object.keys(zip.files).filter((k) => /^xl\/media\/.+\.(png|jpe?g|gif|webp|bmp)$/i.test(k));
              for (const mf of mediaFiles) {
                const blob = await zip.files[mf].async('blob');
                const url = URL.createObjectURL(blob);
                createdUrls.push(url);
                foundAssets.push({ kind: 'image', label: mf.split('/').pop() || 'Ảnh', url });
              }
              const drawingFiles = Object.keys(zip.files).filter((k) => /^xl\/drawings\/drawing\d+\.xml$/i.test(k));
              for (const df of drawingFiles) {
                const xmlText = await zip.files[df].async('text');
                const matches = Array.from(xmlText.matchAll(/<a:t[^>]*>([^<]+)<\/a:t>/g)).map((m) => m[1].trim()).filter(Boolean);
                if (matches.length > 0) {
                  foundAssets.push({ kind: 'shape', label: df.split('/').pop() || 'Shape', text: matches.join(' ') });
                }
              }
            } catch {
              // Non-zip or no drawings
            }
          }

          if (!cancelled) {
            setSheets(
              evaluatedSheets.length > 0
                ? evaluatedSheets
                : [
                    {
                      name: 'Sheet1',
                      rawRows: Array.from({ length: 20 }, () => Array(8).fill('')),
                      displayRows: Array.from({ length: 20 }, () => Array(8).fill('')),
                      cachedValues: {},
                      editedCells: new Set<string>(),
                      merges: [],
                      colWidths: Array(8).fill(96),
                      rowHeights: {},
                      cellStyles: {},
                      showGridLines: true,
                      hiddenRows: new Set<number>(),
                      hiddenCols: new Set<number>(),
                      rowOutlineLevels: {},
                      colOutlineLevels: {},
                      outlineSummaryBelow: true,
                      outlineSummaryRight: true,
                      frozenRows: 0,
                      frozenCols: 0,
                    },
                  ]
            );
            setEmbeddedAssets(foundAssets);
            setActiveSheetIdx(0);
            setLoading(false);
          }
          return;
        }

        // Plain text / Markdown / JSON
        const txt = new TextDecoder('utf-8', { fatal: false }).decode(bytes);
        if (!cancelled) {
          setPlainText(txt);
          setLoading(false);
        }
      } catch (err) {
        if (!cancelled) {
          setError(err instanceof Error ? err.message : `Không thể mở tệp "${fileName}"`);
          setLoading(false);
        }
      }
    })();

    return () => {
      cancelled = true;
      createdUrls.forEach((u) => URL.revokeObjectURL(u));
    };
  }, [bytes, ext, fileName, mode]);

  const execWordFormat = (cmd: string) => {
    document.execCommand(cmd, false);
    if (viewMode === 'edit') editorRef.current?.focus();
  };

  // Helper to update active sheet and asynchronously recalculate formulas (incl. SUBTOTAL 101..111!)
  const mutateActiveSheet = (updater: (sh: SheetModel) => SheetModel, recalc = false) => {
    setSheets((prev) => {
      const nextModels = prev.map((sh, sIdx) => (sIdx === activeSheetIdx ? updater(sh) : sh));
      if (recalc) {
        evaluateWorkbookSheets(nextModels, definedNamesRef.current)
          .then((allDisplay) => {
            setSheets((cur) => cur.map((sh, i) => ({ ...sh, displayRows: allDisplay[i] || sh.displayRows })));
          })
          .catch(() => {});
      }
      return nextModels;
    });
  };

  // Update a cell value and recalculate all Excel formulas across the workbook!
  const updateCell = (r: number, c: number, val: string) => {
    mutateActiveSheet((sh) => {
      const nextRaw = sh.rawRows.map((row, ri) => (ri === r ? row.map((v, ci) => (ci === c ? val : v)) : row));
      const nextDisp = sh.displayRows.map((row, ri) => (ri === r ? row.map((v, ci) => (ci === c ? val : v)) : row));
      const nextEdited = new Set(sh.editedCells);
      nextEdited.add(`${r},${c}`);
      return { ...sh, rawRows: nextRaw, displayRows: nextDisp, editedCells: nextEdited };
    }, true);
  };

  // Hide/Unhide rows & columns (triggers SUBTOTAL 101..111 live recalculation!)
  const hideSelectedRow = () => {
    mutateActiveSheet((sh) => {
      const nextHidden = new Set(sh.hiddenRows);
      nextHidden.add(selectedCell.r);
      return { ...sh, hiddenRows: nextHidden };
    }, true);
  };

  const unhideAllRows = () => {
    mutateActiveSheet((sh) => ({ ...sh, hiddenRows: new Set<number>() }), true);
  };

  const hideSelectedCol = () => {
    mutateActiveSheet((sh) => {
      const nextHidden = new Set(sh.hiddenCols);
      nextHidden.add(selectedCell.c);
      return { ...sh, hiddenCols: nextHidden };
    }, false);
  };

  const unhideAllCols = () => {
    mutateActiveSheet((sh) => ({ ...sh, hiddenCols: new Set<number>() }), false);
  };

  // Collapse / Expand a specific row or column outline group
  const toggleRowGroup = (grp: OutlineGroupRange) => {
    mutateActiveSheet((sh) => {
      const nextHidden = new Set(sh.hiddenRows);
      for (let r = grp.start; r <= grp.end; r++) {
        if (grp.collapsed) nextHidden.delete(r);
        else nextHidden.add(r);
      }
      return { ...sh, hiddenRows: nextHidden };
    }, true);
  };

  const toggleColGroup = (grp: OutlineGroupRange) => {
    mutateActiveSheet((sh) => {
      const nextHidden = new Set(sh.hiddenCols);
      for (let c = grp.start; c <= grp.end; c++) {
        if (grp.collapsed) nextHidden.delete(c);
        else nextHidden.add(c);
      }
      return { ...sh, hiddenCols: nextHidden };
    }, false);
  };

  // Outline level bar (1, 2, 3...): level L shows all rows/cols with outlineLevel < L and collapses >= L
  const applyRowOutlineLevel = (targetLvl: number) => {
    mutateActiveSheet((sh) => {
      const nextHidden = new Set(sh.hiddenRows);
      for (let r = 0; r < sh.rawRows.length; r++) {
        const lvl = sh.rowOutlineLevels[r] || 0;
        if (lvl > 0) {
          if (lvl >= targetLvl) nextHidden.add(r);
          else nextHidden.delete(r);
        }
      }
      return { ...sh, hiddenRows: nextHidden };
    }, true);
  };

  const applyColOutlineLevel = (targetLvl: number) => {
    mutateActiveSheet((sh) => {
      const nextHidden = new Set(sh.hiddenCols);
      const totalC = sh.rawRows[0]?.length || 0;
      for (let c = 0; c < totalC; c++) {
        const lvl = sh.colOutlineLevels[c] || 0;
        if (lvl > 0) {
          if (lvl >= targetLvl) nextHidden.add(c);
          else nextHidden.delete(c);
        }
      }
      return { ...sh, hiddenCols: nextHidden };
    }, false);
  };

  // Group / Ungroup selected row or column interactively
  const toggleGroupSelectedRow = () => {
    mutateActiveSheet((sh) => {
      const nextLevels = { ...sh.rowOutlineLevels };
      const cur = nextLevels[selectedCell.r] || 0;
      if (cur > 0) delete nextLevels[selectedCell.r];
      else nextLevels[selectedCell.r] = 1;
      return { ...sh, rowOutlineLevels: nextLevels };
    }, false);
  };

  const toggleGroupSelectedCol = () => {
    mutateActiveSheet((sh) => {
      const nextLevels = { ...sh.colOutlineLevels };
      const cur = nextLevels[selectedCell.c] || 0;
      if (cur > 0) delete nextLevels[selectedCell.c];
      else nextLevels[selectedCell.c] = 1;
      return { ...sh, colOutlineLevels: nextLevels };
    }, false);
  };

  // Freeze / Unfreeze panes at current selected cell (or Row 1 if at A1)
  const toggleFreezePanes = () => {
    mutateActiveSheet((sh) => {
      if (sh.frozenRows > 0 || sh.frozenCols > 0) {
        return { ...sh, frozenRows: 0, frozenCols: 0 };
      }
      if (selectedCell.r === 0 && selectedCell.c === 0) {
        return { ...sh, frozenRows: 1, frozenCols: 0 };
      }
      return {
        ...sh,
        frozenRows: Math.min(20, selectedCell.r),
        frozenCols: Math.min(10, selectedCell.c),
      };
    }, false);
  };

  // Update active Excel cell visual style (Bold, Italic, Underline, Align, Fill, Color)
  const patchSelectedCellStyle = (updater: (cur: ExcelCellStyle) => ExcelCellStyle) => {
    const key = `${selectedCell.r},${selectedCell.c}`;
    mutateActiveSheet((sh) => ({
      ...sh,
      cellStyles: {
        ...sh.cellStyles,
        [key]: updater(sh.cellStyles[key] || {}),
      },
    }));
  };

  const addExcelRow = () => {
    mutateActiveSheet((sh) => {
      const cols = sh.rawRows[0]?.length || 8;
      return {
        ...sh,
        rawRows: [...sh.rawRows, Array(cols).fill('')],
        displayRows: [...sh.displayRows, Array(cols).fill('')],
      };
    });
  };

  const addExcelCol = () => {
    mutateActiveSheet((sh) => ({
      ...sh,
      rawRows: sh.rawRows.map((row) => [...row, '']),
      displayRows: sh.displayRows.map((row) => [...row, '']),
      colWidths: [...sh.colWidths, 96],
    }));
  };

  const handleSave = async () => {
    try {
      if (mode === 'word') {
        let bodyHtml = editorRef.current?.innerHTML ?? wordHtml;
        let extraStyles = '';
        if (viewMode === 'print' && ext === 'docx' && docxHostRef.current) {
          const styleTags = Array.from(docxHostRef.current.querySelectorAll('style'))
            .map((s) => s.innerHTML)
            .join('\n');
          extraStyles = styleTags;
          const pages = Array.from(docxHostRef.current.querySelectorAll('section.hnl-docx, .hnl-docx-wrapper > section'));
          bodyHtml =
            pages.length > 0
              ? pages.map((p) => `<div style="page-break-after:always">${p.innerHTML}</div>`).join('')
              : docxHostRef.current.innerHTML;
        }
        const docContent = `<!DOCTYPE html><html xmlns:o="urn:schemas-microsoft-com:office:office" xmlns:w="urn:schemas-microsoft-com:office:word" xmlns="http://www.w3.org/TR/REC-html40"><head><meta charset="utf-8"><title>${fileName}</title><style>body{font-family:"Times New Roman",Calibri,Arial,sans-serif;font-size:12pt;line-height:1.5;}${extraStyles}</style></head><body>${bodyHtml}</body></html>`;
        const outName = fileName.replace(/\.(docx|doc|odt|rtf|html|htm)$/i, '') + '_edited.doc';
        saveOrDownloadFile(outName, new TextEncoder().encode(docContent), 'application/msword');
        notifyUser(`Đã lưu ${outName}`);
        return;
      }

      if (mode === 'excel') {
        if (loading || error || sheets.length === 0) return;
        const XLSX = await import('xlsx');
        const wb = XLSX.utils.book_new();
        for (const sh of sheets) {
          const ws: Record<string, unknown> = {};
          const maxR = sh.rawRows.length;
          const maxC = sh.rawRows[0]?.length || 1;
          for (let r = 0; r < maxR; r++) {
            for (let c = 0; c < maxC; c++) {
              const raw = sh.rawRows[r][c];
              if (!raw) continue;
              const addr = XLSX.utils.encode_cell({ r, c });
              if (raw.startsWith('=')) {
                const disp = sh.displayRows[r][c];
                const numVal = Number(disp.replace(/,/g, '').replace(/[^\d.-]/g, ''));
                ws[addr] = Number.isFinite(numVal)
                  ? { t: 'n', f: raw.slice(1), v: numVal }
                  : { t: 's', f: raw.slice(1), v: disp };
              } else if (!Number.isNaN(Number(raw.trim())) && raw.trim() !== '') {
                ws[addr] = { t: 'n', v: Number(raw.trim()) };
              } else {
                ws[addr] = { t: 's', v: raw };
              }
            }
          }
          ws['!ref'] = XLSX.utils.encode_range({ s: { r: 0, c: 0 }, e: { r: maxR - 1, c: maxC - 1 } });
          if (sh.merges.length > 0) {
            ws['!merges'] = sh.merges.map((m) => ({ s: { r: m.sr, c: m.sc }, e: { r: m.er, c: m.ec } }));
          }
          ws['!cols'] = sh.colWidths.map((w, ci) => ({
            wpx: w,
            hidden: sh.hiddenCols.has(ci) || undefined,
            level: sh.colOutlineLevels[ci] || undefined,
          }));
          ws['!rows'] = Array.from({ length: maxR }, (_, ri) => ({
            hpx: sh.rowHeights[ri] || undefined,
            hidden: sh.hiddenRows.has(ri) || undefined,
            level: sh.rowOutlineLevels[ri] || undefined,
          }));
          XLSX.utils.book_append_sheet(wb, ws, sh.name.slice(0, 31));
        }
        const outBuf = XLSX.write(wb, { bookType: 'xlsx', type: 'array' }) as ArrayBuffer;
        const outName = fileName.replace(/\.(xlsx|xls|csv|ods)$/i, '') + '_edited.xlsx';
        saveOrDownloadFile(
          outName,
          new Uint8Array(outBuf),
          'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
        );
        notifyUser(`Đã lưu ${outName}`);
        return;
      }

      const outName = fileName.includes('.') ? fileName.replace(/(\.[^.]+)$/, '_edited$1') : `${fileName}.txt`;
      saveOrDownloadFile(outName, new TextEncoder().encode(plainText), 'text/plain;charset=utf-8');
      notifyUser(`Đã lưu ${outName}`);
    } catch (err) {
      notifyUser(err instanceof Error ? err.message : 'Lỗi lưu tệp');
    }
  };

  const activeSheet = sheets[activeSheetIdx];
  const selectedStyle = activeSheet?.cellStyles[`${selectedCell.r},${selectedCell.c}`] || {};

  // Build fast merge lookup that dynamically adapts spans when rows/columns inside a merge are hidden!
  const mergeMeta = useMemo(() => {
    const spanMap = new Map<string, { rowSpan: number; colSpan: number }>();
    const hiddenSet = new Set<string>();
    if (!activeSheet) return { spanMap, hiddenSet };
    for (const m of activeSheet.merges) {
      let firstVisR = -1;
      let visRows = 0;
      for (let r = m.sr; r <= m.er; r++) {
        if (!activeSheet.hiddenRows.has(r)) {
          if (firstVisR === -1) firstVisR = r;
          visRows++;
        }
      }
      let firstVisC = -1;
      let visCols = 0;
      for (let c = m.sc; c <= m.ec; c++) {
        if (!activeSheet.hiddenCols.has(c)) {
          if (firstVisC === -1) firstVisC = c;
          visCols++;
        }
      }
      if (firstVisR >= 0 && firstVisC >= 0) {
        spanMap.set(`${firstVisR},${firstVisC}`, { rowSpan: visRows, colSpan: visCols });
        for (let r = m.sr; r <= m.er; r++) {
          for (let c = m.sc; c <= m.ec; c++) {
            if (r !== firstVisR || c !== firstVisC) hiddenSet.add(`${r},${c}`);
          }
        }
      }
    }
    return { spanMap, hiddenSet };
  }, [activeSheet]);

  // Compute row/column outline grouping structure & sticky freeze pane pixel offsets
  const outlineMeta = useMemo(() => {
    if (!activeSheet) {
      return {
        rowGroups: computeOutlineGroups({}, 0, new Set(), true),
        colGroups: computeOutlineGroups({}, 0, new Set(), true),
      };
    }
    return {
      rowGroups: computeOutlineGroups(
        activeSheet.rowOutlineLevels,
        activeSheet.rawRows.length,
        activeSheet.hiddenRows,
        activeSheet.outlineSummaryBelow
      ),
      colGroups: computeOutlineGroups(
        activeSheet.colOutlineLevels,
        activeSheet.rawRows[0]?.length || 0,
        activeSheet.hiddenCols,
        activeSheet.outlineSummaryRight
      ),
    };
  }, [activeSheet]);

  const freezeMeta = useMemo(() => {
    const rowTopPx = new Map<number, number>();
    const colLeftPx = new Map<number, number>();
    if (!activeSheet) return { rowTopPx, colLeftPx, lastFrozenRow: -1, lastFrozenCol: -1 };

    const headerH = outlineMeta.colGroups.maxLevel > 0 ? 44 : 24;
    const rowHeaderW = outlineMeta.rowGroups.maxLevel > 0 ? 54 : 40;

    let accTop = headerH;
    let lastFrozenRow = -1;
    for (let r = 0; r < activeSheet.frozenRows && r < activeSheet.rawRows.length; r++) {
      if (activeSheet.hiddenRows.has(r)) continue;
      rowTopPx.set(r, accTop);
      accTop += activeSheet.rowHeights[r] || 24;
      lastFrozenRow = r;
    }

    let accLeft = rowHeaderW;
    let lastFrozenCol = -1;
    const totalCols = activeSheet.rawRows[0]?.length || 0;
    let totalTableWidth = rowHeaderW;
    for (let c = 0; c < totalCols; c++) {
      if (activeSheet.hiddenCols.has(c)) continue;
      const w = activeSheet.colWidths[c] || 96;
      if (w <= 0) continue;
      if (c < activeSheet.frozenCols) {
        colLeftPx.set(c, accLeft);
        accLeft += w;
        lastFrozenCol = c;
      }
      totalTableWidth += w;
    }

    return { rowTopPx, colLeftPx, lastFrozenRow, lastFrozenCol, headerH, rowHeaderW, totalTableWidth };
  }, [activeSheet, outlineMeta]);

  // Compute last non-empty row/col for crisp A4 Print Preview trimming
  const printBounds = useMemo(() => {
    if (!activeSheet) return { maxRow: 10, maxCol: 6 };
    let maxRow = 5;
    let maxCol = 3;
    for (let r = 0; r < activeSheet.rawRows.length; r++) {
      const row = activeSheet.rawRows[r];
      for (let c = 0; c < row.length; c++) {
        if (row[c] || activeSheet.cellStyles[`${r},${c}`]?.bgColor || activeSheet.cellStyles[`${r},${c}`]?.borderBottom) {
          if (r > maxRow) maxRow = r;
          if (c > maxCol) maxCol = c;
        }
      }
    }
    return {
      maxRow: Math.min(activeSheet.rawRows.length - 1, maxRow + 2),
      maxCol: Math.min((activeSheet.rawRows[0]?.length || 1) - 1, maxCol + 1),
    };
  }, [activeSheet]);

  const isPrint = viewMode === 'print';

  return (
    <div className="flex flex-col h-full w-full bg-[#0d1219] text-slate-100 safe-top safe-bottom">
      {/* Top Header */}
      <header className="h-12 px-2 bg-[#141d2b] border-b border-slate-800 flex items-center justify-between gap-1.5 shrink-0">
        <div className="flex items-center gap-1.5 min-w-0">
          <button
            onClick={onBack}
            className="w-9 h-9 rounded-xl bg-slate-800/80 flex items-center justify-center text-slate-200 active:bg-slate-700 shrink-0"
          >
            <ArrowLeft className="w-4 h-4" />
          </button>
          <div className="min-w-0">
            <div className="text-xs font-bold truncate flex items-center gap-1.5">
              {mode === 'excel' ? (
                <FileSpreadsheet className="w-3.5 h-3.5 text-emerald-400 shrink-0" />
              ) : (
                <FileText className="w-3.5 h-3.5 text-sky-400 shrink-0" />
              )}
              <span className="truncate">{fileName}</span>
            </div>
            <div className="text-[10px] text-slate-400">
              {mode === 'word'
                ? isPrint
                  ? `Word · In A4 (Chỉnh sửa trực tiếp) · ${Math.round(zoom * 100)}%`
                  : `Word · Bố cục giản lược · ${Math.round(zoom * 100)}%`
                : mode === 'excel'
                  ? isPrint
                    ? `Excel · Xem in A4 (Sửa trực tiếp) · ${Math.round(zoom * 100)}%`
                    : `Bảng tính Excel · ${Math.round(zoom * 100)}%`
                  : mode === 'slides'
                    ? `Trình chiếu · Slide ${activeSlideIdx + 1}/${slides.length || 1} · ${Math.round(zoom * 100)}%`
                    : 'Soạn thảo văn bản'}
            </div>
          </div>
        </div>

        <div className="flex items-center gap-1 shrink-0">
          {(mode === 'word' || mode === 'excel') && (
            <button
              onClick={() => {
                setInlineEditingCell(null);
                setViewMode((v) => (v === 'print' ? 'edit' : 'print'));
              }}
              className={`px-2 h-8 rounded-lg text-[11px] font-semibold flex items-center gap-1 ${
                isPrint ? 'bg-sky-600 text-white' : 'bg-slate-800 text-slate-200'
              }`}
              title="Chuyển đổi Bố cục in A4 / Chế độ chuẩn"
            >
              {isPrint ? <Edit3 className="w-3.5 h-3.5" /> : <Printer className="w-3.5 h-3.5" />}
              {mode === 'word' ? (isPrint ? 'Giản lược' : 'Bố cục in') : isPrint ? 'Lưới Excel' : 'Xem in A4'}
            </button>
          )}

          {mode === 'excel' && embeddedAssets.length > 0 && (
            <button
              onClick={() => setAssetsModalOpen(true)}
              className="px-2 h-8 rounded-lg bg-indigo-600/30 border border-indigo-400/40 text-indigo-200 text-[11px] font-semibold flex items-center gap-1"
            >
              <ImageIcon className="w-3.5 h-3.5" /> {embeddedAssets.length}
            </button>
          )}

          <button
            onClick={handleSave}
            className="px-2.5 h-8 rounded-lg bg-emerald-600 text-white text-[11px] font-semibold flex items-center gap-1 active:bg-emerald-500"
          >
            <Download className="w-3.5 h-3.5" /> Lưu
          </button>
        </div>
      </header>

      {/* Word Formatting Toolbar — ACTIVE IN BOTH A4 PRINT LAYOUT & SIMPLE EDIT MODE! */}
      {mode === 'word' && !loading && !error && (
        <div className="px-2 py-1.5 bg-[#101824] border-b border-slate-800 flex items-center gap-1 overflow-x-auto no-scrollbar shrink-0">
          <button
            onMouseDown={(e) => e.preventDefault()}
            onClick={() => execWordFormat('bold')}
            className="w-8 h-8 rounded-lg bg-slate-800 active:bg-sky-600 flex items-center justify-center"
            title="In đậm"
          >
            <Bold className="w-3.5 h-3.5" />
          </button>
          <button
            onMouseDown={(e) => e.preventDefault()}
            onClick={() => execWordFormat('italic')}
            className="w-8 h-8 rounded-lg bg-slate-800 active:bg-sky-600 flex items-center justify-center"
            title="In nghiêng"
          >
            <Italic className="w-3.5 h-3.5" />
          </button>
          <button
            onMouseDown={(e) => e.preventDefault()}
            onClick={() => execWordFormat('underline')}
            className="w-8 h-8 rounded-lg bg-slate-800 active:bg-sky-600 flex items-center justify-center"
            title="Gạch chân"
          >
            <Underline className="w-3.5 h-3.5" />
          </button>
          <div className="w-px h-5 bg-slate-700 mx-1" />
          <button
            onMouseDown={(e) => e.preventDefault()}
            onClick={() => execWordFormat('justifyLeft')}
            className="w-8 h-8 rounded-lg bg-slate-800 active:bg-sky-600 flex items-center justify-center"
            title="Căn trái"
          >
            <AlignLeft className="w-3.5 h-3.5" />
          </button>
          <button
            onMouseDown={(e) => e.preventDefault()}
            onClick={() => execWordFormat('justifyCenter')}
            className="w-8 h-8 rounded-lg bg-slate-800 active:bg-sky-600 flex items-center justify-center"
            title="Căn giữa"
          >
            <AlignCenter className="w-3.5 h-3.5" />
          </button>
          <button
            onMouseDown={(e) => e.preventDefault()}
            onClick={() => execWordFormat('justifyRight')}
            className="w-8 h-8 rounded-lg bg-slate-800 active:bg-sky-600 flex items-center justify-center"
            title="Căn phải"
          >
            <AlignRight className="w-3.5 h-3.5" />
          </button>
          <button
            onMouseDown={(e) => e.preventDefault()}
            onClick={() => execWordFormat('insertUnorderedList')}
            className="w-8 h-8 rounded-lg bg-slate-800 active:bg-sky-600 flex items-center justify-center"
            title="Danh sách"
          >
            <List className="w-3.5 h-3.5" />
          </button>
          {isPrint && (
            <span className="ml-auto pl-2 text-[10px] text-sky-400 whitespace-nowrap">
              Chạm vào trang A4 để sửa
            </span>
          )}
        </div>
      )}

      {/* Excel Formula Bar & Formatting Ribbon — ACTIVE IN BOTH NORMAL & PRINT PREVIEW MODES! */}
      {mode === 'excel' && activeSheet && !loading && !error && (
        <div className="bg-[#101824] border-b border-slate-800 shrink-0">
          {/* Row 1: Address + fx Formula Input */}
          <div className="px-2 py-1.5 flex items-center gap-1.5">
            <span className="px-2 py-1 rounded bg-emerald-600/20 border border-emerald-500/40 text-[11px] font-bold text-emerald-300 tabular-nums shrink-0">
              {colIndexToLetter(selectedCell.c)}
              {selectedCell.r + 1}
            </span>
            <span className="text-[11px] font-serif italic text-slate-400 shrink-0">fx</span>
            <input
              data-testid="excel-formula-input"
              value={activeSheet.rawRows[selectedCell.r]?.[selectedCell.c] ?? ''}
              onChange={(e) => updateCell(selectedCell.r, selectedCell.c, e.target.value)}
              placeholder="Giá trị hoặc công thức (=SUM, =IF, =VLOOKUP)..."
              className="flex-1 min-w-0 px-2.5 py-1 rounded-lg bg-slate-900 border border-slate-700 text-xs text-white outline-none focus:border-emerald-500 font-mono"
            />
          </div>

          {/* Row 2: Compact Desktop Excel Formatting Controls + Row/Col Add + Search */}
          <div className="px-2 pb-1.5 flex items-center gap-1 overflow-x-auto no-scrollbar">
            <button
              onClick={() => patchSelectedCellStyle((s) => ({ ...s, bold: !s.bold }))}
              className={`w-7 h-7 rounded-md flex items-center justify-center shrink-0 ${
                selectedStyle.bold ? 'bg-emerald-600 text-white' : 'bg-slate-800 text-slate-300'
              }`}
              title="In đậm ô"
            >
              <Bold className="w-3.5 h-3.5" />
            </button>
            <button
              onClick={() => patchSelectedCellStyle((s) => ({ ...s, italic: !s.italic }))}
              className={`w-7 h-7 rounded-md flex items-center justify-center shrink-0 ${
                selectedStyle.italic ? 'bg-emerald-600 text-white' : 'bg-slate-800 text-slate-300'
              }`}
              title="In nghiêng ô"
            >
              <Italic className="w-3.5 h-3.5" />
            </button>
            <button
              onClick={() => patchSelectedCellStyle((s) => ({ ...s, underline: !s.underline }))}
              className={`w-7 h-7 rounded-md flex items-center justify-center shrink-0 ${
                selectedStyle.underline ? 'bg-emerald-600 text-white' : 'bg-slate-800 text-slate-300'
              }`}
              title="Gạch chân ô"
            >
              <Underline className="w-3.5 h-3.5" />
            </button>

            <div className="w-px h-4 bg-slate-700 mx-0.5 shrink-0" />

            <button
              onClick={() => patchSelectedCellStyle((s) => ({ ...s, align: 'left' }))}
              className={`w-7 h-7 rounded-md flex items-center justify-center shrink-0 ${
                selectedStyle.align === 'left' ? 'bg-sky-600 text-white' : 'bg-slate-800 text-slate-300'
              }`}
              title="Căn trái"
            >
              <AlignLeft className="w-3.5 h-3.5" />
            </button>
            <button
              onClick={() => patchSelectedCellStyle((s) => ({ ...s, align: 'center' }))}
              className={`w-7 h-7 rounded-md flex items-center justify-center shrink-0 ${
                selectedStyle.align === 'center' ? 'bg-sky-600 text-white' : 'bg-slate-800 text-slate-300'
              }`}
              title="Căn giữa"
            >
              <AlignCenter className="w-3.5 h-3.5" />
            </button>
            <button
              onClick={() => patchSelectedCellStyle((s) => ({ ...s, align: 'right' }))}
              className={`w-7 h-7 rounded-md flex items-center justify-center shrink-0 ${
                selectedStyle.align === 'right' ? 'bg-sky-600 text-white' : 'bg-slate-800 text-slate-300'
              }`}
              title="Căn phải"
            >
              <AlignRight className="w-3.5 h-3.5" />
            </button>

            <button
              onClick={() =>
                patchSelectedCellStyle((s) => {
                  const idx = EXCEL_FILL_PRESETS.indexOf(s.bgColor || '');
                  const next = EXCEL_FILL_PRESETS[(idx + 1) % EXCEL_FILL_PRESETS.length];
                  return { ...s, bgColor: next || undefined };
                })
              }
              className="w-7 h-7 rounded-md bg-slate-800 text-slate-200 flex items-center justify-center shrink-0 relative"
              title="Đổi màu nền ô"
            >
              <PaintBucket className="w-3.5 h-3.5" />
              <span
                className="absolute bottom-0.5 inset-x-1 h-1 rounded-full"
                style={{ backgroundColor: selectedStyle.bgColor || '#FFFFFF' }}
              />
            </button>

            <button
              onClick={() =>
                patchSelectedCellStyle((s) => {
                  const idx = EXCEL_TEXT_PRESETS.indexOf(s.color || '#111827');
                  const next = EXCEL_TEXT_PRESETS[(idx + 1) % EXCEL_TEXT_PRESETS.length];
                  return { ...s, color: next };
                })
              }
              className="w-7 h-7 rounded-md bg-slate-800 text-slate-200 flex items-center justify-center shrink-0 relative"
              title="Đổi màu chữ ô"
            >
              <Type className="w-3.5 h-3.5" />
              <span
                className="absolute bottom-0.5 inset-x-1 h-1 rounded-full"
                style={{ backgroundColor: selectedStyle.color || '#111827' }}
              />
            </button>

            <div className="w-px h-4 bg-slate-700 mx-0.5 shrink-0" />

            <button
              data-testid="excel-freeze-btn"
              onClick={toggleFreezePanes}
              className={`px-2 h-7 rounded-md text-[10px] font-semibold flex items-center gap-1 shrink-0 ${
                activeSheet.frozenRows > 0 || activeSheet.frozenCols > 0
                  ? 'bg-sky-600 text-white'
                  : 'bg-slate-800 text-slate-200'
              }`}
              title="Cố định dòng/cột đến ô đang chọn (hoặc bỏ cố định)"
            >
              <Snowflake className="w-3 h-3" />
              {activeSheet.frozenRows > 0 || activeSheet.frozenCols > 0
                ? `Cố định ${activeSheet.frozenRows}D·${activeSheet.frozenCols}C`
                : 'Cố định'}
            </button>

            <button
              data-testid="excel-hide-row-btn"
              onClick={hideSelectedRow}
              className="px-2 h-7 rounded-md bg-slate-800 text-[10px] font-semibold text-slate-200 flex items-center gap-1 shrink-0"
              title="Ẩn dòng đang chọn"
            >
              <EyeOff className="w-3 h-3" /> Ẩn dòng
            </button>

            <button
              data-testid="excel-hide-col-btn"
              onClick={hideSelectedCol}
              className="px-2 h-7 rounded-md bg-slate-800 text-[10px] font-semibold text-slate-200 flex items-center gap-1 shrink-0"
              title="Ẩn cột đang chọn"
            >
              <EyeOff className="w-3 h-3" /> Ẩn cột
            </button>

            <button
              data-testid="excel-group-row-btn"
              onClick={toggleGroupSelectedRow}
              className={`px-2 h-7 rounded-md text-[10px] font-semibold flex items-center gap-1 shrink-0 ${
                activeSheet.rowOutlineLevels[selectedCell.r]
                  ? 'bg-amber-600 text-white'
                  : 'bg-slate-800 text-slate-200'
              }`}
              title="Nhóm / Bỏ nhóm dòng đang chọn"
            >
              {activeSheet.rowOutlineLevels[selectedCell.r] ? (
                <FolderMinus className="w-3 h-3" />
              ) : (
                <FolderPlus className="w-3 h-3" />
              )}
              Nhóm D
            </button>

            <button
              data-testid="excel-group-col-btn"
              onClick={toggleGroupSelectedCol}
              className={`px-2 h-7 rounded-md text-[10px] font-semibold flex items-center gap-1 shrink-0 ${
                activeSheet.colOutlineLevels[selectedCell.c]
                  ? 'bg-amber-600 text-white'
                  : 'bg-slate-800 text-slate-200'
              }`}
              title="Nhóm / Bỏ nhóm cột đang chọn"
            >
              {activeSheet.colOutlineLevels[selectedCell.c] ? (
                <FolderMinus className="w-3 h-3" />
              ) : (
                <FolderPlus className="w-3 h-3" />
              )}
              Nhóm C
            </button>

            <div className="w-px h-4 bg-slate-700 mx-0.5 shrink-0" />

            <button
              onClick={addExcelRow}
              className="px-2 h-7 rounded-md bg-slate-800 text-[10px] font-semibold text-slate-200 flex items-center gap-0.5 shrink-0"
            >
              <Plus className="w-3 h-3" /> Dòng
            </button>
            <button
              onClick={addExcelCol}
              className="px-2 h-7 rounded-md bg-slate-800 text-[10px] font-semibold text-slate-200 flex items-center gap-0.5 shrink-0"
            >
              <Plus className="w-3 h-3" /> Cột
            </button>

            <div className="ml-1 flex items-center gap-1 px-2 h-7 rounded-md bg-slate-900 border border-slate-700/80 min-w-[110px]">
              <Search className="w-3 h-3 text-slate-500 shrink-0" />
              <input
                value={searchQuery}
                onChange={(e) => setSearchQuery(e.target.value)}
                placeholder="Tìm ô..."
                className="w-24 bg-transparent text-[11px] text-slate-200 outline-none"
              />
            </div>
          </div>

          {/* Row 3 (conditional): Outline Group Level Strip & Hidden Rows/Cols Unhide Pills */}
          {(outlineMeta.rowGroups.maxLevel > 0 ||
            outlineMeta.colGroups.maxLevel > 0 ||
            activeSheet.hiddenRows.size > 0 ||
            activeSheet.hiddenCols.size > 0) && (
            <div className="px-2 pb-1.5 flex items-center gap-1.5 overflow-x-auto no-scrollbar border-t border-slate-800/80 pt-1">
              {outlineMeta.rowGroups.maxLevel > 0 && (
                <div className="flex items-center gap-1 shrink-0">
                  <span className="text-[10px] text-slate-400 font-semibold">Nhóm dòng:</span>
                  {Array.from({ length: outlineMeta.rowGroups.maxLevel + 1 }, (_, i) => i + 1).map((lvl) => (
                    <button
                      key={`rl-${lvl}`}
                      data-testid={`outline-row-lvl-${lvl}`}
                      onClick={() => applyRowOutlineLevel(lvl)}
                      className="w-5 h-5 rounded bg-slate-800 border border-slate-600 text-[10px] font-bold text-sky-300 active:bg-sky-600 active:text-white flex items-center justify-center"
                      title={lvl === 1 ? 'Thu gọn tất cả nhóm dòng' : `Mở đến cấp ${lvl}`}
                    >
                      {lvl}
                    </button>
                  ))}
                </div>
              )}

              {outlineMeta.colGroups.maxLevel > 0 && (
                <div className="flex items-center gap-1 shrink-0">
                  <span className="text-[10px] text-slate-400 font-semibold">Nhóm cột:</span>
                  {Array.from({ length: outlineMeta.colGroups.maxLevel + 1 }, (_, i) => i + 1).map((lvl) => (
                    <button
                      key={`cl-${lvl}`}
                      data-testid={`outline-col-lvl-${lvl}`}
                      onClick={() => applyColOutlineLevel(lvl)}
                      className="w-5 h-5 rounded bg-slate-800 border border-slate-600 text-[10px] font-bold text-amber-300 active:bg-amber-600 active:text-white flex items-center justify-center"
                      title={lvl === 1 ? 'Thu gọn tất cả nhóm cột' : `Mở đến cấp ${lvl}`}
                    >
                      {lvl}
                    </button>
                  ))}
                </div>
              )}

              {activeSheet.hiddenRows.size > 0 && (
                <button
                  data-testid="excel-unhide-rows-btn"
                  onClick={unhideAllRows}
                  className="px-2 h-5 rounded-full bg-amber-500/20 border border-amber-500/40 text-amber-300 text-[10px] font-semibold flex items-center gap-1 shrink-0"
                >
                  <Eye className="w-3 h-3" /> Hiện {activeSheet.hiddenRows.size} dòng ẩn
                </button>
              )}

              {activeSheet.hiddenCols.size > 0 && (
                <button
                  data-testid="excel-unhide-cols-btn"
                  onClick={unhideAllCols}
                  className="px-2 h-5 rounded-full bg-amber-500/20 border border-amber-500/40 text-amber-300 text-[10px] font-semibold flex items-center gap-1 shrink-0"
                >
                  <Eye className="w-3 h-3" /> Hiện {activeSheet.hiddenCols.size} cột ẩn
                </button>
              )}
            </div>
          )}
        </div>
      )}

      {/* Main Content */}
      <div ref={docxViewportRef} className="relative flex-1 overflow-auto bg-[#161e2b] office-selectable">
        {error ? (
          <div className="p-6 text-center text-xs text-rose-400">{error}</div>
        ) : mode === 'word' ? (
          isPrint && ext === 'docx' ? (
            <div className="min-h-full w-full overflow-auto p-2 flex justify-center bg-[#334155]">
              <div
                style={{
                  transform: `scale(${wordFitScale * zoom})`,
                  transformOrigin: 'top center',
                  width: '820px',
                }}
              >
                <div ref={docxHostRef} className="bg-transparent" />
              </div>
              {loading && (
                <div className="fixed top-24 left-1/2 -translate-x-1/2 px-3 py-1 rounded-full bg-slate-900/90 border border-slate-700 text-xs text-sky-300">
                  Đang dựng bố cục in A4...
                </div>
              )}
            </div>
          ) : (
            <div className="p-3 sm:p-6 flex justify-center">
              <div
                ref={editorRef}
                contentEditable
                suppressContentEditableWarning
                dangerouslySetInnerHTML={{ __html: wordHtml }}
                style={{ fontSize: `${Math.round(14 * zoom)}px` }}
                className="w-full max-w-3xl min-h-[75vh] bg-white text-slate-900 rounded-xl shadow-xl p-5 sm:p-8 leading-relaxed outline-none"
              />
            </div>
          )
        ) : mode === 'excel' && activeSheet ? (
          loading ? (
            <div className="h-full flex items-center justify-center text-xs text-slate-400">
              Đang đọc định dạng Excel & tính công thức...
            </div>
          ) : (
            <div className="h-full flex flex-col">
              {/* Desktop-grade Light Spreadsheet Surface (Normal with Sticky Freeze Panes & Editable A4 Print Preview) */}
              <div
                data-testid="excel-scroll-container"
                className={`flex-1 overflow-auto ${
                  isPrint ? 'p-3 sm:p-5 bg-[#475569]' : 'bg-[#F8FAFC]'
                }`}
              >
                <div
                  style={
                    isPrint
                      ? { transform: `scale(${zoom})`, transformOrigin: 'top left' }
                      : ({ zoom } as React.CSSProperties)
                  }
                  className={
                    isPrint
                      ? 'inline-block bg-white text-[#111827] p-5 rounded shadow-2xl border border-slate-300 min-w-[794px]'
                      : 'inline-block min-w-full bg-white text-[#111827]'
                  }
                >
                  {isPrint && (
                    <div className="mb-3 pb-1.5 border-b border-slate-300 flex items-center justify-between text-[11px] text-slate-600">
                      <span className="font-bold text-slate-900">
                        {fileName} — {activeSheet.name}
                      </span>
                      <span className="text-[10px] text-emerald-700 font-semibold">
                        Trang in A4 · Chạm ô để chỉnh sửa trực tiếp
                      </span>
                    </div>
                  )}

                  <table
                    data-testid="excel-sheet-table"
                    style={{
                      width: !isPrint && freezeMeta.totalTableWidth ? `${freezeMeta.totalTableWidth}px` : undefined,
                      borderCollapse: isPrint ? 'collapse' : 'separate',
                      borderSpacing: 0,
                      tableLayout: 'fixed',
                      fontFamily: 'Calibri, "Segoe UI", CADSans, Arial, sans-serif',
                    }}
                    className="text-[12px] text-[#111827] bg-white"
                  >
                    <colgroup>
                      {!isPrint && (
                        <col style={{ width: `${freezeMeta.rowHeaderW || 40}px` }} />
                      )}
                      {(activeSheet.rawRows[0] || []).map((_, cIdx) => {
                        if (isPrint && cIdx > printBounds.maxCol) return null;
                        if (activeSheet.hiddenCols.has(cIdx)) return null;
                        const w = activeSheet.colWidths[cIdx] ?? 96;
                        if (w <= 0) return null;
                        return <col key={cIdx} style={{ width: `${w}px` }} />;
                      })}
                    </colgroup>

                    {!isPrint && (
                      <thead>
                        {/* Column Outline Group (+/-) Strip */}
                        {outlineMeta.colGroups.maxLevel > 0 && (
                          <tr style={{ height: '20px' }}>
                            <th
                              style={{
                                position: 'sticky',
                                top: 0,
                                left: 0,
                                zIndex: 42,
                                backgroundColor: '#E2E8F0',
                                borderRight: '1px solid #CBD5E1',
                                borderBottom: '1px solid #CBD5E1',
                              }}
                            />
                            {(activeSheet.rawRows[0] || []).map((_, cIdx) => {
                              if (activeSheet.hiddenCols.has(cIdx)) return null;
                              const summaryGrps = outlineMeta.colGroups.bySummary.get(cIdx);
                              const colLvl = activeSheet.colOutlineLevels[cIdx] || 0;
                              const stickyLeft = freezeMeta.colLeftPx.get(cIdx);
                              return (
                                <th
                                  key={`cog-${cIdx}`}
                                  style={{
                                    position: 'sticky',
                                    top: 0,
                                    left: stickyLeft,
                                    zIndex: stickyLeft !== undefined ? 36 : 26,
                                    backgroundColor: '#F8FAFC',
                                    borderRight: '1px solid #E2E8F0',
                                    borderBottom: '1px solid #CBD5E1',
                                  }}
                                  className="h-5 px-0.5 text-center align-middle select-none"
                                >
                                  {summaryGrps && summaryGrps.length > 0 ? (
                                    <div className="flex items-center justify-center gap-0.5">
                                      {summaryGrps.map((grp) => (
                                        <button
                                          key={`cg-${grp.level}-${grp.start}`}
                                          data-testid={`col-group-toggle-${grp.start}-${grp.end}`}
                                          onClick={() => toggleColGroup(grp)}
                                          className="w-4 h-4 rounded border border-slate-500 bg-white text-[11px] font-bold leading-none text-slate-800 hover:bg-sky-100 flex items-center justify-center"
                                          title={grp.collapsed ? 'Mở rộng nhóm cột' : 'Thu gọn nhóm cột'}
                                        >
                                          {grp.collapsed ? '+' : '−'}
                                        </button>
                                      ))}
                                    </div>
                                  ) : colLvl > 0 ? (
                                    <div className="mx-auto w-full h-0.5 bg-sky-400/70 rounded" />
                                  ) : null}
                                </th>
                              );
                            })}
                          </tr>
                        )}

                        {/* Column Letters Header Row (A, B, C...) */}
                        <tr style={{ height: '24px' }}>
                          <th
                            style={{
                              position: 'sticky',
                              top: outlineMeta.colGroups.maxLevel > 0 ? 20 : 0,
                              left: 0,
                              zIndex: 40,
                              backgroundColor: '#E2E8F0',
                              borderRight: '1px solid #CBD5E1',
                              borderBottom: '1px solid #CBD5E1',
                              color: '#475569',
                            }}
                            className="h-6 text-[10px] font-bold text-center select-none"
                          >
                            ◢
                          </th>
                          {(activeSheet.rawRows[0] || []).map((_, cIdx) => {
                            if (activeSheet.hiddenCols.has(cIdx)) return null;
                            const w = activeSheet.colWidths[cIdx] ?? 96;
                            if (w <= 0) return null;
                            const isColActive = selectedCell.c === cIdx;
                            const hasHiddenBefore = cIdx > 0 && activeSheet.hiddenCols.has(cIdx - 1);
                            const hasHiddenAfter = activeSheet.hiddenCols.has(cIdx + 1);
                            const stickyLeft = freezeMeta.colLeftPx.get(cIdx);
                            const isFreezeEdgeCol = cIdx === freezeMeta.lastFrozenCol;
                            return (
                              <th
                                key={cIdx}
                                data-col-header={colIndexToLetter(cIdx)}
                                onClick={() => setSelectedCell((prev) => ({ r: prev.r, c: cIdx }))}
                                style={{
                                  position: 'sticky',
                                  top: outlineMeta.colGroups.maxLevel > 0 ? 20 : 0,
                                  left: stickyLeft,
                                  zIndex: stickyLeft !== undefined ? 34 : 25,
                                  backgroundColor: isColActive ? '#DCFCE7' : '#F1F5F9',
                                  color: isColActive ? '#15803D' : '#334155',
                                  borderLeft: hasHiddenBefore ? '3px double #D97706' : undefined,
                                  borderRight: isFreezeEdgeCol
                                    ? '2px solid #0284C7'
                                    : hasHiddenAfter
                                      ? '3px double #D97706'
                                      : '1px solid #CBD5E1',
                                  borderBottom: isColActive ? '2px solid #16A34A' : '1px solid #CBD5E1',
                                }}
                                className="h-6 px-1 text-[11px] font-semibold text-center select-none cursor-pointer"
                              >
                                {colIndexToLetter(cIdx)}
                              </th>
                            );
                          })}
                        </tr>
                      </thead>
                    )}

                    <tbody>
                      {activeSheet.displayRows.map((row, rIdx) => {
                        if (activeSheet.hiddenRows.has(rIdx)) return null;
                        if (
                          searchQuery.trim() &&
                          !row.some((cell) => cell.toLowerCase().includes(searchQuery.trim().toLowerCase()))
                        ) {
                          return null;
                        }
                        if (isPrint && rIdx > printBounds.maxRow) return null;

                        const isRowActive = selectedCell.r === rIdx;
                        const rowHeight = activeSheet.rowHeights[rIdx] || 24;
                        const rowTopSticky = !isPrint ? freezeMeta.rowTopPx.get(rIdx) : undefined;
                        const isFrozenRow = rowTopSticky !== undefined;
                        const isFreezeEdgeRow = !isPrint && rIdx === freezeMeta.lastFrozenRow;
                        const hasHiddenAbove = rIdx > 0 && activeSheet.hiddenRows.has(rIdx - 1);
                        const hasHiddenBelow = activeSheet.hiddenRows.has(rIdx + 1);
                        const rowSummaryGrps = outlineMeta.rowGroups.bySummary.get(rIdx);
                        const rowOutlineLvl = activeSheet.rowOutlineLevels[rIdx] || 0;

                        return (
                          <tr key={rIdx} data-row-index={rIdx + 1} style={{ height: `${rowHeight}px` }}>
                            {!isPrint && (
                              <td
                                onClick={() => setSelectedCell((prev) => ({ r: rIdx, c: prev.c }))}
                                style={{
                                  position: 'sticky',
                                  left: 0,
                                  top: rowTopSticky,
                                  zIndex: isFrozenRow ? 32 : 20,
                                  backgroundColor: isRowActive ? '#DCFCE7' : '#F1F5F9',
                                  color: isRowActive ? '#15803D' : '#475569',
                                  borderTop: hasHiddenAbove ? '3px double #D97706' : undefined,
                                  borderBottom: isFreezeEdgeRow
                                    ? '2px solid #0284C7'
                                    : hasHiddenBelow
                                      ? '3px double #D97706'
                                      : '1px solid #CBD5E1',
                                  borderRight: isRowActive ? '2px solid #16A34A' : '1px solid #CBD5E1',
                                }}
                                className="text-center text-[10px] font-semibold select-none px-1 cursor-pointer"
                              >
                                <div className="flex items-center justify-center gap-0.5">
                                  {rowSummaryGrps && rowSummaryGrps.length > 0 ? (
                                    rowSummaryGrps.map((grp) => (
                                      <button
                                        key={`rg-${grp.level}-${grp.start}`}
                                        data-testid={`row-group-toggle-${grp.start}-${grp.end}`}
                                        onClick={(e) => {
                                          e.stopPropagation();
                                          toggleRowGroup(grp);
                                        }}
                                        className="w-4 h-4 rounded border border-slate-500 bg-white text-[11px] font-bold leading-none text-slate-800 hover:bg-sky-100 flex items-center justify-center shrink-0"
                                        title={grp.collapsed ? 'Mở rộng nhóm dòng' : 'Thu gọn nhóm dòng'}
                                      >
                                        {grp.collapsed ? '+' : '−'}
                                      </button>
                                    ))
                                  ) : rowOutlineLvl > 0 ? (
                                    <span
                                      className="inline-block w-1 h-3 rounded-full bg-sky-500/70 shrink-0"
                                      title={`Nhóm cấp ${rowOutlineLvl}`}
                                    />
                                  ) : null}
                                  <span>{rIdx + 1}</span>
                                </div>
                              </td>
                            )}

                            {row.map((val, cIdx) => {
                              if (isPrint && cIdx > printBounds.maxCol) return null;
                              if (activeSheet.hiddenCols.has(cIdx)) return null;
                              if ((activeSheet.colWidths[cIdx] ?? 96) <= 0) return null;
                              const key = `${rIdx},${cIdx}`;
                              if (mergeMeta.hiddenSet.has(key)) return null;
                              const span = mergeMeta.spanMap.get(key);
                              const st = activeSheet.cellStyles[key] || {};
                              const isSel = selectedCell.r === rIdx && selectedCell.c === cIdx;
                              const isInlineEdit =
                                inlineEditingCell?.r === rIdx && inlineEditingCell?.c === cIdx;

                              const rawVal = activeSheet.rawRows[rIdx]?.[cIdx] ?? '';
                              const isNumeric =
                                rawVal !== '' &&
                                (rawVal.startsWith('=')
                                  ? /^[-+]?(\([\d,.\s₫$€%]+\)|[\d,.\s₫$€%]+)$/.test(val.trim())
                                  : !Number.isNaN(Number(rawVal.trim())));

                              const defaultGridBorder =
                                activeSheet.showGridLines || !isPrint
                                  ? '1px solid #E2E8F0'
                                  : '1px solid transparent';

                              const colLeftSticky = !isPrint ? freezeMeta.colLeftPx.get(cIdx) : undefined;
                              const isFrozenCol = colLeftSticky !== undefined;
                              const isFreezeEdgeCol = !isPrint && cIdx === freezeMeta.lastFrozenCol;
                              const isStickyCell = isFrozenRow || isFrozenCol;
                              const stickyZ =
                                isFrozenRow && isFrozenCol ? 28 : isFrozenRow ? 18 : isFrozenCol ? 15 : isSel ? 2 : undefined;

                              const cellInlineStyle: React.CSSProperties = {
                                backgroundColor: st.bgColor || '#FFFFFF',
                                color: st.color || '#111827',
                                fontWeight: st.bold ? 700 : 400,
                                fontStyle: st.italic ? 'italic' : 'normal',
                                textDecoration: [
                                  st.underline ? 'underline' : '',
                                  st.strike ? 'line-through' : '',
                                ]
                                  .filter(Boolean)
                                  .join(' ') || undefined,
                                fontSize: st.fontSize ? `${Math.max(9, Math.min(28, st.fontSize))}pt` : '10.5pt',
                                fontFamily: st.fontFamily
                                  ? `"${st.fontFamily}", Calibri, CADSans, Arial, sans-serif`
                                  : undefined,
                                textAlign: st.align || (isNumeric ? 'right' : 'left'),
                                verticalAlign: st.vAlign || 'middle',
                                whiteSpace: st.wrapText ? 'pre-wrap' : 'nowrap',
                                wordBreak: st.wrapText ? 'break-word' : undefined,
                                overflow: st.wrapText ? 'visible' : 'hidden',
                                textOverflow: st.wrapText ? undefined : 'ellipsis',
                                borderTop: st.borderTop || (isPrint ? defaultGridBorder : undefined),
                                borderRight: isFreezeEdgeCol ? '2px solid #0284C7' : st.borderRight || defaultGridBorder,
                                borderBottom: isFreezeEdgeRow ? '2px solid #0284C7' : st.borderBottom || defaultGridBorder,
                                borderLeft: st.borderLeft || (isPrint ? defaultGridBorder : undefined),
                                outline: isSel ? '2px solid #16A34A' : undefined,
                                outlineOffset: isSel ? '-2px' : undefined,
                                position: isStickyCell ? 'sticky' : isSel ? 'relative' : undefined,
                                top: rowTopSticky,
                                left: colLeftSticky,
                                zIndex: stickyZ,
                                padding: '2px 6px',
                                cursor: 'cell',
                              };

                              return (
                                <td
                                  key={cIdx}
                                  data-cell={`${colIndexToLetter(cIdx)}${rIdx + 1}`}
                                  data-frozen={isStickyCell ? 'true' : undefined}
                                  rowSpan={span?.rowSpan}
                                  colSpan={span?.colSpan}
                                  style={cellInlineStyle}
                                  onClick={() => {
                                    if (isSel) {
                                      setInlineEditingCell({ r: rIdx, c: cIdx });
                                    } else {
                                      setInlineEditingCell(null);
                                      setSelectedCell({ r: rIdx, c: cIdx });
                                    }
                                  }}
                                  onDoubleClick={() => {
                                    setSelectedCell({ r: rIdx, c: cIdx });
                                    setInlineEditingCell({ r: rIdx, c: cIdx });
                                  }}
                                >
                                  {isInlineEdit ? (
                                    <input
                                      autoFocus
                                      data-testid="excel-inline-input"
                                      value={rawVal}
                                      onChange={(e) => updateCell(rIdx, cIdx, e.target.value)}
                                      onBlur={() => setInlineEditingCell(null)}
                                      onKeyDown={(e) => {
                                        if (e.key === 'Enter' || e.key === 'Escape') {
                                          setInlineEditingCell(null);
                                        }
                                      }}
                                      style={{
                                        color: st.color || '#111827',
                                        textAlign: st.align || (isNumeric ? 'right' : 'left'),
                                      }}
                                      className="w-full h-full bg-white/95 outline-none text-[12px] font-mono px-0.5"
                                    />
                                  ) : (
                                    val
                                  )}
                                </td>
                              );
                            })}
                          </tr>
                        );
                      })}
                    </tbody>
                  </table>

                  {/* Embedded images & shapes inline in Print Preview */}
                  {isPrint && embeddedAssets.length > 0 && (
                    <div className="mt-4 pt-3 border-t border-slate-300 space-y-2">
                      <div className="text-[11px] font-bold text-slate-700">Hình ảnh & Shape đính kèm</div>
                      <div className="flex flex-wrap gap-3">
                        {embeddedAssets.map((a, idx) =>
                          a.kind === 'image' && a.url ? (
                            <img
                              key={idx}
                              src={a.url}
                              alt={a.label}
                              className="max-h-56 rounded border border-slate-300 object-contain"
                            />
                          ) : (
                            <div
                              key={idx}
                              className="p-2 rounded border border-slate-300 bg-slate-50 text-xs text-slate-800 max-w-xs"
                            >
                              {a.text}
                            </div>
                          )
                        )}
                      </div>
                    </div>
                  )}
                </div>
              </div>

              {/* Sheet tabs (Excel desktop-style bottom tabs) */}
              <div className="px-2 py-1.5 bg-[#141d2b] border-t border-slate-800 flex items-center gap-1 overflow-x-auto no-scrollbar shrink-0">
                {sheets.map((sh, idx) => (
                  <button
                    key={sh.name + idx}
                    onClick={() => {
                      setActiveSheetIdx(idx);
                      setSelectedCell({ r: 0, c: 0 });
                      setInlineEditingCell(null);
                    }}
                    className={`px-3 py-1 rounded-lg text-[11px] font-semibold shrink-0 ${
                      idx === activeSheetIdx
                        ? 'bg-white text-emerald-700 shadow font-bold'
                        : 'bg-slate-800 text-slate-300'
                    }`}
                  >
                    {sh.name}
                  </button>
                ))}
              </div>
            </div>
          )
        ) : mode === 'slides' ? (
          loading ? (
            <div className="h-full flex items-center justify-center text-xs text-slate-400">
              Đang đọc trang chiếu...
            </div>
          ) : slides.length === 0 ? (
            <div className="p-8 text-center text-xs text-slate-400">
              Không tìm thấy trang chiếu nào trong tệp này.
            </div>
          ) : (
            <div className="h-full flex flex-col">
              <div className="flex-1 overflow-auto p-3 flex items-start justify-center">
                <div
                  style={{ transform: `scale(${zoom})`, transformOrigin: 'top center' }}
                  className="w-full max-w-2xl bg-white text-slate-900 rounded-xl shadow-2xl p-5 sm:p-7 space-y-3"
                >
                  <div className="text-[11px] font-semibold text-sky-600 uppercase tracking-wider">
                    Slide {slides[activeSlideIdx].index} / {slides.length}
                  </div>
                  <h2 className="text-lg font-bold text-slate-900 leading-snug">
                    {slides[activeSlideIdx].title}
                  </h2>
                  {slides[activeSlideIdx].texts.length > 0 && (
                    <div className="space-y-2 text-sm text-slate-700 leading-relaxed">
                      {slides[activeSlideIdx].texts.map((line, li) => (
                        <p key={li} className="m-0">
                          {line}
                        </p>
                      ))}
                    </div>
                  )}
                  {slides[activeSlideIdx].images.length > 0 && (
                    <div className="pt-2 flex flex-wrap gap-3">
                      {slides[activeSlideIdx].images.map((src, ii) => (
                        <img
                          key={ii}
                          src={src}
                          alt={`Slide img ${ii + 1}`}
                          className="max-h-72 rounded border border-slate-200 object-contain"
                        />
                      ))}
                    </div>
                  )}
                </div>
              </div>
              <div className="px-2 py-2 bg-[#141d2b] border-t border-slate-800 flex items-center gap-1.5 overflow-x-auto no-scrollbar shrink-0">
                {slides.map((sl, idx) => (
                  <button
                    key={sl.index}
                    onClick={() => setActiveSlideIdx(idx)}
                    className={`px-3 py-1.5 rounded-lg text-[11px] font-semibold shrink-0 ${
                      idx === activeSlideIdx ? 'bg-sky-600 text-white' : 'bg-slate-800 text-slate-300'
                    }`}
                  >
                    Slide {sl.index}
                  </button>
                ))}
              </div>
            </div>
          )
        ) : (
          <textarea
            value={plainText}
            onChange={(e) => setPlainText(e.target.value)}
            style={{ fontSize: `${Math.round(13 * zoom)}px` }}
            className="w-full h-full p-4 bg-[#0f1622] text-slate-100 font-mono leading-relaxed outline-none resize-none"
          />
        )}

        {/* Floating Zoom +/- / Reset Controls */}
        <div className="fixed right-3 bottom-14 z-30 flex flex-col gap-1.5">
          <button
            onClick={() => setZoom((z) => Math.min(3.0, Number((z + 0.2).toFixed(2))))}
            className="w-9 h-9 rounded-xl bg-slate-900/90 border border-slate-700 flex items-center justify-center text-slate-200 shadow-lg"
            title="Phóng to"
          >
            <ZoomIn className="w-4 h-4" />
          </button>
          <button
            onClick={() => setZoom(1)}
            className="w-9 h-9 rounded-xl bg-slate-900/90 border border-slate-700 flex items-center justify-center text-sky-400 text-[10px] font-bold shadow-lg"
            title="Vừa màn hình (100%)"
          >
            <Maximize2 className="w-3.5 h-3.5" />
          </button>
          <button
            onClick={() => setZoom((z) => Math.max(0.45, Number((z - 0.2).toFixed(2))))}
            className="w-9 h-9 rounded-xl bg-slate-900/90 border border-slate-700 flex items-center justify-center text-slate-200 shadow-lg"
            title="Thu nhỏ"
          >
            <ZoomOut className="w-4 h-4" />
          </button>
        </div>
      </div>

      {/* Embedded Images & Shapes Modal (Excel) */}
      {assetsModalOpen && (
        <div className="fixed inset-0 z-50 bg-black/75 flex items-end sm:items-center justify-center p-3">
          <div className="w-full max-w-md max-h-[78vh] bg-[#161f2c] border border-slate-700 rounded-2xl flex flex-col overflow-hidden">
            <div className="px-4 py-3 border-b border-slate-800 flex items-center justify-between">
              <div className="text-sm font-bold flex items-center gap-2">
                <ImageIcon className="w-4 h-4 text-indigo-400" /> Ảnh & Shape trong bảng tính ({embeddedAssets.length})
              </div>
              <button onClick={() => setAssetsModalOpen(false)} className="p-1 text-slate-400">
                <X className="w-4 h-4" />
              </button>
            </div>
            <div className="flex-1 overflow-y-auto p-3 space-y-3">
              {embeddedAssets.map((a, idx) => (
                <div key={idx} className="rounded-xl bg-slate-900/80 border border-slate-800 p-2.5 space-y-1.5">
                  <div className="text-[11px] font-semibold text-slate-400">{a.label}</div>
                  {a.kind === 'image' && a.url ? (
                    <img src={a.url} alt={a.label} className="w-full max-h-64 object-contain rounded bg-white" />
                  ) : (
                    <div className="text-xs text-slate-100 whitespace-pre-wrap">{a.text}</div>
                  )}
                </div>
              ))}
            </div>
          </div>
        </div>
      )}
    </div>
  );
};
