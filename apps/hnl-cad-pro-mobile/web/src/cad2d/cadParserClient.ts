import type { CadDocument } from './types';
import { isLargeCadInput, shouldReleaseCadWorker } from './cadWorkerPolicy';

let activeWorker: Worker | null = null;
let nextReqId = 1;
let warmedUp = false;

function getOrCreateWorker(): Worker | null {
  if (typeof Worker === 'undefined') return null;
  if (!activeWorker) {
    try {
      activeWorker = new Worker(new URL('./cadParser.worker.ts', import.meta.url), {
        type: 'module',
      });
    } catch {
      return null;
    }
  }
  return activeWorker;
}

export function terminateCadParserWorker() {
  if (activeWorker) {
    activeWorker.terminate();
    activeWorker = null;
    warmedUp = false;
  }
}

/**
 * Quietly pre-compile LibreDWG WASM inside the background Worker during idle time
 * so the first DWG file opens ~1 second faster without slowing app startup.
 */
export function prewarmCadWorker() {
  if (warmedUp) return;
  const worker = getOrCreateWorker();
  if (!worker) return;
  warmedUp = true;
  try {
    worker.postMessage({ type: 'warmup' });
  } catch {
    warmedUp = false;
  }
}

async function parseOnMainThread(
  bytes: Uint8Array,
  fileName: string,
  forceDwg?: boolean,
  onProgress?: (percent: number, label: string) => void
): Promise<CadDocument> {
  onProgress?.(12, 'Đang mở bản vẽ...');
  const ext = (fileName.split('.').pop() || '').toLowerCase();
  const headerAscii = new TextDecoder().decode(bytes.subarray(0, 24));
  if (forceDwg || ext === 'dwg' || headerAscii.startsWith('AC10')) {
    const { parseDwgBytes } = await import('./dwgLoader');
    return parseDwgBytes(bytes, fileName, false, onProgress);
  }
  if (headerAscii.startsWith('AutoCAD Binary DXF')) {
    const { parseDwgBytes } = await import('./dwgLoader');
    return parseDwgBytes(bytes, fileName, true, onProgress);
  }
  onProgress?.(45, 'Đang đọc dữ liệu...');
  const { parseDxfString } = await import('./dxfParser');
  const text = new TextDecoder('utf-8', { fatal: false }).decode(bytes);
  onProgress?.(78, 'Đang dựng hình...');
  return parseDxfString(text, fileName);
}

/**
 * Parse DWG/DXF off the main UI thread using a dedicated Web Worker with zero-copy ArrayBuffer transfer.
 * Reports real percentage progress, supports AbortSignal cancellation, and falls back seamlessly.
 */
export async function parseCadFileOffThread(
  bytes: Uint8Array,
  fileName: string,
  options?: {
    forceDwg?: boolean;
    signal?: AbortSignal;
    onProgress?: (percent: number, label: string) => void;
  }
): Promise<CadDocument> {
  if (options?.signal?.aborted) {
    throw new DOMException('Aborted', 'AbortError');
  }

  const large = isLargeCadInput(bytes.byteLength);
  const worker = getOrCreateWorker();
  if (!worker) {
    if (large) throw new Error('Không thể khởi tạo bộ đọc nền cho bản vẽ lớn. Vui lòng mở lại tệp.');
    return parseOnMainThread(bytes, fileName, options?.forceDwg, options?.onProgress);
  }

  const transferBuffer = bytes.slice().buffer;
  const reqId = nextReqId++;

  return new Promise<CadDocument>((resolve, reject) => {
    const cleanup = () => {
      worker.removeEventListener('message', onMessage);
      worker.removeEventListener('error', onError);
      options?.signal?.removeEventListener('abort', onAbort);
    };

    const releaseWorker = () => {
      if (activeWorker === worker) terminateCadParserWorker();
    };
    const onAbort = () => {
      cleanup();
      releaseWorker();
      reject(new DOMException('Đã hủy mở tệp', 'AbortError'));
    };

    const onMessage = (
      ev: MessageEvent<
        | { type: 'progress'; id: number; percent: number; label: string }
        | { type?: 'result'; id: number; ok: boolean; doc?: CadDocument; error?: string }
      >
    ) => {
      const data = ev.data;
      if (!data || data.id !== reqId) return;
      if (data.type === 'progress') {
        options?.onProgress?.(data.percent, data.label);
        return;
      }
      cleanup();
      if (data.ok && data.doc) {
        const totalEntities = data.doc.layouts?.reduce((n,l)=>n+l.entities.length,0) ?? data.doc.entities.length;
        if (shouldReleaseCadWorker(bytes.byteLength,totalEntities)) releaseWorker();
        options?.onProgress?.(100, 'Hoàn tất');
        resolve(data.doc);
      } else {
        // A failed parser can retain a large or inconsistent WASM heap.
        releaseWorker();
        reject(new Error(data.error || `Không thể mở tệp "${fileName}"`));
      }
    };

    const onError = () => {
      cleanup();
      releaseWorker();
      if (large) {
        reject(new Error('Bộ đọc nền không đủ tài nguyên hoặc gặp lỗi khi mở bản vẽ lớn. Vui lòng đóng các tệp khác và thử lại.'));
        return;
      }
      parseOnMainThread(bytes, fileName, options?.forceDwg, options?.onProgress).then(resolve, reject);
    };

    worker.addEventListener('message', onMessage);
    worker.addEventListener('error', onError);
    options?.signal?.addEventListener('abort', onAbort, { once: true });

    try {
      worker.postMessage(
        { type: 'parse', id: reqId, fileName, buffer: transferBuffer, forceDwg: options?.forceDwg },
        [transferBuffer]
      );
    } catch {
      cleanup();
      releaseWorker();
      if (large) {
        reject(new Error('Không chuyển được bản vẽ lớn vào bộ đọc nền. Vui lòng mở lại tệp.'));
        return;
      }
      parseOnMainThread(bytes, fileName, options?.forceDwg, options?.onProgress).then(resolve, reject);
    }
  });
}
