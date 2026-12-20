import JSZip, { type JSZipObject } from 'jszip';

const MiB = 1024 * 1024;
const MAX_ARCHIVE = 32 * MiB;
const MAX_WORKSHEET_XML = 20 * MiB;
const MAX_SUPPORT_XML = 16 * MiB;
const SAFE_NORMAL_XML = 24 * MiB;
export const XLSX_GRID_CAP = 180_000;
const REL = 'http://schemas.openxmlformats.org/officeDocument/2006/relationships';
const X = 'http://schemas.openxmlformats.org/spreadsheetml/2006/main';
const W = 'xl/workbook.xml';
const WR = 'xl/_rels/workbook.xml.rels';

const declared = (file?: JSZipObject) =>
  (file as (JSZipObject & { _data?: { uncompressedSize?: number } }) | undefined)?._data?.uncompressedSize ?? NaN;
const validSize = (n: number, max: number) => Number.isSafeInteger(n) && n >= 0 && n <= max;
const reject = (message: string): never => { throw new Error(message); };

interface ZipByteStream {
  on(event: 'data', listener: (chunk: Uint8Array) => void): ZipByteStream;
  on(event: 'error', listener: (error: unknown) => void): ZipByteStream;
  on(event: 'end', listener: () => void): ZipByteStream;
  pause(): ZipByteStream;
  resume(): ZipByteStream;
}
function byteStream(file: JSZipObject): ZipByteStream {
  const source = file as JSZipObject & { internalStream?: (output: 'uint8array') => ZipByteStream };
  if (typeof source.internalStream !== 'function') return reject('Phiên bản bộ đọc không hỗ trợ XLSX dung lượng lớn.');
  return source.internalStream('uint8array');
}

function boundedBytes(file: JSZipObject | null, max: number, signal?: AbortSignal): Promise<Uint8Array> {
  if (!file || !validSize(declared(file), max)) return Promise.reject(new Error('Thành phần XLSX quá lớn hoặc thiếu kích thước.'));
  if (signal?.aborted) return Promise.reject(new Error('Đã chuyển trang tính.'));
  const expected = declared(file);
  return new Promise((resolve, rejectPromise) => {
    const chunks: Uint8Array[] = [];
    let actual = 0;
    const stream = byteStream(file);
    const clear = () => signal?.removeEventListener('abort', abort);
    const abort = () => {
      stream.pause(); chunks.length = 0; clear();
      rejectPromise(new Error('Đã chuyển trang tính.'));
    };
    signal?.addEventListener('abort', abort, {once:true});
    stream.on('data', (chunk: Uint8Array) => {
      actual += chunk.length;
      if (actual > max || actual > expected) {
        stream.pause(); chunks.length = 0; clear();
        rejectPromise(new Error('Kích thước thực của thành phần XLSX vượt giới hạn.'));
      } else chunks.push(chunk);
    });
    stream.on('error', error => { clear();rejectPromise(error); });
    stream.on('end', () => {
      clear();
      if (actual !== expected) { rejectPromise(new Error('Thành phần XLSX không đủ dữ liệu.')); return; }
      const merged = new Uint8Array(actual);
      let position = 0;
      for (const chunk of chunks) { merged.set(chunk, position); position += chunk.length; }
      resolve(merged);
    });
    stream.resume();
  });
}

