import { readPdfReadingAnchor, type PdfReadingAnchor } from './pdfContinuousZoom';
import { pdfPageRotation } from './pdfPageRotation';
import PdfNativeTextLayer from './PdfNativeTextLayer';
import type { PDFDocumentProxy } from 'pdfjs-dist';
import { readViewerState, resumeNumber, useViewerCheckpoint } from '../bridge/viewerResume';
import React, { Suspense, useCallback, useEffect, useRef, useState } from 'react';
import {
  ArrowLeft,
  ChevronLeft,
  ChevronRight,
  Download,
  Eraser,
  Eye,
  EyeOff,
  Highlighter,
  Layers,
  Maximize2,
  Minimize2,
  PenTool,
  RotateCw,
  Type,
  Undo2,
  X,
  ZoomIn,
  ZoomOut,
} from 'lucide-react';
import { notifyUser, registerAndroidBackHandler, saveOrDownloadFile } from '../bridge/androidBridge';

const PdfContinuousView = React.lazy(() => import('./PdfContinuousView'));

interface PdfViewerWorkspaceProps {
  fileName: string;
  bytes: Uint8Array;
  onBack: () => void;
  resumeId?: string;
}

type PdfTool = 'pan' | 'pen' | 'highlight' | 'text';
interface PdfTextBox { page: number; rotation: number; fitScale: number; }
const isPdfTextTarget = (target: EventTarget | null) =>
  target instanceof Element && Boolean(target.closest('.hnl-pdf-text span'));

interface StrokeAnnot {
  kind: 'pen' | 'highlight';
  color: string;
  width: number;
  points: { x: number; y: number }[];
}

interface TextAnnot {
  kind: 'text';
  color: string;
  x: number;
  y: number;
  text: string;
}

type PageAnnot = StrokeAnnot | TextAnnot;

interface OcgLayerItem {
  id: string;
  name: string;
  visible: boolean;
}

interface CachedPage extends PdfTextBox {
  canvas: HTMLCanvasElement;
  cssW: number;
  cssH: number;
  fitScale: number;
  baseScale: number;
  limitedByPreviewSize: boolean;
}

const MIN_ZOOM = 0.4;
const MAX_ZOOM = 16;
const DRAFT_MAX_SIDE = 640;
const BASE_MAX_SIDE = 1650;
const TILE_MAX_SIDE = 1600;
const SHARPEN_DEBOUNCE_MS = 85;
const ZOOM_PRESETS = [1, 2.5, 5, 10, 16];

