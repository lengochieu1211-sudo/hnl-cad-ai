/// <reference lib="webworker" />
import type { CadDocument } from './types';

type WorkerRequest =
  | { type: 'warmup' }
  | {
      type?: 'parse';
      id: number;
      fileName: string;
      buffer: ArrayBuffer;
      forceDwg?: boolean;
    };

type WorkerResponse =
  | { type: 'progress'; id: number; percent: number; label: string }
  | { type: 'result'; id: number; ok: boolean; doc?: CadDocument; error?: string };

const ctx: DedicatedWorkerGlobalScope = self as unknown as DedicatedWorkerGlobalScope;

ctx.onmessage = async (ev: MessageEvent<WorkerRequest>) => {
  const msg = ev.data;
  if (!msg) return;

  if (msg.type === 'warmup') {
    try {
      const { prewarmLibreDwg } = await import('./dwgLoader');
      await prewarmLibreDwg();
    } catch {
      // Ignore background warmup errors
    }
    return;
  }

  const { id, fileName, buffer, forceDwg } = msg;
  const emitProgress = (percent: number, label: string) => {
    const p: WorkerResponse = { type: 'progress', id, percent, label };
    ctx.postMessage(p);
  };

  try {
    emitProgress(10, 'Đang mở bản vẽ...');
    const bytes = new Uint8Array(buffer);
    const ext = (fileName.split('.').pop() || '').toLowerCase();
    const headerAscii = new TextDecoder().decode(bytes.subarray(0, 24));

    let doc: CadDocument;
    if (forceDwg || ext === 'dwg' || headerAscii.startsWith('AC10')) {
      const { parseDwgBytes } = await import('./dwgLoader');
      doc = await parseDwgBytes(bytes, fileName, false, emitProgress);
    } else if (headerAscii.startsWith('AutoCAD Binary DXF')) {
      const { parseDwgBytes } = await import('./dwgLoader');
      doc = await parseDwgBytes(bytes, fileName, true, emitProgress);
    } else {
      emitProgress(35, 'Đang đọc dữ liệu...');
      const { parseDxfString } = await import('./dxfParser');
      const text = new TextDecoder('utf-8', { fatal: false }).decode(bytes);
      emitProgress(65, 'Đang dựng hình...');
      doc = parseDxfString(text, fileName);
      emitProgress(96, 'Hoàn tất...');
    }

    const resp: WorkerResponse = { type: 'result', id, ok: true, doc };
    ctx.postMessage(resp);
  } catch (err) {
    const resp: WorkerResponse = {
      type: 'result',
      id,
      ok: false,
      error: err instanceof Error ? err.message : `Lỗi mở tệp "${fileName}"`,
    };
    ctx.postMessage(resp);
  }
};
