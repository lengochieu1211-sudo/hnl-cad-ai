/// <reference lib="webworker" />
import { buildScene, toGLB } from 'openskp';

interface SkpWorkerRequest {
  id: number;
  buffer: ArrayBuffer;
}

type SkpWorkerResponse =
  | { type: 'progress'; id: number; percent: number; label: string }
  | {
      type: 'result';
      id: number;
      ok: boolean;
      glbBuffer?: ArrayBuffer;
      version?: string;
      materialCount?: number;
      error?: string;
    };

const ctx: DedicatedWorkerGlobalScope = self as unknown as DedicatedWorkerGlobalScope;

ctx.onmessage = (ev: MessageEvent<SkpWorkerRequest>) => {
  const { id, buffer } = ev.data;
  let lastPct = -1;
  const emit = (percent: number, label: string) => {
    const p = Math.min(98, Math.max(0, Math.round(percent)));
    if (p === lastPct) return;
    lastPct = p;
    ctx.postMessage({ type: 'progress', id, percent: p, label } as SkpWorkerResponse);
  };

  try {
    emit(10, 'Đang mở mô hình SketchUp...');
    const bytes = new Uint8Array(buffer);
    // Single-pass parse via buildScene (instead of parsing twice with parseSkp + buildScene!)
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    const scene: any = buildScene(bytes, {
      onProgress: (info) => {
        const ratio = info.total > 0 ? Math.min(1, info.current / info.total) : 0.5;
        emit(12 + ratio * 58, 'Đang dựng mô hình 3D...');
      },
    });
    emit(76, 'Đang tối ưu hình học 3D...');
    const glbBytes = toGLB(scene);
    const glbBuffer = glbBytes.buffer.slice(glbBytes.byteOffset, glbBytes.byteOffset + glbBytes.byteLength) as ArrayBuffer;
    const matCount = Array.isArray(scene?.materials) ? scene.materials.length : scene?.materials?.size || 0;
    emit(94, 'Hoàn tất...');
    ctx.postMessage(
      {
        type: 'result',
        id,
        ok: true,
        glbBuffer,
        version: scene?.version || 'SketchUp',
        materialCount: matCount,
      } as SkpWorkerResponse,
      [glbBuffer]
    );
  } catch (err) {
    ctx.postMessage({
      type: 'result',
      id,
      ok: false,
      error: err instanceof Error ? err.message : 'Không thể giải mã tệp SketchUp (.skp)',
    } as SkpWorkerResponse);
  }
};
