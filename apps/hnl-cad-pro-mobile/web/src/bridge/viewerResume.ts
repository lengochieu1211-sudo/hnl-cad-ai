import { useEffect, useLayoutEffect, useRef } from 'react';
import type { RefObject } from 'react';
import { getActiveSession } from './androidBridge';

type Kind = '2d' | '3d' | 'pdf' | 'office' | 'archive' | 'image';
type ResumeShape = Record<string, unknown>;
const KEY = 'hnl_viewer_checkpoint_v1';

export function resumeNumber(value: unknown, min: number, max: number, fallback: number): number {
  return typeof value === 'number' && Number.isFinite(value)
    ? Math.min(max, Math.max(min, value)) : fallback;
}
export function readViewerState(id: string | undefined, kind: Kind): ResumeShape | undefined {
  if (!id) return undefined;
  try {
    const data = JSON.parse(localStorage.getItem(KEY) || 'null');
    return data?.id === id && data?.kind === kind && data.state && typeof data.state === 'object'
      ? data.state as ResumeShape : undefined;
  } catch { return undefined; }
}
export function useViewerCheckpoint(
  id: string | undefined, kind: Kind, takeSnapshot: () => ResumeShape | undefined,
) {
  const latest = useRef(takeSnapshot);
  latest.current = takeSnapshot;
  useEffect(() => {
    if (!id) return;
    let lastWritten = '';
    const save = () => {
      try {
        if (getActiveSession()?.id !== id) return;
        const state = latest.current();
        if (!state) return;
        const serialized = JSON.stringify({ id, kind, state });
        if (serialized.length > 16384 || serialized === lastWritten) return;
        localStorage.setItem(KEY, serialized);
        lastWritten = serialized;
      } catch { /* a full/unavailable local store must not interrupt viewing */ }
    };
    const flushHidden = () => { if (document.visibilityState === 'hidden') save(); };
    const timer = window.setInterval(() => { if (document.visibilityState === 'visible') save(); }, 600);
    window.addEventListener('pagehide', save);
    document.addEventListener('visibilitychange', flushHidden);
    window.addEventListener('hnl-native-background', save);
    return () => {
      window.clearInterval(timer);
      window.removeEventListener('pagehide', save);
      document.removeEventListener('visibilitychange', flushHidden);
      window.removeEventListener('hnl-native-background', save);
    };
  }, [id, kind]);
}

/** Restore only after the reopened document has layout, not during a warm app switch. */
export function useRestoreScroll(
  target: RefObject<HTMLDivElement | null>, saved: ResumeShape | undefined, ready: boolean,
) {
  const completed = useRef(!saved);
  useLayoutEffect(() => {
    if (!ready || completed.current || !saved || !target.current) return;
    const el = target.current;
    const x = resumeNumber(saved.scrollX, 0, 10_000_000, 0);
    const y = resumeNumber(saved.scrollY, 0, 10_000_000, 0);
    let frame = 0;
    let tries = 0;
    const apply = () => {
      if (completed.current) return;
      if ((el.scrollWidth - el.clientWidth + 2 >= x && el.scrollHeight - el.clientHeight + 2 >= y) || ++tries >= 60) {
        el.scrollLeft = x;
        el.scrollTop = y;
        completed.current = true;
      } else {
        frame = requestAnimationFrame(apply);
      }
    };
    // A user scroll/touch is more recent than the saved checkpoint.
    const cancel = () => { completed.current = true; cancelAnimationFrame(frame); };
    el.addEventListener('pointerdown', cancel, { passive: true });
    el.addEventListener('wheel', cancel, { passive: true });
    frame = requestAnimationFrame(apply);
    return () => {
      cancelAnimationFrame(frame);
      el.removeEventListener('pointerdown', cancel);
      el.removeEventListener('wheel', cancel);
    };
  }, [target, saved, ready]);
  return completed;
}
