import JSZip from 'jszip';

export interface XlsxCellEdit { row: number; column: number; raw: string }
export interface XlsxSheetEdits { name: string; edits: readonly XlsxCellEdit[] }
const S = 'http://schemas.openxmlformats.org/spreadsheetml/2006/main';
const R = 'http://schemas.openxmlformats.org/officeDocument/2006/relationships';
const XML = 'http://www.w3.org/XML/1998/namespace';
const fail = (reason: string): never => { throw new Error(reason); };

function address(row: number, column: number) {
  if (!Number.isInteger(row) || row < 0 || row >= 1048576 ||
      !Number.isInteger(column) || column < 0 || column >= 16384) fail('Tọa độ ô Excel không hợp lệ.');
  let letters = '';
  for (let n = column + 1; n; n = Math.floor((n - 1) / 26))
    letters = String.fromCharCode(65 + (n - 1) % 26) + letters;
  return letters + (row + 1);
}
function coordinates(value: string): [number, number] {
  const parts = /^([A-Z]{1,3})([1-9]\d{0,6})$/.exec(value);
  if (!parts) return fail('Địa chỉ ô trong tệp Excel không được hỗ trợ.');
  let column = 0;
  for (const c of parts[1]) column = column * 26 + c.charCodeAt(0) - 64;
  return [Number(parts[2]) - 1, column - 1];
}
function inside(row: number, column: number, ref: string) {
  const [a, b = a] = ref.split(':');
  const [r1, c1] = coordinates(a);
  const [r2, c2] = coordinates(b);
  return row >= r1 && row <= r2 && column >= c1 && column <= c2;
}
const children = (parent: Element, name: string) =>
  Array.from(parent.childNodes).filter((x): x is Element => x.nodeType === 1).filter(x => x.namespaceURI === S && x.localName === name);

