import React, { useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react';
import PdfNativeTextLayer from './PdfNativeTextLayer';
import type { PDFDocumentProxy } from 'pdfjs-dist';

type ContentConfig = ReturnType<PDFDocumentProxy['getOptionalContentConfig']>;
export interface PdfContinuousViewProps {
  pdf: PDFDocumentProxy;
  numPages: number;
  initialPage: number;
  onVisiblePage: (page: number) => void;
  rotation: number;
  contentConfig?: ContentConfig;
  revision?: number;
  allowText?: boolean;
}

const PIXELS_PER_PAGE = 1_600_000;
const PAGE_GAP = 12;


function PageCanvas({ pdf, pageNumber, rotation, width, contentConfig, revision, onSize, onReady, onRelease, priority, eligible }: {
  pdf: PDFDocumentProxy; pageNumber: number; rotation: number; width: number;
  contentConfig?: ContentConfig; revision?: number; priority: boolean;
  onSize: (page: number, ratio: number) => void;
  onReady: (page: number) => void; onRelease: (page: number) => void; eligible: boolean;
}) {
  const target = useRef<HTMLCanvasElement>(null);
  const promote = useRef<(() => void) | undefined>(undefined);

  const [status, setStatus] = useState<'loading' | 'ready' | 'error'>('loading');
  useEffect(() => {
    let disposed = false;
    let task: ReturnType<Awaited<ReturnType<PDFDocumentProxy['getPage']>>['render']> | undefined;
    const visible = target.current;
    if (!visible || width <= 0) return;
    setStatus('loading');
    const renderPage = async () => {
      try {
        const page = await pdf.getPage(pageNumber);
        if (disposed) return;
        const base = page.getViewport({ scale: 1, rotation });
        onSize(pageNumber, base.height / base.width);
        const cssScale = width / base.width;
        const scale = Math.min(cssScale * Math.min(devicePixelRatio || 1, 2),
          Math.sqrt(PIXELS_PER_PAGE / (base.width * base.height)),
          4096 / Math.max(base.width, base.height));
        const viewport = page.getViewport({ scale, rotation });
        // A task owns its detached canvas. Rapid changes never reuse an in-flight canvas.
        const staging = document.createElement('canvas');
        staging.width = Math.max(1, Math.floor(viewport.width));
        staging.height = Math.max(1, Math.floor(viewport.height));
        try {
          task = page.render({ canvas: staging, viewport, optionalContentConfigPromise: contentConfig });
          await task.promise;
          if (disposed) return;
          visible.width = staging.width;
          visible.height = staging.height;
          visible.getContext('2d')?.drawImage(staging, 0, 0);
          setStatus('ready');
          onReady(pageNumber);
        } finally {
          staging.width = staging.height = 0;
        }
      } catch {
        if (!disposed) setStatus('error');
      }
    };
    // Paint the dominant page first; neighbors do not load during fast flings.
    let started = false;
    const start = () => { if (!started && !disposed) { started = true; void renderPage(); } };
    promote.current = start;
    return () => {
      promote.current = undefined;
      disposed = true;
      task?.cancel();
      visible.width = visible.height = 0;
      onRelease(pageNumber);
    };
  }, [pdf, pageNumber, rotation, width, contentConfig, revision, onSize, onReady, onRelease]);
  useEffect(() => {
    if (priority) { promote.current?.(); return; }
    if (!eligible) return;
    const timer = window.setTimeout(() => promote.current?.(), 120);
    return () => window.clearTimeout(timer);
  }, [priority, eligible, pdf, pageNumber, rotation, width, contentConfig, revision, onReady, onRelease]);
  return <>
    <canvas ref={target} role="img" aria-label={`Trang PDF ${pageNumber}`}
      style={{ display: status === 'ready' ? 'block' : 'none', width: '100%', height: '100%', objectFit: 'contain' }} />
    {status !== 'ready' && <span className="p-3 text-sm text-slate-600">
      {status === 'error' ? `Không hiển thị được trang ${pageNumber}.` : `Đang mở trang ${pageNumber}…`}
    </span>}
  </>;
}

export default function PdfContinuousView(props: PdfContinuousViewProps) {
  // Document or rotation changes reset measured page shapes, not the reading position chosen by caller.
  return <ContinuousPages key={props.rotation} {...props} />;
}

function ContinuousPages({ pdf, numPages, initialPage, onVisiblePage, rotation, contentConfig, revision, allowText }: PdfContinuousViewProps) {
  const scroll = useRef<HTMLDivElement>(null);
  const requestedPage = useRef(initialPage);
  const navigationPage = useRef(initialPage);
  navigationPage.current = initialPage;
  const lastPdf = useRef<PDFDocumentProxy | null>(null);
  const lastLayout = useRef<number[] | undefined>(undefined);
  const callback = useRef(onVisiblePage);
  callback.current = onVisiblePage;
  const [size, setSize] = useState({ width: 0, height: 0 });
  const [position, setPosition] = useState(0);
  const [ratios, setRatios] = useState<Map<number, number>>(() => new Map());
  const onSize = React.useCallback((page: number, ratio: number) => {
    if (ratio <= 0 || !Number.isFinite(ratio)) return;
    setRatios(old => old.get(page) === ratio ? old : new Map(old).set(page, ratio));
  }, []);
  const width = Math.max(0, Math.min(1152, size.width - 24));
  const layout = useMemo(() => {
    const offsets = [0];
    for (let i = 1; i <= numPages; i++) {
      offsets.push(offsets[i - 1] + Math.max(70, width * (ratios.get(i) ?? 1.414)) + PAGE_GAP);
    }
    return offsets;
  }, [numPages, ratios, width]);
  useLayoutEffect(() => {
    const element = scroll.current!;
    const observer = new ResizeObserver(() => setSize({ width: element.clientWidth, height: element.clientHeight }));
    observer.observe(element);
    return () => observer.disconnect();
  }, []);
  useLayoutEffect(() => {
    const element = scroll.current;
    if (!element || !width || !numPages) return;
    const before = lastLayout.current;
    const changedDocument = lastPdf.current !== pdf;
    if (changedDocument && lastPdf.current) {
      requestedPage.current = navigationPage.current;
      setRatios(new Map());
    }
    const page = !before || changedDocument
      ? Math.max(0, Math.min(numPages - 1, requestedPage.current - 1))
      : Math.min(numPages - 1, pageIndex(before, element.scrollTop));
    const oldTop = before && !changedDocument ? before[page] ?? 0 : element.scrollTop;
    element.scrollTop = layout[page] + Math.max(0, element.scrollTop - oldTop);
    setPosition(element.scrollTop);
    lastLayout.current = layout;
    lastPdf.current = pdf;
  }, [layout, pdf, width, numPages]);
  // Use the page at the top as the reading position. In a tall viewport several
  // pages may be fully visible; largest-overlap selection would skip the jump target.
  const visible = pageIndex(layout, position + 1);
  const last = pageIndex(layout, position + Math.max(0, size.height - 1));
  useEffect(() => {
    if (width > 0 && numPages > 0 && Math.abs((scroll.current?.scrollTop ?? 0) - position) <= 1) callback.current(visible + 1);
  }, [visible, width, numPages, position]);
  const start = last > visible ? visible : Math.max(0, visible - 1);
  const end = Math.min(numPages, start + 3);
  const canvasScope = useMemo(() => ({}), [pdf, width, rotation, revision, contentConfig]);
  const [drawn, setDrawn] = useState<{ scope: object; pages: Set<number> }>({ scope: canvasScope, pages: new Set() });
  const onReady = React.useCallback((page: number) => {
    setDrawn(previous => {
      if (previous.scope === canvasScope && previous.pages.has(page)) return previous;
      return { scope: canvasScope, pages: new Set(previous.scope === canvasScope ? [...previous.pages, page] : [page]) };
    });
  }, [canvasScope]);
  const onRelease = React.useCallback((page: number) => {
    setDrawn(previous => {
      if (previous.scope !== canvasScope || !previous.pages.has(page)) return previous;
      const pages = new Set(previous.pages); pages.delete(page);
      return { scope: canvasScope, pages };
    });
  }, [canvasScope]);
  const focusDrawn = drawn.scope === canvasScope && drawn.pages.has(visible + 1);
  return <div ref={scroll} onScroll={e => setPosition(e.currentTarget.scrollTop)}
    aria-label="PDF nhiều trang" tabIndex={0} data-hnl-pdf-continuous="true"
    className="h-full min-h-0 w-full overflow-auto bg-slate-200"
    style={{ overflowAnchor: 'none', touchAction: 'pan-y' }}>
    <div style={{ position: 'relative', margin: '0 auto', width, height: layout[numPages] }}>
      {width > 0 && Array.from({ length: end - start }, (_, item) => {
        const i = start + item;
        return <section key={i} aria-label={`Trang ${i + 1}`} data-pdf-page={i + 1}
          className="flex items-center justify-center overflow-hidden bg-white shadow"
          style={{ position: 'absolute', width: '100%', top: layout[i], height: layout[i + 1] - layout[i] - PAGE_GAP }}>
          <PageCanvas pdf={pdf} pageNumber={i + 1} rotation={rotation} width={width} contentConfig={contentConfig}
            revision={revision} onSize={onSize} priority={i === visible} eligible={focusDrawn}
            onReady={onReady} onRelease={onRelease} />
          {allowText && i >= visible && i <= last && drawn.scope === canvasScope && drawn.pages.has(i + 1) && (
            <PdfNativeTextLayer key={revision} pdf={pdf} pageNumber={i+1} rotation={rotation} width={width}
              contentConfig={contentConfig} />
          )}
        </section>;
      })}
    </div>
  </div>;
}

function pageIndex(offsets: number[], y: number) {
  let lo = 0, hi = Math.max(0, offsets.length - 2);
  while (lo < hi) {
    const at = Math.ceil((lo + hi) / 2);
    if (offsets[at] <= y) lo = at;
    else hi = at - 1;
  }
  return lo;
}
