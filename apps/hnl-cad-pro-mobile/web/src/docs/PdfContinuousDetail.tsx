import { useEffect, useRef } from 'react';
import type { PDFDocumentProxy } from 'pdfjs-dist';
import { pdfPageRotation } from './pdfPageRotation';

const PIXEL_LIMIT=1_600_000;
type Config=ReturnType<PDFDocumentProxy['getOptionalContentConfig']>;
/** Refine only the visible viewport of one page after the movement settles.
 * Never allocate a full high-zoom raster. Keep the bounded base page underneath
 * for regions not covered by the latest detail canvas. */
export default function PdfContinuousDetail({pdf,pageNumber,rotation,width,contentConfig,revision,scrollRef}:{
 pdf:PDFDocumentProxy;pageNumber:number;rotation:number;width:number;contentConfig?:Config;revision?:number;
 scrollRef:React.RefObject<HTMLDivElement|null>;
}){
 const host=useRef<HTMLDivElement>(null);
 useEffect(()=>{
  const surface=host.current, scroll=scrollRef.current;
  if(!surface||!scroll||width<=0)return;
  let disposed=false, touching=false, generation=0;
  let timer:number|undefined;
  let task:ReturnType<Awaited<ReturnType<PDFDocumentProxy['getPage']>>['render']>|undefined;
  let shown:HTMLCanvasElement|undefined;
  const clearShown=()=>{if(shown){shown.remove();shown.width=shown.height=0;shown=undefined;}};
  const invalidate=()=>{
   generation++;
   if(timer!==undefined){window.clearTimeout(timer);timer=undefined;}
   task?.cancel();task=undefined;
  };
  const draw=async(id:number)=>{
   let tile:HTMLCanvasElement|undefined;
   let localTask:typeof task;
   try{
    const page=await pdf.getPage(pageNumber);
    if(disposed||id!==generation||touching)return;
    const effectiveRotation=pdfPageRotation(page.rotate,rotation),base=page.getViewport({scale:1,rotation:effectiveRotation});
    const cssScale=width/base.width;
    const ratio=Math.min(window.devicePixelRatio||1,2);
    const baseScale=Math.min(cssScale*ratio,Math.sqrt(PIXEL_LIMIT/(base.width*base.height)),4096/Math.max(base.width,base.height));
    // The full base bitmap already contains sufficient resolution.
    if(cssScale*ratio<=baseScale*1.25){clearShown();return;}
    const rect=surface.getBoundingClientRect(),clip=scroll.getBoundingClientRect();
    // Ignore an active CSS pinch preview. It is not a committed page layout.
    if(Math.abs(rect.width-width)>1)return;
    const left=Math.max(0,clip.left-rect.left),top=Math.max(0,clip.top-rect.top);
    const right=Math.min(rect.width,clip.left+scroll.clientWidth-rect.left);
    const bottom=Math.min(rect.height,clip.top+scroll.clientHeight-rect.top);
    const w=right-left,h=bottom-top;
    if(w<2||h<2)return;
    const detailRatio=Math.min(ratio,Math.sqrt(PIXEL_LIMIT/(w*h)),4096/Math.max(w,h));
    if(cssScale*detailRatio<=baseScale*1.25)return;
    const viewport=page.getViewport({scale:cssScale*detailRatio,rotation:effectiveRotation});
    tile=document.createElement('canvas');
    tile.width=Math.max(1,Math.floor(w*detailRatio));
    tile.height=Math.max(1,Math.floor(h*detailRatio));
    tile.setAttribute('data-hnl-pdf-detail','true');
    tile.setAttribute('aria-hidden','true');
    Object.assign(tile.style,{position:'absolute',left:left+'px',top:top+'px',
      width:(tile.width/detailRatio)+'px',height:(tile.height/detailRatio)+'px',pointerEvents:'none'});
    localTask=task=page.render({canvas:tile,viewport,optionalContentConfigPromise:contentConfig,
      transform:[1,0,0,1,-left*detailRatio,-top*detailRatio]});
    await localTask.promise;
    if(disposed||id!==generation||touching)return;
    clearShown();surface.appendChild(tile);shown=tile;tile=undefined;
   }catch{/* The bounded base remains usable after cancellation or tile failure. */}
   finally{
    if(task===localTask)task=undefined;
    if(tile)tile.width=tile.height=0;
   }
  };
  const schedule=()=>{
   invalidate();
   if(touching||disposed)return;
   const id=generation;timer=window.setTimeout(()=>{timer=undefined;void draw(id);},160);
  };
  const touchStart=()=>{touching=true;invalidate();};
  const touchEnd=(e:TouchEvent)=>{touching=e.touches.length>0;schedule();};
  scroll.addEventListener('scroll',schedule,{passive:true});
  scroll.addEventListener('touchstart',touchStart,{passive:true});
  scroll.addEventListener('touchend',touchEnd,{passive:true});
  scroll.addEventListener('touchcancel',touchEnd,{passive:true});
  const resize=new ResizeObserver(schedule);resize.observe(scroll);resize.observe(surface);
  schedule();
  return ()=>{
   disposed=true;invalidate();resize.disconnect();clearShown();
   scroll.removeEventListener('scroll',schedule);scroll.removeEventListener('touchstart',touchStart);
   scroll.removeEventListener('touchend',touchEnd);scroll.removeEventListener('touchcancel',touchEnd);
  };
 },[pdf,pageNumber,rotation,width,contentConfig,revision,scrollRef]);
 return <div ref={host} aria-hidden="true" style={{position:'absolute',inset:0,zIndex:1,overflow:'hidden',pointerEvents:'none'}}/>;
}
