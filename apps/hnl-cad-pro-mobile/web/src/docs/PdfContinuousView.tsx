import { pdfPageRotation } from './pdfPageRotation';
import React, { useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react';
import PdfNativeTextLayer from './PdfNativeTextLayer';
import PdfContinuousDetail from './PdfContinuousDetail';
import { ZoomIn, ZoomOut } from 'lucide-react';
import { capturePdfZoomAnchor, capturePdfReadingAnchor, restorePdfReadingAnchor, clampContinuousZoom, continuousLayout, continuousWidth, pageIndex, restorePdfZoomAnchor, CONTINUOUS_PAGE_GAP, type PdfScrollGeometry, type PdfZoomAnchor, type PdfReadingAnchor } from './pdfContinuousZoom';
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
  zoom: number;
  onZoomChange: (zoom:number) => void;
  showControls?: boolean;
  initialAnchor?: PdfReadingAnchor;
  onReadingAnchor?: (anchor:PdfReadingAnchor)=>void;
}

const PIXELS_PER_PAGE = 1_600_000;
const PAGE_GAP = CONTINUOUS_PAGE_GAP;


function PageCanvas({ pdf, pageNumber, rotation, width, contentConfig, revision, onSize, onReady, onRelease, priority, eligible }: {
  pdf: PDFDocumentProxy; pageNumber: number; rotation: number; width: number;
  contentConfig?: ContentConfig; revision?: number; priority: boolean;
  onSize: (page: number, ratio: number) => void;
  onReady: (page: number) => void; onRelease: (page: number) => void; eligible: boolean;
}) {
  const target = useRef<HTMLCanvasElement>(null);
  const promote = useRef<(() => void) | undefined>(undefined);

  const [status, setStatus] = useState<'loading' | 'ready' | 'error'>('loading');
  const paintScope=useMemo(()=>({}),[pdf,pageNumber,rotation,contentConfig,revision]);
  const lastPaintScope=useRef<object|null>(null);
  useEffect(()=>()=>{const canvas=target.current;if(canvas)canvas.width=canvas.height=0;},[]);
  useEffect(() => {
    let disposed = false;
    let task: ReturnType<Awaited<ReturnType<PDFDocumentProxy['getPage']>>['render']> | undefined;
    const visible = target.current;
    if (!visible || width <= 0) return;
    // Keep the existing bitmap while only the zoom changes. Never retain a
    // bitmap from another page, rotation or optional-content revision.
    if(lastPaintScope.current!==paintScope){visible.width=visible.height=0;setStatus('loading');}
    const renderPage = async () => {
      try {
        const page = await pdf.getPage(pageNumber);
        if (disposed) return;
        const effectiveRotation=pdfPageRotation(page.rotate,rotation);
        const base = page.getViewport({ scale: 1, rotation:effectiveRotation });
        onSize(pageNumber, base.height / base.width);
        const cssScale = width / base.width;
        const scale = Math.min(cssScale * Math.min(devicePixelRatio || 1, 2),
          Math.sqrt(PIXELS_PER_PAGE / (base.width * base.height)),
          4096 / Math.max(base.width, base.height));
        const viewport = page.getViewport({ scale, rotation:effectiveRotation });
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
          lastPaintScope.current=paintScope;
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
      onRelease(pageNumber);
    };
  }, [pdf, pageNumber, rotation, width, contentConfig, revision, paintScope, onSize, onReady, onRelease]);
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

function ContinuousPages({ pdf, numPages, initialPage, onVisiblePage, rotation, contentConfig, revision, allowText, zoom, onZoomChange, showControls=true, initialAnchor, onReadingAnchor }: PdfContinuousViewProps) {
  const scroll = useRef<HTMLDivElement>(null);
  const pages = useRef<HTMLDivElement>(null);
  const pendingAnchor=useRef<PdfZoomAnchor|null>(null);
  const lastGeometry=useRef<PdfScrollGeometry|null>(null);
  const requestedPage = useRef(initialPage);
  const openingAnchor=useRef(initialAnchor);
  const readingCallback=useRef(onReadingAnchor);
  readingCallback.current=onReadingAnchor;
  const navigationPage = useRef(initialPage);
  navigationPage.current = initialPage;
  const lastPdf = useRef<PDFDocumentProxy | null>(null);

  const callback = useRef(onVisiblePage);
  callback.current = onVisiblePage;
  const [size, setSize] = useState({ width: 0, height: 0 });
  const [position, setPosition] = useState(0);
  const [ratios, setRatios] = useState<Map<number, number>>(() => new Map());
  const onSize = React.useCallback((page: number, ratio: number) => {
    if (ratio <= 0 || !Number.isFinite(ratio)) return;
    setRatios(old => old.get(page) === ratio ? old : new Map(old).set(page, ratio));
  }, []);
  const width = continuousWidth(size.width,zoom);
  const layout = useMemo(()=>continuousLayout(numPages,width,ratios),[numPages,ratios,width]);
  const geometry=useMemo(()=>({offsets:layout,width,viewportWidth:size.width}),[layout,width,size.width]);
  const latest=useRef({geometry,zoom,onZoomChange});
  latest.current={geometry,zoom,onZoomChange};
  useLayoutEffect(() => {
    const element = scroll.current!;
    const observer = new ResizeObserver(() => setSize({ width: element.clientWidth, height: element.clientHeight }));
    observer.observe(element);
    return () => observer.disconnect();
  }, []);
  useLayoutEffect(() => {
    const element = scroll.current;
    if (!element || !width || !numPages) return;
    const before = lastGeometry.current;
    const changedDocument = lastPdf.current !== pdf;
    if (changedDocument && lastPdf.current) {
      requestedPage.current = navigationPage.current;
      setRatios(new Map());
    }
    if (!before || changedDocument) {
      const savedAnchor=openingAnchor.current;
      openingAnchor.current=undefined;
      if(savedAnchor && savedAnchor.page<numPages && !before) {
        const restored=restorePdfReadingAnchor(geometry,savedAnchor);
        element.scrollTop=restored.top; element.scrollLeft=restored.left;
      } else {
        element.scrollTop=layout[Math.max(0,Math.min(numPages-1,requestedPage.current-1))]??0;
        element.scrollLeft=0;
      }
    } else {
      // Preserve the focal point through zoom and a reading position through
      // late page-ratio/viewport measurements. The page gap does not scale.
      const anchor=pendingAnchor.current??capturePdfZoomAnchor(before,element.scrollLeft,element.scrollTop,0,1);
      const restored=restorePdfZoomAnchor(geometry,anchor);
      element.scrollTop=restored.top;
      element.scrollLeft=restored.left;
    }
    pendingAnchor.current=null;
    if(pages.current){pages.current.style.transform='';pages.current.style.transformOrigin='';pages.current.style.userSelect='';}
    setPosition(element.scrollTop);
    lastGeometry.current=geometry;
    lastPdf.current=pdf;
    readingCallback.current?.(capturePdfReadingAnchor(geometry,element.scrollLeft,element.scrollTop));
  }, [geometry,pdf,width,numPages,layout]);
  const requestZoom=React.useCallback((value:number,client?:{x:number;y:number})=>{
    const el=scroll.current;if(!el)return;
    const {geometry:g,zoom:z,onZoomChange:change}=latest.current;
    const next=clampContinuousZoom(value);
    if(next===z||!g.width)return;
    const r=el.getBoundingClientRect();
    const x=client?client.x-r.left:el.clientWidth/2;
    const y=client?client.y-r.top:el.clientHeight/2;
    pendingAnchor.current=capturePdfZoomAnchor(g,el.scrollLeft,el.scrollTop,x,y);
    change(next);
  },[]);
  useEffect(()=>{
    const el=scroll.current,stage=pages.current;
    if(!el||!stage)return;
    type Pinch={distance:number;x:number;y:number;zoom:number;anchor:PdfZoomAnchor;next:number};
    let gesture:Pinch|null=null;
    const read=(ev:TouchEvent)=>{
      if(ev.touches.length!==2)return null;
      const a=ev.touches[0],b=ev.touches[1],r=el.getBoundingClientRect();
      return {distance:Math.hypot(a.clientX-b.clientX,a.clientY-b.clientY),x:(a.clientX+b.clientX)/2-r.left,y:(a.clientY+b.clientY)/2-r.top};
    };
    const clearPreview=()=>{stage.style.transform='';stage.style.transformOrigin='';stage.style.userSelect='';};
    const start=(ev:TouchEvent)=>{
      if(gesture)return;
      const p=read(ev),{geometry:g,zoom:z}=latest.current;
      if(!p||p.distance<2||!g.width)return;
      if(ev.cancelable)ev.preventDefault();
      const a=capturePdfZoomAnchor(g,el.scrollLeft,el.scrollTop,p.x,p.y);
      gesture={...p,zoom:z,anchor:a,next:z};
      const r=stage.getBoundingClientRect(),v=el.getBoundingClientRect();
      stage.style.transformOrigin=(v.left+p.x-r.left)+'px '+(v.top+p.y-r.top)+'px';
      stage.style.userSelect='none';
    };
    const move=(ev:TouchEvent)=>{
      if(!gesture)start(ev);
      const p=read(ev),g=gesture;
      if(!p||!g)return;
      if(ev.cancelable)ev.preventDefault();
      g.next=clampContinuousZoom(g.zoom*p.distance/g.distance);
      g.anchor.focalX=p.x;g.anchor.focalY=p.y;
      stage.style.transform='translate3d('+(p.x-g.x)+'px,'+(p.y-g.y)+'px,0) scale('+(g.next/g.zoom)+')';
    };
    const finish=(ev:TouchEvent)=>{
      const g=gesture;if(!g||ev.touches.length>=2)return;
      gesture=null;
      if(ev.cancelable)ev.preventDefault();
      if(Math.abs(g.next-g.zoom)>0.0001){pendingAnchor.current=g.anchor;latest.current.onZoomChange(g.next);}
      else clearPreview();
    };
    const cancel=()=>{gesture=null;clearPreview();};
    const wheel=(ev:WheelEvent)=>{
      if(!ev.ctrlKey&&!ev.metaKey)return;
      if(ev.cancelable)ev.preventDefault();
      requestZoom(latest.current.zoom*(ev.deltaY<0?1.2:1/1.2),{x:ev.clientX,y:ev.clientY});
    };
    el.addEventListener('touchstart',start,{passive:false});
    el.addEventListener('touchmove',move,{passive:false});
    el.addEventListener('touchend',finish,{passive:false});
    el.addEventListener('touchcancel',cancel,{passive:true});
    el.addEventListener('wheel',wheel,{passive:false});
    return ()=>{el.removeEventListener('touchstart',start);el.removeEventListener('touchmove',move);el.removeEventListener('touchend',finish);el.removeEventListener('touchcancel',cancel);el.removeEventListener('wheel',wheel);cancel();};
  },[requestZoom]);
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
  return <div className="relative h-full min-h-0 w-full">
    <div ref={scroll} onScroll={e => {
      const el=e.currentTarget;setPosition(el.scrollTop);
      if(lastGeometry.current?.width)readingCallback.current?.(capturePdfReadingAnchor(lastGeometry.current,el.scrollLeft,el.scrollTop));
    }}
    aria-label="PDF nhiều trang" tabIndex={0} data-hnl-pdf-continuous="true"
    className="h-full min-h-0 w-full overflow-auto bg-slate-200"
    style={{ overflowAnchor: 'none', touchAction: 'pan-x pan-y' }}>
    <div style={{width:Math.max(size.width,width+24),height:layout[numPages]}}>
    <div ref={pages} style={{ position: 'relative', margin: '0 auto', width, height: layout[numPages] }}>
      {width > 0 && Array.from({ length: end - start }, (_, item) => {
        const i = start + item;
        return <section key={i} aria-label={`Trang ${i + 1}`} data-pdf-page={i + 1}
          className="flex items-center justify-center overflow-hidden bg-white shadow"
          style={{ position: 'absolute', width: '100%', top: layout[i], height: layout[i + 1] - layout[i] - PAGE_GAP }}>
          <PageCanvas pdf={pdf} pageNumber={i + 1} rotation={rotation} width={width} contentConfig={contentConfig}
            revision={revision} onSize={onSize} priority={i === visible} eligible={focusDrawn}
            onReady={onReady} onRelease={onRelease} />
          {i === visible && focusDrawn && <PdfContinuousDetail pdf={pdf} pageNumber={i + 1} rotation={rotation}
            width={width} contentConfig={contentConfig} revision={revision} scrollRef={scroll}/>}
          {allowText && i >= visible && i <= last && drawn.scope === canvasScope && drawn.pages.has(i + 1) && (
            <PdfNativeTextLayer key={revision} pdf={pdf} pageNumber={i+1} rotation={rotation} width={width}
              contentConfig={contentConfig} />
          )}
        </section>;
      })}
    </div>
    </div>
    </div>
    {showControls&&<div className="absolute right-3 bottom-3 flex flex-col gap-1.5">
      <button type="button" data-testid="pdf-continuous-zoom-in" title="Phóng to" aria-label="Phóng to" onClick={()=>requestZoom(zoom*1.5)} className="w-9 h-9 rounded-xl bg-slate-900/90 border border-slate-700 flex items-center justify-center text-slate-200 active:bg-sky-600"><ZoomIn className="w-4 h-4"/></button>
      <button type="button" data-testid="pdf-continuous-zoom-preset" title="Chuyển nhanh mức zoom (100% – 800%)" onClick={()=>requestZoom([1,2.5,5,8].find(z=>z>zoom+0.15)??1)} className="w-9 h-8 rounded-xl bg-slate-900/90 border border-sky-500/40 text-[10px] font-bold text-sky-300 tabular-nums">{Math.round(zoom*100)}%</button>
      <button type="button" data-testid="pdf-continuous-zoom-out" title="Thu nhỏ" aria-label="Thu nhỏ" onClick={()=>requestZoom(zoom/1.5)} className="w-9 h-9 rounded-xl bg-slate-900/90 border border-slate-700 flex items-center justify-center text-slate-200 active:bg-sky-600"><ZoomOut className="w-4 h-4"/></button>
    </div>}
  </div>;
}