function dimensionsPrefix(file: JSZipObject): Promise<Uint8Array> {
  return new Promise((resolve, rejectPromise) => {
    const header = new Uint8Array(65_536);
    let pending = 0;
    let resolved = false;
    const stream = byteStream(file);
    const done = () => {
      if (resolved) return;
      resolved = true;
      resolve(header.subarray(0,pending));
    };
    stream.on('data', (chunk: Uint8Array) => {
      if (resolved) return;
      const kept = chunk.subarray(0, header.length-pending);
      header.set(kept,pending);pending += kept.byteLength;
      if (pending === header.length) { stream.pause(); done(); }
    });
    stream.on('error', rejectPromise);
    stream.on('end',done);
    stream.resume();
  });
}
function xml(bytes: Uint8Array) {
  const source = new TextDecoder('utf-8', { fatal: true }).decode(bytes);
  if (/<!DOCTYPE/i.test(source)) reject('XML XLSX không được hỗ trợ.');
  const doc = new DOMParser().parseFromString(source,'application/xml');
  if (doc.getElementsByTagName('parsererror').length) reject('XML XLSX không hợp lệ.');
  return doc;
}
function worksheetPath(target: string) {
  const path = target.startsWith('/') ? target.slice(1) : 'xl/' + target.replace(/^\.\//, '');
  if (!/^xl\/worksheets\/(?:[A-Za-z0-9_.-]+\/)*[A-Za-z0-9_.-]+\.xml$/.test(path) ||
      path.split('/').some(part=>part==='.'||part==='..')) reject('Đường dẫn trang tính XLSX không được hỗ trợ.');
  return path;
}
function extent(sheetXml: Uint8Array): {rows:number;columns:number} | null {
  // Opening dimension is near the worksheet header; unknown dimensions are lazy, never assumed safe.
  const header = new TextDecoder().decode(sheetXml.subarray(0, 65_536));
  const dim = /<(?:[\w.-]+:)?dimension\b[^>]*\bref\s*=\s*["'](?:\$?[A-Z]{1,3}\$?[1-9]\d{0,6}:)?\$?([A-Z]{1,3})\$?([1-9]\d{0,6})["']/i.exec(header);
  if (!dim) return null;
  const columns = Array.from(dim[1].toUpperCase()).reduce((n,c) => n * 26 + c.charCodeAt(0)-64, 0);
  return {rows: Math.max(20, Number(dim[2])), columns: Math.max(8, columns)};
}
export async function inspectXlsx(bytes: Uint8Array) {
  if (!validSize(bytes.byteLength, MAX_ARCHIVE)) reject('Tệp XLSX vượt giới hạn 32 MiB để xem an toàn trên thiết bị.');
  const archive = await JSZip.loadAsync(bytes);
  const workbook = await boundedBytes(archive.file(W), MiB);
  const rels = await boundedBytes(archive.file(WR), MiB);
  const relationship = new Map(Array.from(xml(rels).getElementsByTagNameNS('*','Relationship')).map(el=>[el.getAttribute('Id'),el]));
  const pages = new Map<string,string>();
  for (const sheet of Array.from(xml(workbook).getElementsByTagNameNS(X,'sheet'))) {
    const name = sheet.getAttribute('name') || '';
    const link = relationship.get(sheet.getAttributeNS(REL,'id'));
    if (!link || link.getAttribute('TargetMode') === 'External' || link.getAttribute('Type') !== REL + '/worksheet') continue;
    const path = worksheetPath(link.getAttribute('Target') || '');
    if (!name || pages.has(name) || !archive.file(path)) reject('Danh sách trang tính XLSX không hợp lệ.');
    pages.set(name,path);
  }
  if (pages.size === 0 || pages.size > 500) reject('Không tìm thấy danh sách trang tính XLSX phù hợp.');
  const contents = '[Content_Types].xml';
  const supportPaths = new Set([contents,'_rels/.rels','xl/styles.xml','xl/sharedStrings.xml','xl/theme/theme1.xml']);
  for (const part of Array.from(xml(await boundedBytes(archive.file(contents), MiB)).getElementsByTagNameNS('*','Override'))) {
    const type = part.getAttribute('ContentType') || '';
    if (!/\.(styles|sharedStrings|theme|sheetMetadata|person|people)\+xml$/i.test(type)) continue;
    const path = (part.getAttribute('PartName') || '').replace(/^\//,'');
    if (!/^xl\/(?:[A-Za-z0-9_.-]+\/)*[A-Za-z0-9_.-]+\.xml$/.test(path) ||
        path.split('/').some(piece=>piece==='.'||piece==='..') || !archive.file(path)) {
      reject('Thành phần định dạng XLSX không được hỗ trợ.');
    }
    supportPaths.add(path);
  }
  let supportTotal = 0;
  for (const path of supportPaths) {
    const file = archive.file(path);
    if (!file) continue;
    supportTotal += declared(file);
    if (!validSize(supportTotal, MAX_SUPPORT_XML)) reject('Định dạng hoặc chữ dùng chung của XLSX quá lớn để xem.');
  }
  // Fast conservative route: do not decompress the whole workbook to classify a large archive.
  const files = Object.values(archive.files).filter(entry=>!entry.dir);
  if (files.length > 2500) reject('XLSX có quá nhiều thành phần để xem an toàn.');
  let normal = files.every(entry=>validSize(declared(entry),SAFE_NORMAL_XML)) &&
    files.reduce((total,e)=>total+declared(e),0) <= SAFE_NORMAL_XML;
  if (normal) {
    let cells = 0;
    for (const path of pages.values()) {
      const entry = archive.file(path);
      if (!entry || !validSize(declared(entry),MAX_WORKSHEET_XML)) {normal=false;break;}
      const range = extent(await dimensionsPrefix(entry));
      if (!range || !validSize(cells += range.rows * range.columns, XLSX_GRID_CAP)) {normal = false;break;}
    }
  }
  return { normal, names:[...pages.keys()], async boundedNormal() {
    if (!normal) return reject('Sổ tính cần mở từng trang.');
    const view = new JSZip();
    for (const entry of files) view.file(entry.name, await boundedBytes(entry,SAFE_NORMAL_XML));
    return view.generateAsync({type:'arraybuffer', compression:'STORE'});
  }, async single(name:string, signal?:AbortSignal) {
    const path = pages.get(name);
    if (!path) return reject('Không tìm thấy trang tính.');
    const sheetXml = await boundedBytes(archive.file(path), MAX_WORKSHEET_XML, signal);
    const range = extent(sheetXml);
    if (range && !validSize(range.rows * range.columns, XLSX_GRID_CAP)) {
      reject(`Trang “${name}” (${range.rows} dòng × ${range.columns} cột) vượt giới hạn 180.000 ô để xem. Không cắt trang hoặc sửa tệp gốc.`);
    }
    const view = new JSZip();
    view.file(W,workbook);view.file(WR,rels);view.file(path,sheetXml);
    for (const support of supportPaths) {
      const file=archive.file(support);
      if (file) view.file(support,await boundedBytes(file,MAX_SUPPORT_XML,signal));
    }
    return view.generateAsync({type:'uint8array', compression:'STORE'});
  }};
}