export async function saveEditedXlsx(original: Uint8Array, changes: readonly XlsxSheetEdits[]): Promise<Uint8Array> {
  if (!changes.some(sheet => sheet.edits.length)) return original.slice();
  const zip = await JSZip.loadAsync(original);
  if (Object.keys(zip.files).some(name => name.toLowerCase().startsWith('_xmlsignatures/'))) fail('Không sửa tệp Excel đã ký số.');
  const parser = new DOMParser();
  const serializer = new XMLSerializer();
  const load = async (name: string) => {
    const data = zip.file(name);
    if (!data) return fail('Thiếu thành phần bắt buộc trong tệp Excel.');
    const value = await data.async('string');
    if (/<!DOCTYPE/i.test(value)) return fail('XML Excel không được hỗ trợ.');
    const doc = parser.parseFromString(value, 'application/xml');
    if (doc.getElementsByTagName('parsererror').length) return fail('XML Excel không hợp lệ.');
    return doc;
  };
  const wbPath = 'xl/workbook.xml';
  const book = await load(wbPath);
  if (book.documentElement.namespaceURI !== S) fail('Chỉ hỗ trợ XLSX chuẩn OOXML thông thường.');
  const rels = await load('xl/_rels/workbook.xml.rels');
  const relationships = new Map(Array.from(rels.getElementsByTagNameNS('*', 'Relationship')).map(el => [el.getAttribute('Id'), el]));
  const hasCalcChain = Array.from(relationships.values()).some(el => el.getAttribute('Type')?.endsWith('/calcChain'));
  const seenPaths = new Set<string>();
  for (const sheet of changes) {
    if (!sheet.edits.length) continue;
    const matched = Array.from(book.getElementsByTagNameNS(S, 'sheet')).filter(el => el.getAttribute('name') === sheet.name);
    const relationship = matched.length === 1 ? relationships.get(matched[0].getAttributeNS(R, 'id')) : undefined;
    const target = relationship?.getAttribute('Target') || '';
    if (!relationship || relationship.getAttribute('TargetMode') === 'External' ||
        relationship.getAttribute('Type') !== R + '/worksheet' ||
        !/^(?:\/xl\/|\.\/)?worksheets\/[A-Za-z0-9_.-]+\.xml$/.test(target)) fail('Không xác định được sheet Excel an toàn.');
    const path = target.startsWith('/') ? target.slice(1) : 'xl/' + target.replace(/^\.\//, '');
    if (seenPaths.has(path)) fail('Danh sách sheet Excel bị lặp.');
    seenPaths.add(path);
    const doc = await load(path);
    const root = doc.documentElement;
    if (root.namespaceURI !== S || root.localName !== 'worksheet' || children(root, 'sheetProtection').length) fail('Không hỗ trợ chỉnh sheet được bảo vệ.');
    const data = children(root, 'sheetData')[0] ?? fail('Thiếu bảng ô Excel.');
    const dimension = children(root, 'dimension')[0]?.getAttribute('ref') || '';
    const rows = new Map(children(data, 'row').map(el => [el.getAttribute('r'), el]));
    const barred = Array.from(root.getElementsByTagNameNS(S, 'mergeCell')).map(el => el.getAttribute('ref') || '');
    for (const f of Array.from(root.getElementsByTagNameNS(S, 'f'))) {
      const type = f.getAttribute('t');
      if (type && type !== 'normal' && f.getAttribute('ref')) barred.push(f.getAttribute('ref')!);
    }
    const seen = new Set<string>();
    for (const { row, column, raw } of sheet.edits) {
      const a = address(row, column);
      if (seen.has(a)) fail('Ô Excel xuất hiện nhiều lần trong lượt lưu.');
      seen.add(a);
      if (barred.some(range => inside(row, column, range))) fail('Không hỗ trợ sửa ô gộp hoặc vùng công thức đặc biệt: ' + a);
      if (!dimension || !inside(row, column, dimension)) fail('Không hỗ trợ mở rộng phạm vi sheet: ' + a);
      if (/[\x00-\x08\x0B\x0C\x0E-\x1F\uFFFE\uFFFF]|[\uD800-\uDFFF]/u.test(raw) || raw.length > 32767) fail('Nội dung ô Excel không hợp lệ: ' + a);
      let rowElement = rows.get(String(row + 1));
      if (!rowElement) {
        rowElement = doc.createElementNS(S, 'row');
        rowElement.setAttribute('r', String(row + 1));
        const next = children(data, 'row').find(el => Number(el.getAttribute('r')) > row + 1);
        data.insertBefore(rowElement, next || null);
        rows.set(String(row + 1), rowElement);
      }
      const rowCells = children(rowElement, 'c');
      let cell = rowCells.find(el => el.getAttribute('r') === a);
      const oldFormula = cell && children(cell, 'f')[0];
      const preserveText = !oldFormula && ["s", "inlineStr", "str"].includes(cell?.getAttribute("t") || "");
      if (cell?.hasAttribute('cm') || cell?.hasAttribute('vm') ||
          (oldFormula && oldFormula.getAttribute('t') && oldFormula.getAttribute('t') !== 'normal') ||
          (hasCalcChain && (oldFormula || !preserveText && raw.startsWith('=')))) fail('Công thức hoặc kiểu ô đặc biệt chưa được hỗ trợ: ' + a);
      if (!cell && raw === '') continue;
      if (!cell) {
        cell = doc.createElementNS(S, 'c');
        cell.setAttribute('r', a);
        const next = rowCells.find(el => coordinates(el.getAttribute('r') || '')[1] > column);
        rowElement.insertBefore(cell, next || null);
      }
      for (const child of Array.from(cell.childNodes).filter((x): x is Element => x.nodeType === 1)) {
        if (child.namespaceURI !== S || !['f', 'v', 'is'].includes(child.localName)) fail('Ô có nội dung mở rộng chưa được hỗ trợ: ' + a);
        cell.removeChild(child);
      }
      cell.removeAttribute('t');
      const add = (parent: Element, name: string, value?: string) => {
        const element = doc.createElementNS(S, name);
        if (value !== undefined) element.textContent = value;
        parent.appendChild(element);
        return element;
      };
      if (!preserveText && raw.startsWith('=')) {
        if (raw.length < 2 || /^=[{]/.test(raw)) fail('Công thức Excel không hợp lệ: ' + a);
        add(cell, 'f', raw.slice(1)); // Don't write guessed caches from formatted display values.
      } else if (!preserveText && /^-?(?:0|[1-9]\d*)(?:\.\d+)?$/.test(raw) && raw.replace(/[^0-9]/g, '').length <= 15) {
        add(cell, 'v', raw);
      } else if (raw !== '') {
        cell.setAttribute('t', 'inlineStr');
        const value = add(add(cell, 'is'), 't', raw.replace(/_(x[0-9a-f]{4}_)/gi, '_x005F_$1'));
        value.setAttributeNS(XML, 'xml:space', 'preserve');
      }
    }
    zip.file(path, serializer.serializeToString(doc));
  }
  let calc = children(book.documentElement, 'calcPr')[0];
  if (!calc) {
    calc = book.createElementNS(S, 'calcPr');
    const after = ['oleSize','customWorkbookViews','pivotCaches','smartTagPr','smartTagTypes','webPublishing','fileRecoveryPr','webPublishObjects','extLst'];
    book.documentElement.insertBefore(calc, Array.from(book.documentElement.childNodes).filter((x): x is Element => x.nodeType === 1).find(el => after.includes(el.localName)) || null);
  }
  calc.setAttribute('fullCalcOnLoad', '1');
  calc.setAttribute('forceFullCalc', '1');
  zip.file(wbPath, serializer.serializeToString(book));
  return zip.generateAsync({ type: 'uint8array', compression: 'DEFLATE' });
}