export const PdfViewerWorkspace: React.FC<PdfViewerWorkspaceProps> = ({ fileName, bytes, onBack, resumeId }) => {
  const [saved] = useState(() => readViewerState(resumeId, 'pdf'));
  const [numPages, setNumPages] = useState(0);
  const [pageNum, setPageNum] = useState(Math.round(resumeNumber(saved?.page, 1, 100000, 1)));
  const [rotation, setRotation] = useState(saved?.rotationMode==='relative' && [0,90,180,270].includes(Number(saved?.rotation)) ? Number(saved?.rotation) : 0);
  const [zoomUi, setZoomUi] = useState(resumeNumber(saved?.zoom, MIN_ZOOM, MAX_ZOOM, 1));
  const [pageLoading, setPageLoading] = useState(true);
  const [sharpening, setSharpening] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [tool, setTool] = useState<PdfTool>('pan');
  const [readingFullscreen, setReadingFullscreen] = useState(false);
  const fullscreenEntry = useRef<HTMLButtonElement>(null);
  const fullscreenExit = useRef<HTMLButtonElement>(null);
  const shouldRestoreFullscreenFocus = useRef(false);
  const continuousViewport = useRef<HTMLDivElement>(null);
  const normalReadingTop = useRef<number | null>(null);
  const restoreContinuousTop = useRef<number | null>(null);
  const enterReadingFullscreen = () => {
    const scrolling = continuousViewport.current?.querySelector<HTMLElement>('[data-hnl-pdf-continuous]');
    normalReadingTop.current = scrolling?.scrollTop ?? null;
    setReadingFullscreen(true);
  };
  const closeReadingFullscreen = useCallback(() => {
    const scrolling = continuousViewport.current?.querySelector<HTMLElement>('[data-hnl-pdf-continuous]');
    const before = normalReadingTop.current;
    // A taller viewport can clamp scrollTop at the end. Restore the prior
    // anchor only if still at that clamp, not after browsing elsewhere.
    if (scrolling && before != null && before > scrolling.scrollTop &&
        scrolling.scrollHeight - scrolling.clientHeight - scrolling.scrollTop <= 2) {
      restoreContinuousTop.current = before;
    }
    normalReadingTop.current = null;
    shouldRestoreFullscreenFocus.current = true;
    setReadingFullscreen(false);
  }, []);
  const [viewMode, setViewMode] = useState<'single' | 'continuous'>(saved?.pdfViewMode==='continuous'?'continuous':'single');
  const continuousAnchorRef=useRef<PdfReadingAnchor|undefined>(readPdfReadingAnchor(saved?.continuousAnchor));
  const updateContinuousAnchor=useCallback((a:PdfReadingAnchor)=>{continuousAnchorRef.current=a;},[]);
  const [continuousJump, setContinuousJump] = useState(0);
  const [continuousZoom,setContinuousZoom]=useState(resumeNumber(saved?.continuousZoom,1,8,1));
  const [textBox, setTextBox] = useState<PdfTextBox | null>(null);
  const [penColor, setPenColor] = useState('#EF4444');
  const [annotsByPage, setAnnotsByPage] = useState<Record<number, PageAnnot[]>>({});
  const [ocgLayers, setOcgLayers] = useState<OcgLayerItem[]>([]);
  const [renderInputsRevision, setRenderInputsRevision] = useState(0);
  const [layersOpen, setLayersOpen] = useState(false);
  const [jumpModalOpen, setJumpModalOpen] = useState(false);
  const [jumpInput, setJumpInput] = useState('1');
  const [textModal, setTextModal] = useState<{ x: number; y: number; value: string } | null>(null);

  const containerRef = useRef<HTMLDivElement | null>(null);
  const stageRef = useRef<HTMLDivElement | null>(null);
  const pdfCanvasRef = useRef<HTMLCanvasElement | null>(null);
  const detailCanvasRef = useRef<HTMLCanvasElement | null>(null);
  const annotCanvasRef = useRef<HTMLCanvasElement | null>(null);

  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  const pdfDocRef = useRef<any>(null);
  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  const pageProxyCacheRef = useRef<Map<number, any>>(new Map());
  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  const ocgConfigRef = useRef<any>(null);
  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  const renderTaskRef = useRef<any>(null);
  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  const detailTaskRef = useRef<any>(null);
  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  const prefetchTaskRef = useRef<any>(null);

  const pageCacheRef = useRef<Map<string, CachedPage>>(new Map());
  const pageMetricsRef = useRef<{ cssW: number; cssH: number; fitScale: number; baseScale: number } | null>(null);
  const ocgVersionRef = useRef(0);
  const renderSeqRef = useRef(0);
  const detailSeqRef = useRef(0);
  const sharpenTimerRef = useRef<number | null>(null);
  const sharpenBadgeTimerRef = useRef<number | null>(null);
  const prefetchTimerRef = useRef<number | null>(null);
  const prefetchGenerationRef = useRef(0);
  const prefetchSuspendedRef = useRef(false);

  // Direct mutable 60 FPS GPU transform state (zero React re-renders during pinch/pan!)
  const transformRef = useRef({ x: resumeNumber(saved?.x, -1e7, 1e7, 0),
    y: resumeNumber(saved?.y, -1e7, 1e7, 0), zoom: resumeNumber(saved?.zoom, MIN_ZOOM, MAX_ZOOM, 1) });
  useViewerCheckpoint(resumeId, 'pdf', () => numPages && !error ? {
    ...transformRef.current, page: pageNum, rotation, rotationMode:"relative", continuousZoom, pdfViewMode:viewMode,
    ...(viewMode==='continuous'&&continuousAnchorRef.current?{continuousAnchor:continuousAnchorRef.current}:{}),
  } : undefined);
  const activeTool = readingFullscreen ? 'pan' : tool;
  const toolRef = useRef<PdfTool>(activeTool);
  toolRef.current = activeTool;
  const pageNumRef = useRef(pageNum);
  pageNumRef.current = pageNum;
  const numPagesRef = useRef(numPages);
  numPagesRef.current = numPages;
  const rotationRef = useRef(rotation);
  rotationRef.current = rotation;
  const ocgCountRef = useRef(0);
  ocgCountRef.current = ocgLayers.length;

  const activeStrokeRef = useRef<StrokeAnnot | null>(null);

  const hideDetailTile = useCallback(() => {
    const dc = detailCanvasRef.current;
    if (dc) {
      dc.style.display = 'none';
      dc.removeAttribute('data-detail-zoom');
    }
  }, []);

  const cancelDetailTask = useCallback(() => {
    if (sharpenTimerRef.current) {
      clearTimeout(sharpenTimerRef.current);
      sharpenTimerRef.current = null;
    }
    if (sharpenBadgeTimerRef.current) {
      clearTimeout(sharpenBadgeTimerRef.current);
      sharpenBadgeTimerRef.current = null;
    }
    try {
      detailTaskRef.current?.cancel();
    } catch {
      // ignore
    }
    detailTaskRef.current = null;
    setSharpening(false);
  }, []);

  const applyStageTransform = useCallback(() => {
    const stage = stageRef.current;
    if (!stage) return;
    const { x, y, zoom } = transformRef.current;
    stage.style.transform = `translate3d(${x}px, ${y}px, 0) scale(${zoom})`;
  }, []);

  useEffect(() => { applyStageTransform(); }, [applyStageTransform]);

  const resetViewTransform = useCallback(() => {
    cancelDetailTask();
    hideDetailTile();
    transformRef.current = { x: 0, y: 0, zoom: 1 };
    applyStageTransform();
    setZoomUi(1);
  }, [applyStageTransform, cancelDetailTask, hideDetailTile]);

  // Cached PDFPageProxy lookup (avoids re-parsing page dictionaries on zoom/pan/tile renders)
  const getPageCached = useCallback(async (targetPage: number) => {
    const cached = pageProxyCacheRef.current.get(targetPage);
    if (cached) return cached;
    const pdf = pdfDocRef.current;
    if (!pdf) return null;
    const pg = await pdf.getPage(targetPage);
    pageProxyCacheRef.current.set(targetPage, pg);
    if (pageProxyCacheRef.current.size > 24) {
      const oldest = pageProxyCacheRef.current.keys().next().value;
      if (oldest !== undefined && oldest !== pageNumRef.current) {
        pageProxyCacheRef.current.delete(oldest);
      }
    }
    return pg;
  }, []);

  useEffect(() => {
    if (!readingFullscreen) {
      if (restoreContinuousTop.current != null) {
        const scrolling = continuousViewport.current?.querySelector<HTMLElement>('[data-hnl-pdf-continuous]');
        if (scrolling) scrolling.scrollTop = restoreContinuousTop.current;
        restoreContinuousTop.current = null;
      }
      if (shouldRestoreFullscreenFocus.current) fullscreenEntry.current?.focus({ preventScroll: true });
      shouldRestoreFullscreenFocus.current = false;
      return;
    }
    fullscreenExit.current?.focus({ preventScroll: true });
    const escape = (event: KeyboardEvent) => {
      if (event.key !== 'Escape' || textModal || jumpModalOpen || layersOpen) return;
      event.preventDefault();
      closeReadingFullscreen();
    };
    window.addEventListener('keydown', escape);
    return () => window.removeEventListener('keydown', escape);
  }, [readingFullscreen, closeReadingFullscreen, textModal, jumpModalOpen, layersOpen]);

  useEffect(() => {
    return registerAndroidBackHandler(() => {
      if (textModal) {
        setTextModal(null);
        return true;
      }
      if (jumpModalOpen) {
        setJumpModalOpen(false);
        return true;
      }
      if (layersOpen) {
        setLayersOpen(false);
        return true;
      }
      if (readingFullscreen) {
        closeReadingFullscreen();
        return true;
      }
      onBack();
      return true;
    });
  }, [textModal, jumpModalOpen, layersOpen, readingFullscreen, closeReadingFullscreen, onBack]);

  // Load PDF document once via PDF.js Worker with fast CAD-optimized options
  useEffect(() => {
    let cancelled = false;
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    let loadedPdf: any = null;
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    let loadingTask: any = null;
    pageCacheRef.current.clear();
    pageProxyCacheRef.current.clear();
    pageMetricsRef.current = null;
    ocgConfigRef.current = null;
    ocgVersionRef.current = 0;
    setOcgLayers([]);
    setLayersOpen(false);
    setNumPages(0);
    setTextBox(null);
    hideDetailTile();

    const safeDestroyPdf = () => {
      try {
        if (typeof loadedPdf?.destroy === 'function') {
          void loadedPdf.destroy();
        } else if (typeof loadingTask?.destroy === 'function') {
          void loadingTask.destroy();
        }
      } catch {
        // ignore cleanup errors
      }
      loadedPdf = null;
      loadingTask = null;
    };

    (async () => {
      try {
        setPageLoading(true);
        setError(null);
        const pdfjs = await import('pdfjs-dist/legacy/build/pdf.mjs');
        pdfjs.GlobalWorkerOptions.workerSrc = new URL(
          'pdfjs-dist/legacy/build/pdf.worker.min.mjs',
          import.meta.url
        ).toString();

        const dataCopy = bytes.slice();
        loadingTask = pdfjs.getDocument({
          data: dataCopy,
          useSystemFonts: true,
          enableXfa: false,
        });
        loadedPdf = await loadingTask.promise;
        if (cancelled) {
          safeDestroyPdf();
          return;
        }
        pdfDocRef.current = loadedPdf;
        setNumPages(loadedPdf.numPages || 1);
        setPageNum(Math.round(resumeNumber(saved?.page, 1, loadedPdf.numPages || 1, 1)));
        setRenderInputsRevision(revision => revision + 1);

        // Extract CAD Optional Content Groups (PDF Layers exported by AutoCAD/Revit)
        try {
          const ocg = await loadedPdf.getOptionalContentConfig();
          if (cancelled) return;
          ocgConfigRef.current = ocg;
          if (ocg) {
            const items: OcgLayerItem[] = [];
            for (const [id, info] of ocg as Iterable<[string, { name?: string; visible: boolean }]>) {
              if (info?.name) items.push({ id, name: info.name, visible: info.visible !== false });
            }
            if (!cancelled) setOcgLayers(items);
          }
        } catch {
          // No OCG layers
        }
      } catch (err) {
        if (!cancelled) {
          setError(err instanceof Error ? err.message : 'Không thể mở tệp PDF này.');
          setPageLoading(false);
        }
      }
    })();

    return () => {
      cancelled = true;
      renderSeqRef.current++;
      cancelDetailTask();
      if (prefetchTimerRef.current) clearTimeout(prefetchTimerRef.current);
      try {
        renderTaskRef.current?.cancel();
        prefetchTaskRef.current?.cancel();
      } catch {
        // ignore
      }
      safeDestroyPdf();
      pdfDocRef.current = null;
      pageProxyCacheRef.current.clear();
    };
  }, [bytes, cancelDetailTask, hideDetailTile, saved]);

  // Draw annotations overlay for current page
  const redrawAnnotations = useCallback(
    (extraStroke?: StrokeAnnot | null) => {
      const canvas = annotCanvasRef.current;
      if (!canvas) return;
      const ctx = canvas.getContext('2d');
      if (!ctx) return;
      const w = canvas.width;
      const h = canvas.height;
      ctx.clearRect(0, 0, w, h);

      const list = [...(annotsByPage[pageNum] || [])];
      if (extraStroke) list.push(extraStroke);

      for (const a of list) {
        if (a.kind === 'text') {
          ctx.save();
          const fs = Math.max(14, Math.round(w * 0.022));
          ctx.font = `700 ${fs}px "CADSans", sans-serif`;
          const m = ctx.measureText(a.text);
          const tx = a.x * w;
          const ty = a.y * h;
          ctx.fillStyle = 'rgba(255,255,255,0.88)';
          ctx.fillRect(tx - 4, ty - fs, m.width + 8, fs + 6);
          ctx.fillStyle = a.color;
          ctx.fillText(a.text, tx, ty);
          ctx.restore();
        } else if (a.points.length >= 2) {
          ctx.save();
          ctx.strokeStyle = a.color;
          ctx.globalAlpha = a.kind === 'highlight' ? 0.35 : 0.95;
          ctx.lineWidth = a.width * (w / 800);
          ctx.lineCap = 'round';
          ctx.lineJoin = 'round';
          ctx.beginPath();
          ctx.moveTo(a.points[0].x * w, a.points[0].y * h);
          for (let i = 1; i < a.points.length; i++) {
            ctx.lineTo(a.points[i].x * w, a.points[i].y * h);
          }
          ctx.stroke();
          ctx.restore();
        }
      }
    },
    [annotsByPage, pageNum]
  );

  // Rasterize full base page to an offscreen canvas (used for active page AND background prefetching!)
  const rasterizeBaseOffscreen = useCallback(
    async (
      targetPage: number,
      maxSideLimit: number,
      isPrefetch: boolean,
      generation?: number
    ): Promise<CachedPage | null> => {
      const container = containerRef.current;
      const page = await getPageCached(targetPage);
      if (!page || !container || (isPrefetch && (document.hidden ||
          generation !== prefetchGenerationRef.current))) return null;

      const userRotation = rotationRef.current;
      const rot = pdfPageRotation(page.rotate,userRotation);
      const baseVp = page.getViewport({ scale: 1, rotation: rot });
      const cw = Math.max(container.clientWidth - 16, 1);
      const ch = Math.max(container.clientHeight - 16, 1);
      const fitScale = Math.min(cw / baseVp.width, ch / baseVp.height);
      const cssW = Math.round(baseVp.width * fitScale);
      const cssH = Math.round(baseVp.height * fitScale);

      const isLargeOrMultiLayer = Math.max(baseVp.width, baseVp.height) > 1000 || ocgCountRef.current > 5;
      const dpr = Math.min(window.devicePixelRatio || 1, isLargeOrMultiLayer ? 1.5 : 2.0);
      const desiredScale = fitScale * dpr;
      const finalScale = Math.max(
        0.15,
        Math.min(desiredScale, maxSideLimit / Math.max(baseVp.width, baseVp.height))
      );

      const viewport = page.getViewport({ scale: finalScale, rotation: rot });
      const off = document.createElement('canvas');
      off.width = Math.max(1, Math.round(viewport.width));
      off.height = Math.max(1, Math.round(viewport.height));
      const offCtx = off.getContext('2d', { alpha: false });
      if (!offCtx) return null;
      offCtx.fillStyle = '#FFFFFF';
      offCtx.fillRect(0, 0, off.width, off.height);

      const task = page.render({
        canvasContext: offCtx,
        viewport,
        optionalContentConfigPromise: ocgConfigRef.current
          ? Promise.resolve(ocgConfigRef.current)
          : undefined,
      });
      if (isPrefetch) prefetchTaskRef.current = task;
      else renderTaskRef.current = task;

      try {
        await task.promise;
      } finally {
        // A cancelled older request must not clear the currently running task.
        if (isPrefetch && prefetchTaskRef.current === task) prefetchTaskRef.current = null;
        if (!isPrefetch && renderTaskRef.current === task) renderTaskRef.current = null;
      }

      return { canvas: off, cssW, cssH, fitScale, page: targetPage, rotation: userRotation, baseScale: finalScale, limitedByPreviewSize: finalScale + 1e-6 < desiredScale };
    },
    [getPageCached]
  );

  const blitBaseToVisible = useCallback(
    (item: CachedPage) => {
      const canvas = pdfCanvasRef.current;
      const annotCanvas = annotCanvasRef.current;
      if (!canvas || !annotCanvas) return;
      canvas.width = item.canvas.width;
      canvas.height = item.canvas.height;
      canvas.style.width = `${item.cssW}px`;
      canvas.style.height = `${item.cssH}px`;
      const ctx = canvas.getContext('2d', { alpha: false });
      if (ctx) ctx.drawImage(item.canvas, 0, 0);

      annotCanvas.width = item.canvas.width;
      annotCanvas.height = item.canvas.height;
      annotCanvas.style.width = `${item.cssW}px`;
      annotCanvas.style.height = `${item.cssH}px`;
      pageMetricsRef.current = {
        cssW: item.cssW,
        cssH: item.cssH,
        fitScale: item.fitScale,
        baseScale: item.baseScale,
      };
      setTextBox(previous =>
        previous?.page === item.page && previous.rotation === item.rotation && previous.fitScale === item.fitScale
          ? previous : { page: item.page, rotation: item.rotation, fitScale: item.fitScale });
      redrawAnnotations();
    },
    [redrawAnnotations]
  );

  const someOcgHidden = ocgLayers.some(layer => !layer.visible);
  const continuousContentConfig = React.useMemo(
    () => ocgConfigRef.current ? Promise.resolve(ocgConfigRef.current) : undefined,
    [ocgLayers, renderInputsRevision],
  );

  // Layer 2: Ultra-fast Viewport-Cropped Hi-DPI Detail Tile Renderer (vector-sharp up to 1600% zoom, <10MB RAM!)
  const renderViewportDetailTile = useCallback(async () => {
    const container = containerRef.current;
    const detailCanvas = detailCanvasRef.current;
    const metrics = pageMetricsRef.current;
    if (!container || !detailCanvas || !metrics) return;

    const { x: tx, y: ty, zoom } = transformRef.current;
    if (zoom <= 1.25) {
      hideDetailTile();
      setSharpening(false);
      return;
    }

    const myDetailSeq = ++detailSeqRef.current;
    try {
      detailTaskRef.current?.cancel();
    } catch {
      // ignore
    }
    detailTaskRef.current = null;

    const cw = container.clientWidth;
    const ch = container.clientHeight;
    const { cssW, cssH, fitScale } = metrics;

    // Exact visible region in stageRef local CSS coordinates [0..cssW, 0..cssH]
    const visLeft = (-cw / 2 - tx) / zoom + cssW / 2;
    const visRight = (cw / 2 - tx) / zoom + cssW / 2;
    const visTop = (-ch / 2 - ty) / zoom + cssH / 2;
    const visBottom = (ch / 2 - ty) / zoom + cssH / 2;

    const padX = Math.max(8, (visRight - visLeft) * 0.14);
    const padY = Math.max(8, (visBottom - visTop) * 0.14);

    const cropX = Math.max(0, Math.floor(visLeft - padX));
    const cropY = Math.max(0, Math.floor(visTop - padY));
    const cropR = Math.min(cssW, Math.ceil(visRight + padX));
    const cropB = Math.min(cssH, Math.ceil(visBottom + padY));
    const cropW = cropR - cropX;
    const cropH = cropB - cropY;

    if (cropW <= 2 || cropH <= 2) {
      hideDetailTile();
      setSharpening(false);
      return;
    }

    const dpr = Math.min(window.devicePixelRatio || 1, 2);
    const pixelRatio = Math.max(
      1,
      Math.min(zoom * dpr, TILE_MAX_SIDE / Math.max(cropW, cropH, 1))
    );
    const tileScale = fitScale * pixelRatio;

    // Only bother if tile resolution meaningfully exceeds base canvas resolution
    if (tileScale <= metrics.baseScale * 1.15) {
      hideDetailTile();
      setSharpening(false);
      return;
    }

    // Only show subtle "Lấy nét..." chip if heavy vector tile takes >180ms
    if (sharpenBadgeTimerRef.current) clearTimeout(sharpenBadgeTimerRef.current);
    sharpenBadgeTimerRef.current = window.setTimeout(() => {
      if (myDetailSeq === detailSeqRef.current) setSharpening(true);
    }, 180);

    try {
      const page = await getPageCached(pageNumRef.current);
      if (!page || myDetailSeq !== detailSeqRef.current) return;

      const hiVp = page.getViewport({ scale: tileScale, rotation: pdfPageRotation(page.rotate,rotationRef.current) });
      const offPxX = Math.round(cropX * pixelRatio);
      const offPxY = Math.round(cropY * pixelRatio);
      const tileW = Math.max(1, Math.round(cropW * pixelRatio));
      const tileH = Math.max(1, Math.round(cropH * pixelRatio));

      const off = document.createElement('canvas');
      off.width = tileW;
      off.height = tileH;
      const offCtx = off.getContext('2d', { alpha: false });
      if (!offCtx) return;
      offCtx.fillStyle = '#FFFFFF';
      offCtx.fillRect(0, 0, tileW, tileH);

      const task = page.render({
        canvasContext: offCtx,
        viewport: hiVp,
        transform: [1, 0, 0, 1, -offPxX, -offPxY],
        optionalContentConfigPromise: ocgConfigRef.current
          ? Promise.resolve(ocgConfigRef.current)
          : undefined,
      });
      detailTaskRef.current = task;
      await task.promise;
      detailTaskRef.current = null;

      if (myDetailSeq !== detailSeqRef.current) return;

      // Atomically swap sharp tile into visible detail overlay (zero flicker!)
      detailCanvas.width = tileW;
      detailCanvas.height = tileH;
      detailCanvas.style.left = `${offPxX / pixelRatio}px`;
      detailCanvas.style.top = `${offPxY / pixelRatio}px`;
      detailCanvas.style.width = `${tileW / pixelRatio}px`;
      detailCanvas.style.height = `${tileH / pixelRatio}px`;
      detailCanvas.style.display = 'block';
      detailCanvas.setAttribute('data-detail-zoom', String(Math.round(zoom * 100)));
      detailCanvas.setAttribute('data-detail-scale', tileScale.toFixed(2));
      const dCtx = detailCanvas.getContext('2d', { alpha: false });
      if (dCtx) dCtx.drawImage(off, 0, 0);
    } catch (err) {
      // eslint-disable-next-line @typescript-eslint/no-explicit-any
      if ((err as any)?.name !== 'RenderingCancelledException') {
        console.warn('PDF detail tile error:', err);
      }
    } finally {
      if (sharpenBadgeTimerRef.current) {
        clearTimeout(sharpenBadgeTimerRef.current);
        sharpenBadgeTimerRef.current = null;
      }
      if (myDetailSeq === detailSeqRef.current) {
        setSharpening(false);
      }
    }
  }, [getPageCached, hideDetailTile]);

  const scheduleDetailSharpen = useCallback(
    (delayMs = SHARPEN_DEBOUNCE_MS) => {
      if (sharpenTimerRef.current) clearTimeout(sharpenTimerRef.current);
      if (transformRef.current.zoom <= 1.25) {
        cancelDetailTask();
        hideDetailTile();
        return;
      }
      sharpenTimerRef.current = window.setTimeout(() => {
        void renderViewportDetailTile();
      }, delayMs);
    },
    [cancelDetailTask, hideDetailTile, renderViewportDetailTile]
  );

  // App switching must not trigger a PDF reload. Keep the visible canvas, but
  // evict other pre-rendered pages and cancel speculative work in background.
  useEffect(() => {
    const suspendPrefetch = () => {
      prefetchSuspendedRef.current = true;
      prefetchGenerationRef.current++;
      if (prefetchTimerRef.current !== null) clearTimeout(prefetchTimerRef.current);
      prefetchTimerRef.current = null;
      prefetchTaskRef.current?.cancel();
      const activeKey = `${pageNumRef.current}_${rotationRef.current}_${ocgVersionRef.current}`;
      for (const key of pageCacheRef.current.keys()) {
        if (key !== activeKey) pageCacheRef.current.delete(key);
      }
    };
    const onVisibility = () => {
      if (document.hidden) suspendPrefetch();
      else prefetchSuspendedRef.current = false;
    };
    document.addEventListener('visibilitychange', onVisibility);
    window.addEventListener('hnl-native-background', suspendPrefetch);
    window.addEventListener('hnl-native-foreground', onVisibility);
    return () => {
      document.removeEventListener('visibilitychange', onVisibility);
      window.removeEventListener('hnl-native-background', suspendPrefetch);
      window.removeEventListener('hnl-native-foreground', onVisibility);
    };
  }, []);

  // Silently prefetch adjacent pages (page+1, page-1, page+2) so flipping pages is 0ms instant!
  const scheduleAdjacentPrefetch = useCallback(
    (centerPage: number) => {
      if (document.hidden || prefetchSuspendedRef.current) return;
      const generation = ++prefetchGenerationRef.current;
      if (prefetchTimerRef.current) clearTimeout(prefetchTimerRef.current);
      prefetchTimerRef.current = window.setTimeout(async () => {
        const total = numPagesRef.current;
        const candidates = [centerPage + 1, centerPage - 1, centerPage + 2].filter(
          (p) => p >= 1 && p <= total
        );
        for (const p of candidates) {
          if (document.hidden || generation !== prefetchGenerationRef.current || pageNumRef.current !== centerPage) return;
          const key = `${p}_${rotationRef.current}_${ocgVersionRef.current}`;
          if (pageCacheRef.current.has(key)) continue;
          try {
            const res = await rasterizeBaseOffscreen(p, 1350, true, generation);
            if (document.hidden || generation !== prefetchGenerationRef.current) return;
            if (res) {
              pageCacheRef.current.set(key, res);
              if (pageCacheRef.current.size > 4) {
                const oldest = pageCacheRef.current.keys().next().value;
                if (oldest) pageCacheRef.current.delete(oldest);
              }
            }
          } catch {
            return;
          }
        }
      }, 180);
    },
    [rasterizeBaseOffscreen]
  );

  // Instant base page rendering:
  // 1) Cache hit -> 0ms blit + immediate detail sharpen if zoomed!
  // 2) Cache miss -> clear old page IMMEDIATELY -> ~40ms 640px fast preview -> crisp base page -> detail sharpen!
  const renderCurrentBasePage = useCallback(async () => {
    const pdf = pdfDocRef.current;
    const canvas = pdfCanvasRef.current;
    if (!pdf || !canvas) return;

    const mySeq = ++renderSeqRef.current;
    setTextBox(null);
    prefetchGenerationRef.current++;
    cancelDetailTask();
    hideDetailTile();
    if (prefetchTimerRef.current) clearTimeout(prefetchTimerRef.current);
    try {
      renderTaskRef.current?.cancel();
      prefetchTaskRef.current?.cancel();
    } catch {
      // ignore
    }
    renderTaskRef.current = null;
    prefetchTaskRef.current = null;

    const key = `${pageNum}_${rotation}_${ocgVersionRef.current}`;
    const hit = pageCacheRef.current.get(key);
    if (hit) {
      blitBaseToVisible(hit);
      setPageLoading(false);
      if (transformRef.current.zoom > 1.25) scheduleDetailSharpen(30);
      scheduleAdjacentPrefetch(pageNum);
      return;
    }

    // Clear old page immediately so previous page NEVER sticks on screen!
    const ctx = canvas.getContext('2d', { alpha: false });
    if (ctx) {
      ctx.fillStyle = '#FFFFFF';
      ctx.fillRect(0, 0, canvas.width, canvas.height);
    }
    const aCtx = annotCanvasRef.current?.getContext('2d');
    if (aCtx && annotCanvasRef.current) {
      aCtx.clearRect(0, 0, annotCanvasRef.current.width, annotCanvasRef.current.height);
    }
    setPageLoading(true);

    try {
      // Pass 1: Render a bounded 640px preview before the sharper base.
      const draft = await rasterizeBaseOffscreen(pageNum, DRAFT_MAX_SIDE, false);
      if (mySeq !== renderSeqRef.current || !draft) return;
      blitBaseToVisible(draft);
      setPageLoading(false);

      // Pass 2: Crisp full-page base canvas, reused on cache hits.
      const sharpBase = draft.limitedByPreviewSize ? await rasterizeBaseOffscreen(pageNum, BASE_MAX_SIDE, false) : draft;
      if (mySeq !== renderSeqRef.current || !sharpBase) return;
      if (sharpBase !== draft) blitBaseToVisible(sharpBase);
      pageCacheRef.current.set(key, sharpBase);
      if (pageCacheRef.current.size > 4) {
        const oldest = pageCacheRef.current.keys().next().value;
        if (oldest) pageCacheRef.current.delete(oldest);
      }

      if (transformRef.current.zoom > 1.25) {
        scheduleDetailSharpen(25);
      }
      scheduleAdjacentPrefetch(pageNum);
    } catch (err) {
      // eslint-disable-next-line @typescript-eslint/no-explicit-any
      if ((err as any)?.name === 'RenderingCancelledException') return;
      if (mySeq === renderSeqRef.current) setPageLoading(false);
    }
  }, [
    pageNum,
    rotation,
    blitBaseToVisible,
    cancelDetailTask,
    hideDetailTile,
    rasterizeBaseOffscreen,
    scheduleAdjacentPrefetch,
    scheduleDetailSharpen,
  ]);

  const [singleViewportRevision,setSingleViewportRevision]=useState(0);
  useEffect(()=>{
    const el=containerRef.current;if(!el)return;
    let prevW=el.clientWidth,prevH=el.clientHeight;
    const observer=new ResizeObserver(()=>{
      const w=el.clientWidth,h=el.clientHeight;
      if(w<1||h<1|| (w===prevW&&h===prevH))return;
      prevW=w;prevH=h;
      pageCacheRef.current.clear();
      setSingleViewportRevision(v=>v+1);
    });
    observer.observe(el);
    return ()=>observer.disconnect();
  },[]);
  // Only one viewer renders at a time. Existing single-page rendering remains the default.
  useEffect(() => {
    if (numPages <= 0 || viewMode !== 'single') return;
    void renderCurrentBasePage();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [pageNum, rotation, renderInputsRevision, viewMode, singleViewportRevision]);

  const switchPdfView = (mode: 'single' | 'continuous') => {
    if (viewMode === mode) return;
    if (mode === 'continuous') {
      continuousAnchorRef.current=undefined;
      setTool('pan');
      renderSeqRef.current++;
      prefetchGenerationRef.current++;
      if (prefetchTimerRef.current !== null) clearTimeout(prefetchTimerRef.current);
      prefetchTimerRef.current = null;
      renderTaskRef.current?.cancel();
      prefetchTaskRef.current?.cancel();
      cancelDetailTask();
      hideDetailTile();
      pageCacheRef.current.clear();
      pageMetricsRef.current = null;
      setTextBox(null);
      for (const canvas of [pdfCanvasRef.current, annotCanvasRef.current, detailCanvasRef.current]) {
        if (canvas) canvas.width = canvas.height = 0;
      }
    } else {
      // Continuous pages have their own fit width. Start the foreground page centered.
      resetViewTransform();
    }
    setViewMode(mode);
  };

  useEffect(() => {
    redrawAnnotations();
  }, [redrawAnnotations]);

  const clientToNormPage = (clientX: number, clientY: number) => {
    const canvas = annotCanvasRef.current;
    if (!canvas) return { x: 0, y: 0 };
    const rect = canvas.getBoundingClientRect();
    return {
      x: Math.max(0, Math.min(1, (clientX - rect.left) / Math.max(rect.width, 1))),
      y: Math.max(0, Math.min(1, (clientY - rect.top) / Math.max(rect.height, 1))),
    };
  };

  // Native non-passive Touch handlers for 60 FPS Android 2-finger focal-point pinch-to-zoom (up to 1600%) & pan!
  useEffect(() => {
    const el = containerRef.current;
    if (!el) return;

    let mode: 'none' | 'pan' | 'pinch' | 'draw' = 'none';
    let startX = 0;
    let startY = 0;
    let startPanX = 0;
    let startPanY = 0;
    let startZoom = 1;
    let startDist = 1;
    let startMidX = 0;
    let startMidY = 0;
    let lastTapTime = 0;
    let movedDuringPan = false;
    let textTouchAt = 0;

    const onTouchStart = (e: TouchEvent) => {
      textTouchAt = 0;
      if (e.touches.length === 2) {
        e.preventDefault();
        cancelDetailTask();
        activeStrokeRef.current = null;
        mode = 'pinch';
        const t0 = e.touches[0];
        const t1 = e.touches[1];
        startDist = Math.max(10, Math.hypot(t1.clientX - t0.clientX, t1.clientY - t0.clientY));
        startMidX = (t0.clientX + t1.clientX) / 2;
        startMidY = (t0.clientY + t1.clientY) / 2;
        startPanX = transformRef.current.x;
        startPanY = transformRef.current.y;
        startZoom = transformRef.current.zoom;
        return;
      }

      if (e.touches.length === 1) {
        const t0 = e.touches[0];
        const curTool = toolRef.current;
        if (curTool === 'text') {
          e.preventDefault();
          const pt = clientToNormPage(t0.clientX, t0.clientY);
          setTextModal({ x: pt.x, y: pt.y, value: '' });
          mode = 'none';
          return;
        }
        if (curTool === 'pen' || curTool === 'highlight') {
          e.preventDefault();
          mode = 'draw';
          const pt = clientToNormPage(t0.clientX, t0.clientY);
          activeStrokeRef.current = {
            kind: curTool,
            color: curTool === 'highlight' ? '#FACC15' : penColor,
            width: curTool === 'highlight' ? 18 : 3.2,
            points: [pt],
          };
          return;
        }

        // Progressive double-tap deep zoom: 1x -> 2.8x -> 6.5x -> 1x anchored on tapped spot!
        const now = Date.now();
        if (now - lastTapTime < 280) {
          e.preventDefault();
          lastTapTime = 0;
          const curZ = transformRef.current.zoom;
          if (curZ >= 5.5) {
            resetViewTransform();
          } else {
            const rect = el.getBoundingClientRect();
            const cx = rect.left + rect.width / 2;
            const cy = rect.top + rect.height / 2;
            const nextZ = curZ < 2.2 ? 2.8 : 6.5;
            const scaleRatio = nextZ / curZ;
            transformRef.current = {
              x: (t0.clientX - cx) - (t0.clientX - cx - transformRef.current.x) * scaleRatio,
              y: (t0.clientY - cy) - (t0.clientY - cy - transformRef.current.y) * scaleRatio,
              zoom: nextZ,
            };
            applyStageTransform();
            setZoomUi(nextZ);
            scheduleDetailSharpen(45);
          }
          mode = 'none';
          return;
        }
        lastTapTime = now;

        if (isPdfTextTarget(e.target)) textTouchAt = performance.now();
        else e.preventDefault();
        cancelDetailTask();
        mode = 'pan';
        movedDuringPan = false;
        startX = t0.clientX;
        startY = t0.clientY;
        startPanX = transformRef.current.x;
        startPanY = transformRef.current.y;
      }
    };

    const onTouchMove = (e: TouchEvent) => {
      if (e.touches.length === 2) {
        e.preventDefault();
        const t0 = e.touches[0];
        const t1 = e.touches[1];
        if (mode !== 'pinch') {
          mode = 'pinch';
          startDist = Math.max(10, Math.hypot(t1.clientX - t0.clientX, t1.clientY - t0.clientY));
          startMidX = (t0.clientX + t1.clientX) / 2;
          startMidY = (t0.clientY + t1.clientY) / 2;
          startPanX = transformRef.current.x;
          startPanY = transformRef.current.y;
          startZoom = transformRef.current.zoom;
          return;
        }
        const dist = Math.max(10, Math.hypot(t1.clientX - t0.clientX, t1.clientY - t0.clientY));
        const midX = (t0.clientX + t1.clientX) / 2;
        const midY = (t0.clientY + t1.clientY) / 2;
        const nextZoom = Math.max(MIN_ZOOM, Math.min(MAX_ZOOM, startZoom * (dist / startDist)));
        const rect = el.getBoundingClientRect();
        const cx = rect.left + rect.width / 2;
        const cy = rect.top + rect.height / 2;
        const scaleRatio = nextZoom / startZoom;
        const nextX = (midX - cx) - (startMidX - cx - startPanX) * scaleRatio;
        const nextY = (midY - cy) - (startMidY - cy - startPanY) * scaleRatio;
        transformRef.current = { x: nextX, y: nextY, zoom: nextZoom };
        applyStageTransform();
        return;
      }

      if (e.touches.length === 1 && mode === 'draw' && activeStrokeRef.current) {
        e.preventDefault();
        const pt = clientToNormPage(e.touches[0].clientX, e.touches[0].clientY);
        activeStrokeRef.current.points.push(pt);
        redrawAnnotations(activeStrokeRef.current);
        return;
      }

      if (e.touches.length === 1 && mode === 'pan') {
        const dx = e.touches[0].clientX - startX;
        const dy = e.touches[0].clientY - startY;
        if (textTouchAt) {
          // Keep a stationary touch native. Only a prompt drag becomes PDF panning.
          if (performance.now() - textTouchAt > 350 || !window.getSelection()?.isCollapsed) { mode = 'none'; return; }
          if (Math.hypot(dx, dy) < 8) return;
          textTouchAt = 0;
        }
        e.preventDefault();
        if (Math.abs(dx) > 3 || Math.abs(dy) > 3) movedDuringPan = true;
        transformRef.current = { ...transformRef.current, x: startPanX + dx, y: startPanY + dy };
        applyStageTransform();
      }
    };

    const onTouchEnd = (e: TouchEvent) => {
      if (mode === 'draw' && activeStrokeRef.current) {
        const finished = activeStrokeRef.current;
        activeStrokeRef.current = null;
        if (finished.points.length >= 2) {
          const curP = pageNumRef.current;
          setAnnotsByPage((prev) => ({
            ...prev,
            [curP]: [...(prev[curP] || []), finished],
          }));
        }
      }

      if (e.touches.length === 0) {
        const wasPinch = mode === 'pinch';
        const wasPan = mode === 'pan' && movedDuringPan;
        mode = 'none';
        if (wasPinch) {
          setZoomUi(transformRef.current.zoom);
          scheduleDetailSharpen(SHARPEN_DEBOUNCE_MS);
        } else if (wasPan && transformRef.current.zoom > 1.25) {
          scheduleDetailSharpen(SHARPEN_DEBOUNCE_MS);
        }
      } else if (e.touches.length === 1 && mode === 'pinch') {
        mode = 'pan';
        movedDuringPan = true;
        startX = e.touches[0].clientX;
        startY = e.touches[0].clientY;
        startPanX = transformRef.current.x;
        startPanY = transformRef.current.y;
        setZoomUi(transformRef.current.zoom);
      }
    };

    el.addEventListener('touchstart', onTouchStart, { passive: false });
    el.addEventListener('touchmove', onTouchMove, { passive: false });
    el.addEventListener('touchend', onTouchEnd);
    el.addEventListener('touchcancel', onTouchEnd);
    return () => {
      el.removeEventListener('touchstart', onTouchStart);
      el.removeEventListener('touchmove', onTouchMove);
      el.removeEventListener('touchend', onTouchEnd);
      el.removeEventListener('touchcancel', onTouchEnd);
    };
  }, [applyStageTransform, cancelDetailTask, penColor, redrawAnnotations, resetViewTransform, scheduleDetailSharpen]);

  // Desktop mouse pan / draw fallback
  const mouseStateRef = useRef<{ down: boolean; moved: boolean; sx: number; sy: number; px: number; py: number }>({
    down: false,
    moved: false,
    sx: 0,
    sy: 0,
    px: 0,
    py: 0,
  });

  const onMouseDown = (e: React.MouseEvent<HTMLDivElement>) => {
    if (activeTool === 'pan' && isPdfTextTarget(e.target)) return;
    if (activeTool === 'text') {
      const pt = clientToNormPage(e.clientX, e.clientY);
      setTextModal({ x: pt.x, y: pt.y, value: '' });
      return;
    }
    if (activeTool === 'pen' || activeTool === 'highlight') {
      const pt = clientToNormPage(e.clientX, e.clientY);
      activeStrokeRef.current = {
        kind: activeTool,
        color: activeTool === 'highlight' ? '#FACC15' : penColor,
        width: activeTool === 'highlight' ? 18 : 3.2,
        points: [pt],
      };
      return;
    }
    cancelDetailTask();
    mouseStateRef.current = {
      down: true,
      moved: false,
      sx: e.clientX,
      sy: e.clientY,
      px: transformRef.current.x,
      py: transformRef.current.y,
    };
  };

  const onMouseMove = (e: React.MouseEvent<HTMLDivElement>) => {
    if (activeStrokeRef.current) {
      const pt = clientToNormPage(e.clientX, e.clientY);
      activeStrokeRef.current.points.push(pt);
      redrawAnnotations(activeStrokeRef.current);
      return;
    }
    if (!mouseStateRef.current.down) return;
    const dx = e.clientX - mouseStateRef.current.sx;
    const dy = e.clientY - mouseStateRef.current.sy;
    if (Math.abs(dx) > 2 || Math.abs(dy) > 2) mouseStateRef.current.moved = true;
    transformRef.current = {
      ...transformRef.current,
      x: mouseStateRef.current.px + dx,
      y: mouseStateRef.current.py + dy,
    };
    applyStageTransform();
  };

  const onMouseUp = () => {
    const didPan = mouseStateRef.current.down && mouseStateRef.current.moved;
    mouseStateRef.current.down = false;
    mouseStateRef.current.moved = false;
    if (activeStrokeRef.current) {
      const finished = activeStrokeRef.current;
      activeStrokeRef.current = null;
      if (finished.points.length >= 2) {
        setAnnotsByPage((prev) => ({
          ...prev,
          [pageNum]: [...(prev[pageNum] || []), finished],
        }));
      }
      return;
    }
    if (didPan && transformRef.current.zoom > 1.25) {
      scheduleDetailSharpen(SHARPEN_DEBOUNCE_MS);
    }
  };

  const goToPage = (target: number) => {
    const clamped = Math.max(1, Math.min(numPages || 1, Math.round(target)));
    if (clamped === pageNum) return;
    if (viewMode === 'continuous') {
      continuousAnchorRef.current=undefined;
      setPageNum(clamped);
      setContinuousJump(value => value + 1);
      return;
    }
    cancelDetailTask();
    hideDetailTile();
    transformRef.current = { x: 0, y: 0, zoom: transformRef.current.zoom };
    applyStageTransform();
    setPageNum(clamped);
  };

  const setZoomSmooth = useCallback(
    (nextZoom: number, focalClient?: { x: number; y: number }) => {
      const clamped = Math.max(MIN_ZOOM, Math.min(MAX_ZOOM, nextZoom));
      const cur = transformRef.current;
      const ratio = clamped / cur.zoom;
      let nextX = cur.x * ratio;
      let nextY = cur.y * ratio;
      if (focalClient && containerRef.current) {
        const rect = containerRef.current.getBoundingClientRect();
        const cx = rect.left + rect.width / 2;
        const cy = rect.top + rect.height / 2;
        nextX = (focalClient.x - cx) - (focalClient.x - cx - cur.x) * ratio;
        nextY = (focalClient.y - cy) - (focalClient.y - cy - cur.y) * ratio;
      }
      transformRef.current = { x: nextX, y: nextY, zoom: clamped };
      applyStageTransform();
      setZoomUi(clamped);
      scheduleDetailSharpen(SHARPEN_DEBOUNCE_MS);
    },
    [applyStageTransform, scheduleDetailSharpen]
  );

  const adjustZoom = (factor: number, focalClient?: { x: number; y: number }) => {
    setZoomSmooth(transformRef.current.zoom * factor, focalClient);
  };

  const cycleZoomPreset = () => {
    const cur = transformRef.current.zoom;
    const next = ZOOM_PRESETS.find((z) => z > cur + 0.15) ?? ZOOM_PRESETS[0];
    if (next <= 1.01) {
      resetViewTransform();
    } else {
      setZoomSmooth(next);
    }
  };

  const toggleOcgLayer = (id: string) => {
    const ocg = ocgConfigRef.current;
    if (!ocg) return;
    ocgVersionRef.current++;
    setRenderInputsRevision(revision => revision + 1);
    setOcgLayers((prev) =>
      prev.map((l) => {
        if (l.id !== id) return l;
        const nextVis = !l.visible;
        ocg.setVisibility?.(id, nextVis);
        return { ...l, visible: nextVis };
      })
    );
  };

  const canExportPng = viewMode === 'single' && !pageLoading && !error &&
    textBox?.page === pageNum && textBox?.rotation === rotation;
  const handleExportPng = () => {
    const base = pdfCanvasRef.current;
    const overlay = annotCanvasRef.current;
    if (!canExportPng || !base?.width || !base.height || !overlay) return;
    const out = document.createElement('canvas');
    out.width = base.width;
    out.height = base.height;
    const ctx = out.getContext('2d');
    if (!ctx) return;
    ctx.drawImage(base, 0, 0);
    ctx.drawImage(overlay, 0, 0);
    const outName = `${fileName.replace(/\.pdf$/i, '')}_trang_${pageNum}.png`;
    out.toBlob(blob => {
      if (!blob) { notifyUser('Không tạo được ảnh PNG của trang.'); return; }
      void blob.arrayBuffer().then(buffer => saveOrDownloadFile(outName, new Uint8Array(buffer), 'image/png'));
    }, 'image/png');
  };

  return (
    <div data-pdf-reading-fullscreen={readingFullscreen} className="relative flex flex-col h-full w-full bg-[#0d1219] text-slate-100 select-none safe-top safe-bottom">
      {readingFullscreen && (
        <button ref={fullscreenExit} type="button" onClick={closeReadingFullscreen}
          aria-label="Thoát toàn màn hình PDF" title="Thoát toàn màn hình PDF (Esc)"
          className="absolute z-30 right-2 grid h-10 w-10 place-items-center rounded-lg border border-slate-600 bg-slate-950/90 text-white shadow-lg focus-visible:outline-2 focus-visible:outline-sky-300"
          style={{ top: 'max(0.5rem, env(safe-area-inset-top, 0px))' }}>
          <Minimize2 className="h-4 w-4" aria-hidden="true" />
        </button>
      )}
      {/* Top Bar */}
      <header hidden={readingFullscreen} className="h-12 px-2 bg-[#141d2b] border-b border-slate-800 flex items-center justify-between gap-2 shrink-0" style={readingFullscreen ? {display: 'none'} : undefined}>
        <div className="flex items-center gap-1.5 min-w-0">
          <button
            onClick={onBack}
            className="w-9 h-9 rounded-xl bg-slate-800/80 flex items-center justify-center text-slate-200 active:bg-slate-700"
          >
            <ArrowLeft className="w-4 h-4" />
          </button>
          <div className="min-w-0">
            <div className="text-xs font-bold truncate">{fileName}</div>
            <div className="text-[10px] text-sky-400">
              PDF · Trang {pageNum}/{numPages || 1} · {viewMode === 'continuous' ? `${Math.round(continuousZoom*100)}%` : `${Math.round(zoomUi * 100)}%`}
            </div>
          </div>
        </div>

        <div className="flex items-center gap-1">
          {ocgLayers.length > 0 && (
            <button
              onClick={() => setLayersOpen(true)}
              className="px-2 h-8 rounded-lg bg-sky-500/20 border border-sky-500/40 text-sky-300 text-[11px] font-semibold flex items-center gap-1"
            >
              <Layers className="w-3.5 h-3.5" /> {ocgLayers.length}
            </button>
          )}
          <button
            onClick={() => setRotation((r) => (r + 90) % 360)}
            className="w-8 h-8 rounded-lg bg-slate-800 flex items-center justify-center text-slate-200"
            title="Xoay 90°"
          >
            <RotateCw className="w-4 h-4" />
          </button>
          {rotation !== 0 && <button type="button" onClick={()=>setRotation(0)}
            className="h-8 rounded-lg bg-slate-800 px-2 text-[10px] text-slate-200"
            title="Khôi phục hướng trang gốc">Gốc</button>}
          <button
            onClick={viewMode === 'continuous' ? ()=>setContinuousZoom(1) : resetViewTransform}
            className="w-8 h-8 rounded-lg bg-slate-800 disabled:opacity-40 flex items-center justify-center text-slate-200"
            title="Vừa màn hình (100%)"
          >
            <Maximize2 className="w-4 h-4" />
          </button>
          <button
            onClick={handleExportPng}
            disabled={!canExportPng}
            title={viewMode === 'continuous' ? 'Chuyển về Một trang để lưu ảnh' : 'Lưu ảnh trang'}
            className="px-2.5 h-8 rounded-lg bg-emerald-600 disabled:opacity-40 text-white text-[11px] font-semibold flex items-center gap-1"
          >
            <Download className="w-3.5 h-3.5" /> Lưu
          </button>
        </div>
      </header>

      <div hidden={readingFullscreen} style={readingFullscreen ? {display: 'none'} : undefined} className="flex flex-wrap shrink-0 items-center gap-1 px-2 py-1 bg-[#141d2b] border-b border-slate-800">
        {(['single', 'continuous'] as const).map(mode => (
          <button key={mode} type="button" aria-pressed={viewMode === mode}
            disabled={!numPages || !!error}
            onClick={() => switchPdfView(mode)}
            className={`h-8 shrink-0 rounded-lg px-2 text-[11px] font-semibold disabled:opacity-40 ${viewMode === mode ? 'bg-sky-600 text-white' : 'bg-slate-800 text-slate-200'}`}
          >
            {mode === 'single' ? 'Một trang' : 'Nhiều trang'}
          </button>
        ))}
        <button ref={fullscreenEntry} type="button" aria-label="Toàn màn hình PDF" title="Toàn màn hình PDF"
          disabled={!numPages || !!error} onClick={enterReadingFullscreen}
          className="grid h-8 w-8 place-items-center rounded-lg bg-slate-800 text-slate-200 disabled:opacity-40">
          <Maximize2 className="h-4 w-4" aria-hidden="true" />
        </button>
      </div>

      {viewMode === 'continuous' && pdfDocRef.current && (
        <div ref={continuousViewport} className="min-h-0 flex-1">
          <Suspense fallback={<div className="p-4 text-xs text-slate-300">Đang mở chế độ nhiều trang…</div>}>
            <PdfContinuousView key={continuousJump} pdf={pdfDocRef.current} numPages={numPages}
              initialPage={pageNum} initialAnchor={continuousAnchorRef.current} onReadingAnchor={updateContinuousAnchor} onVisiblePage={setPageNum} rotation={rotation}
              contentConfig={continuousContentConfig}
              revision={renderInputsRevision} allowText={!someOcgHidden} zoom={continuousZoom} onZoomChange={setContinuousZoom} showControls={true} />
          </Suspense>
        </div>
      )}

      {/* Main Viewport: 2-Layer (Base Cache + Viewport-Cropped Hi-DPI Detail Tile up to 1600%) */}
      <div
        ref={containerRef}
        onMouseDown={onMouseDown}
        onMouseMove={onMouseMove}
        onMouseUp={onMouseUp}
        onMouseLeave={onMouseUp}
        onWheel={(e) => {
          adjustZoom(e.deltaY < 0 ? 1.25 : 0.8, { x: e.clientX, y: e.clientY });
        }}
        className={`relative min-h-0 flex-1 overflow-hidden items-center justify-center bg-[#161e2b] ${viewMode === 'single' ? 'flex' : 'hidden'} touch-none`}
      >
        {error ? (
          <div className="p-5 text-center text-rose-400 text-xs max-w-xs">{error}</div>
        ) : (
          <div
            ref={stageRef}
            style={{
              transform: 'translate3d(0px, 0px, 0) scale(1)',
              transformOrigin: 'center center',
              willChange: 'transform',
            }}
            className="relative shadow-2xl"
          >
            <canvas ref={pdfCanvasRef} data-testid="pdf-base-canvas" className="block bg-white rounded-sm" />
            <canvas
              ref={detailCanvasRef}
              data-testid="pdf-detail-canvas"
              style={{ display: 'none' }}
              className="absolute pointer-events-none"
            />
            <canvas ref={annotCanvasRef} className="absolute inset-0 pointer-events-none" />
            {activeTool === 'pan' && viewMode === 'single' && !someOcgHidden && pdfDocRef.current &&
              textBox?.page === pageNum && textBox.rotation === rotation && (
                <PdfNativeTextLayer key={`${pageNum}:${rotation}:${renderInputsRevision}`} pdf={pdfDocRef.current}
                  pageNumber={pageNum} rotation={rotation} scale={textBox.fitScale} contentConfig={continuousContentConfig} />
            )}
          </div>
        )}

        {pageLoading && !error && (
          <div className="absolute inset-0 pointer-events-none flex items-center justify-center">
            <div className="px-3.5 py-1.5 rounded-full bg-slate-900/90 border border-slate-700 text-xs font-semibold text-sky-300 shadow-lg">
              Trang {pageNum}/{numPages || 1}...
            </div>
          </div>
        )}

        {sharpening && !pageLoading && !error && (
          <div className="absolute top-2.5 left-2.5 pointer-events-none px-2.5 py-1 rounded-full bg-slate-900/85 border border-sky-500/40 text-[10px] font-semibold text-sky-300 shadow">
            Đang lấy nét HD...
          </div>
        )}

        {/* Quick Deep Zoom Controls (up to 1600%) */}
        <div hidden={readingFullscreen} style={readingFullscreen ? {display: 'none'} : undefined} className="absolute right-3 bottom-3 flex flex-col gap-1.5">
          <button
            data-testid="pdf-zoom-in-btn"
            onClick={() => adjustZoom(1.5)}
            className="w-9 h-9 rounded-xl bg-slate-900/90 border border-slate-700 flex items-center justify-center text-slate-200 active:bg-sky-600"
            title="Phóng to (tối đa 1600%)"
          >
            <ZoomIn className="w-4 h-4" />
          </button>
          <button
            data-testid="pdf-zoom-preset-btn"
            onClick={cycleZoomPreset}
            className="w-9 h-8 rounded-xl bg-slate-900/90 border border-sky-500/40 flex items-center justify-center text-[10px] font-bold text-sky-300 tabular-nums active:bg-sky-600 active:text-white"
            title="Nhấn để chuyển nhanh mức zoom (100% -> 250% -> 500% -> 1000% -> 1600%)"
          >
            {Math.round(zoomUi * 100)}%
          </button>
          <button
            data-testid="pdf-zoom-out-btn"
            onClick={() => adjustZoom(1 / 1.5)}
            className="w-9 h-9 rounded-xl bg-slate-900/90 border border-slate-700 flex items-center justify-center text-slate-200 active:bg-sky-600"
            title="Thu nhỏ"
          >
            <ZoomOut className="w-4 h-4" />
          </button>
        </div>
      </div>

      {/* Bottom Annotation & Quick Page Jump Bar */}
      <footer hidden={readingFullscreen} style={readingFullscreen ? {display: 'none'} : undefined} className="px-2 py-2 bg-[#141d2b] border-t border-slate-800 flex items-center justify-between gap-2 shrink-0 overflow-x-auto no-scrollbar">
        <div className={viewMode === 'single' ? 'flex items-center gap-1' : 'hidden'}>
          <button
            onClick={() => setTool('pan')}
            className={`px-2.5 h-8 rounded-lg text-[11px] font-semibold ${tool === 'pan' ? 'bg-sky-600 text-white' : 'bg-slate-800 text-slate-300'}`}
          >
            Xem
          </button>
          <button
            onClick={() => {
              setTool('pen');
              setPenColor('#EF4444');
            }}
            className={`px-2 h-8 rounded-lg text-[11px] font-semibold flex items-center gap-1 ${tool === 'pen' ? 'bg-rose-600 text-white' : 'bg-slate-800 text-slate-300'}`}
          >
            <PenTool className="w-3.5 h-3.5" /> Bút
          </button>
          <button
            onClick={() => setTool('highlight')}
            className={`px-2 h-8 rounded-lg text-[11px] font-semibold flex items-center gap-1 ${tool === 'highlight' ? 'bg-amber-500 text-slate-950' : 'bg-slate-800 text-slate-300'}`}
          >
            <Highlighter className="w-3.5 h-3.5" /> Tô
          </button>
          <button
            onClick={() => setTool('text')}
            className={`px-2 h-8 rounded-lg text-[11px] font-semibold flex items-center gap-1 ${tool === 'text' ? 'bg-emerald-600 text-white' : 'bg-slate-800 text-slate-300'}`}
          >
            <Type className="w-3.5 h-3.5" /> Chữ
          </button>
          <button
            onClick={() =>
              setAnnotsByPage((prev) => ({
                ...prev,
                [pageNum]: (prev[pageNum] || []).slice(0, -1),
              }))
            }
            className="w-8 h-8 rounded-lg bg-slate-800 flex items-center justify-center text-slate-300"
            title="Hoàn tác"
          >
            <Undo2 className="w-3.5 h-3.5" />
          </button>
          <button
            onClick={() => setAnnotsByPage((prev) => ({ ...prev, [pageNum]: [] }))}
            className="w-8 h-8 rounded-lg bg-slate-800 flex items-center justify-center text-slate-300"
            title="Xóa ghi chú"
          >
            <Eraser className="w-3.5 h-3.5" />
          </button>
        </div>

        {/* Page switcher with tappable Quick Jump-to-Page input! */}
        <div className="flex items-center gap-1 shrink-0">
          <button
            disabled={pageNum <= 1}
            onClick={() => goToPage(pageNum - 1)}
            className="w-8 h-8 rounded-lg bg-slate-800 disabled:opacity-40 flex items-center justify-center"
          >
            <ChevronLeft className="w-4 h-4" />
          </button>
          <button
            onClick={() => {
              setJumpInput(String(pageNum));
              setJumpModalOpen(true);
            }}
            className="px-2.5 h-8 rounded-lg bg-slate-800/90 border border-sky-500/40 text-sky-300 text-[11px] font-bold tabular-nums active:bg-slate-700"
            title="Nhấn để nhập số trang nhanh"
          >
            {pageNum} / {numPages || 1}
          </button>
          <button
            disabled={pageNum >= numPages}
            onClick={() => goToPage(pageNum + 1)}
            className="w-8 h-8 rounded-lg bg-slate-800 disabled:opacity-40 flex items-center justify-center"
          >
            <ChevronRight className="w-4 h-4" />
          </button>
        </div>
      </footer>

      {/* Quick Go-To-Page Modal */}
      {jumpModalOpen && (
        <div className="fixed inset-0 z-50 bg-black/70 flex items-center justify-center p-4">
          <div className="w-full max-w-xs bg-[#161f2c] border border-slate-700 rounded-2xl p-4 space-y-3 shadow-2xl">
            <div className="flex items-center justify-between">
              <div className="text-xs font-bold text-slate-100">Chuyển trang nhanh (1 – {numPages || 1})</div>
              <button onClick={() => setJumpModalOpen(false)} className="p-1 text-slate-400">
                <X className="w-4 h-4" />
              </button>
            </div>
            <input
              type="number"
              inputMode="numeric"
              min={1}
              max={numPages || 1}
              autoFocus
              value={jumpInput}
              onChange={(e) => setJumpInput(e.target.value)}
              onKeyDown={(e) => {
                if (e.key === 'Enter') {
                  const n = parseInt(jumpInput, 10);
                  if (!Number.isNaN(n)) goToPage(n);
                  setJumpModalOpen(false);
                }
              }}
              className="w-full px-3 py-2 rounded-xl bg-slate-900 border border-slate-700 text-sm font-bold text-center text-white outline-none focus:border-sky-500"
            />
            {numPages > 1 && (
              <input
                type="range"
                min={1}
                max={numPages}
                value={Math.max(1, Math.min(numPages, parseInt(jumpInput, 10) || pageNum))}
                onChange={(e) => setJumpInput(e.target.value)}
                className="w-full accent-sky-500"
              />
            )}
            <div className="flex justify-end gap-2">
              <button
                onClick={() => setJumpModalOpen(false)}
                className="px-3 py-1.5 rounded-lg bg-slate-800 text-xs text-slate-300"
              >
                Hủy
              </button>
              <button
                onClick={() => {
                  const n = parseInt(jumpInput, 10);
                  if (!Number.isNaN(n)) goToPage(n);
                  setJumpModalOpen(false);
                }}
                className="px-4 py-1.5 rounded-lg bg-sky-600 text-xs font-semibold text-white"
              >
                Đi tới trang
              </button>
            </div>
          </div>
        </div>
      )}

      {/* PDF CAD Layers (OCG) Modal */}
      {layersOpen && (
        <div className="fixed inset-0 z-50 bg-black/70 flex items-end sm:items-center justify-center p-3">
          <div className="w-full max-w-md max-h-[75vh] bg-[#161f2c] border border-slate-700 rounded-2xl flex flex-col overflow-hidden">
            <div className="px-4 py-3 border-b border-slate-800 flex items-center justify-between">
              <div className="text-sm font-bold flex items-center gap-2">
                <Layers className="w-4 h-4 text-sky-400" /> Layer PDF (CAD OCG)
              </div>
              <button onClick={() => setLayersOpen(false)} className="p-1 text-slate-400">
                <X className="w-4 h-4" />
              </button>
            </div>
            <div className="px-3 py-2 border-b border-slate-800/80 flex items-center gap-2">
              <button
                onClick={() => {
                  const ocg = ocgConfigRef.current;
                  if (!ocg) return;
                  ocgVersionRef.current++;
                  setRenderInputsRevision(revision => revision + 1);
                  const hatchRe = /hatch|fill|solid|pat|nen|to.?mau|shad|bg|grid/i;
                  setOcgLayers((prev) =>
                    prev.map((l) => {
                      const shouldHide = hatchRe.test(l.name);
                      if (shouldHide) {
                        ocg.setVisibility?.(l.id, false);
                        return { ...l, visible: false };
                      }
                      return l;
                    })
                  );
                }}
                className="flex-1 py-1.5 rounded-xl bg-amber-500/20 border border-amber-500/40 text-amber-300 text-[11px] font-semibold"
              >
                Tắt nhanh Hatch/Nền
              </button>
              <button
                onClick={() => {
                  const ocg = ocgConfigRef.current;
                  if (!ocg) return;
                  ocgVersionRef.current++;
                  setRenderInputsRevision(revision => revision + 1);
                  setOcgLayers((prev) =>
                    prev.map((l) => {
                      ocg.setVisibility?.(l.id, true);
                      return { ...l, visible: true };
                    })
                  );
                }}
                className="flex-1 py-1.5 rounded-xl bg-sky-500/20 border border-sky-500/40 text-sky-300 text-[11px] font-semibold"
              >
                Bật tất cả Layer
              </button>
            </div>
            <div className="flex-1 overflow-y-auto p-2 space-y-1">
              {ocgLayers.map((l) => (
                <button
                  key={l.id}
                  onClick={() => toggleOcgLayer(l.id)}
                  className="w-full px-3 py-2 rounded-xl bg-slate-800/70 flex items-center justify-between text-xs"
                >
                  <span className={`truncate ${l.visible ? 'text-slate-100' : 'text-slate-500 line-through'}`}>
                    {l.name}
                  </span>
                  {l.visible ? (
                    <Eye className="w-4 h-4 text-sky-400 shrink-0" />
                  ) : (
                    <EyeOff className="w-4 h-4 text-slate-500 shrink-0" />
                  )}
                </button>
              ))}
            </div>
          </div>
        </div>
      )}

      {/* Text Annotation Input Modal */}
      {textModal && (
        <div className="fixed inset-0 z-50 bg-black/70 flex items-center justify-center p-4">
          <div className="w-full max-w-xs bg-[#161f2c] border border-slate-700 rounded-2xl p-4 space-y-3">
            <div className="text-xs font-bold text-slate-200">Thêm ghi chú lên PDF</div>
            <input
              autoFocus
              value={textModal.value}
              onChange={(e) => setTextModal({ ...textModal, value: e.target.value })}
              placeholder="Nhập nội dung ghi chú..."
              className="w-full px-3 py-2 rounded-xl bg-slate-900 border border-slate-700 text-xs text-white outline-none focus:border-sky-500"
            />
            <div className="flex justify-end gap-2">
              <button
                onClick={() => setTextModal(null)}
                className="px-3 py-1.5 rounded-lg bg-slate-800 text-xs text-slate-300"
              >
                Hủy
              </button>
              <button
                onClick={() => {
                  const val = textModal.value.trim();
                  if (val) {
                    setAnnotsByPage((prev) => ({
                      ...prev,
                      [pageNum]: [
                        ...(prev[pageNum] || []),
                        { kind: 'text', color: '#DC2626', x: textModal.x, y: textModal.y, text: val },
                      ],
                    }));
                  }
                  setTextModal(null);
                  setTool('pan');
                }}
                className="px-3 py-1.5 rounded-lg bg-sky-600 text-xs font-semibold text-white"
              >
                Chèn
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
};
