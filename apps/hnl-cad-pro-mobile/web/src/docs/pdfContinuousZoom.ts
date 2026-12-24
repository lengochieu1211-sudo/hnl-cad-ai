export const CONTINUOUS_MIN_ZOOM=1;
export const CONTINUOUS_MAX_ZOOM=8;
export const CONTINUOUS_PAGE_GAP=12;
export const clampContinuousZoom=(value:number)=>Math.max(CONTINUOUS_MIN_ZOOM,Math.min(CONTINUOUS_MAX_ZOOM,Number.isFinite(value)?value:1));
export function continuousWidth(viewportWidth:number,zoom:number) {
  return Math.max(0,Math.min(1152,viewportWidth-24))*clampContinuousZoom(zoom);
}
export function continuousLayout(numPages:number,width:number,ratios:ReadonlyMap<number,number>) {
  const offsets=[0];
  for(let i=1;i<=numPages;i++)offsets.push(offsets[i-1]+Math.max(70,width*(ratios.get(i)??1.414))+CONTINUOUS_PAGE_GAP);
  return offsets;
}
export function pageIndex(offsets:readonly number[],y:number) {
  let lo=0,hi=Math.max(0,offsets.length-2);
  while(lo<hi){const at=Math.ceil((lo+hi)/2);if(offsets[at]<=y)lo=at;else hi=at-1;}
  return lo;
}
export interface PdfScrollGeometry { offsets:readonly number[]; width:number; viewportWidth:number }
export interface PdfZoomAnchor { page:number; fractionX:number; fractionY:number; focalX:number; focalY:number }
const clamp01=(x:number)=>Math.max(0,Math.min(1,x));
const margin=(g:PdfScrollGeometry)=>Math.max(12,(g.viewportWidth-g.width)/2);
export function capturePdfZoomAnchor(g:PdfScrollGeometry,left:number,top:number,focalX:number,focalY:number):PdfZoomAnchor {
  const page=pageIndex(g.offsets,top+focalY);
  const h=Math.max(1,(g.offsets[page+1]??0)-(g.offsets[page]??0)-CONTINUOUS_PAGE_GAP);
  return {page,fractionX:clamp01((left+focalX-margin(g))/Math.max(1,g.width)),
    fractionY:clamp01((top+focalY-(g.offsets[page]??0))/h),focalX,focalY};
}
export function restorePdfZoomAnchor(g:PdfScrollGeometry,a:PdfZoomAnchor) {
  const page=Math.max(0,Math.min(g.offsets.length-2,a.page));
  const top=g.offsets[page]??0;
  const h=Math.max(1,(g.offsets[page+1]??0)-top-CONTINUOUS_PAGE_GAP);
  return {left:Math.max(0,margin(g)+g.width*a.fractionX-a.focalX),top:Math.max(0,top+h*a.fractionY-a.focalY)};
}

/** Persist the document-relative reading anchor, not absolute scroll pixels:
 * page heights can be learned lazily and viewport size changes on reopen. */
export type PdfReadingAnchor = Pick<PdfZoomAnchor,'page'|'fractionX'|'fractionY'>;
export function readPdfReadingAnchor(value:unknown):PdfReadingAnchor|undefined {
  if(!value || typeof value!=='object')return undefined;
  const a=value as Partial<PdfReadingAnchor>;
  if(!Number.isInteger(a.page)||a.page!<0||a.page!>=100000||
     typeof a.fractionX!=='number'||!Number.isFinite(a.fractionX)||a.fractionX<0||a.fractionX>1||
     typeof a.fractionY!=='number'||!Number.isFinite(a.fractionY)||a.fractionY<0||a.fractionY>1)return undefined;
  return {page:a.page!,fractionX:a.fractionX,fractionY:a.fractionY};
}
export function capturePdfReadingAnchor(g:PdfScrollGeometry,left:number,top:number):PdfReadingAnchor {
  const {page,fractionX,fractionY}=capturePdfZoomAnchor(g,left,top,g.viewportWidth/2,1);
  return {page,fractionX,fractionY};
}
export function restorePdfReadingAnchor(g:PdfScrollGeometry,a:PdfReadingAnchor) {
  return restorePdfZoomAnchor(g,{...a,focalX:g.viewportWidth/2,focalY:1});
}
