import React,{useEffect,useRef,useState} from 'react';
import type { PDFDocumentProxy } from 'pdfjs-dist';
import { Download, X } from 'lucide-react';
import {pdfPageRotation} from './pdfPageRotation';
import { parsePdfPages,pdfExportDimensions,setImageDpi,pdfImageName,PDF_EXPORT_MAX_BYTES,type ImageFormat } from './pdfImageExport';
import {saveOrDownloadFile} from '../bridge/androidBridge';
type Annot={kind:'text';color:string;x:number;y:number;text:string}|{kind:'pen'|'highlight';color:string;width:number;points:{x:number;y:number}[]};
type Props={pdf:PDFDocumentProxy;fileName:string;pageNum:number;numPages:number;rotation:number;ocg:unknown;annotations:Record<number,Annot[]>;onClose:()=>void};
function drawMarks(ctx:CanvasRenderingContext2D,marks:Annot[],w:number,h:number){
 for(const a of marks){ctx.save();if(a.kind==='text'){const fs=Math.max(14,Math.round(w*.022));ctx.font=`700 ${fs}px "CADSans", sans-serif`;const m=ctx.measureText(a.text);const x=a.x*w,y=a.y*h;ctx.fillStyle='rgba(255,255,255,0.88)';ctx.fillRect(x-4,y-fs,m.width+8,fs+6);ctx.fillStyle=a.color;ctx.fillText(a.text,x,y);}
 else if(a.points.length>=2){ctx.strokeStyle=a.color;ctx.globalAlpha=a.kind==='highlight'?.35:.95;ctx.lineWidth=a.width*(w/800);ctx.lineCap='round';ctx.lineJoin='round';ctx.beginPath();ctx.moveTo(a.points[0].x*w,a.points[0].y*h);for(const pt of a.points.slice(1))ctx.lineTo(pt.x*w,pt.y*h);ctx.stroke();}ctx.restore();}
}
export function PdfImageExportDialog({pdf,fileName,pageNum,numPages,rotation,ocg,annotations,onClose}:Props){
 const [scope,setScope]=useState<'current'|'range'|'all'>('current'),[range,setRange]=useState(String(pageNum));
 const [format,setFormat]=useState<ImageFormat>('png'),[dpi,setDpi]=useState(150),[include,setInclude]=useState(true),[busy,setBusy]=useState(false),[message,setMessage]=useState(''),[error,setError]=useState('');
 const ctrl=useRef<AbortController|null>(null);
 useEffect(()=>()=>ctrl.current?.abort(),[]);
 const close=()=>{ctrl.current?.abort();onClose();};
 useEffect(()=>{const key=(e:KeyboardEvent)=>{if(e.key==='Escape'){e.stopPropagation();close();}};window.addEventListener('keydown',key);return()=>window.removeEventListener('keydown',key);},[]);
 const run=async()=>{
   if(ctrl.current)return;
   const abort=new AbortController();ctrl.current=abort;const signal=abort.signal;const check=()=>signal.throwIfAborted();
   setBusy(true);setError('');setMessage('');
   try{
    const pages=parsePdfPages(scope==='current'?String(pageNum):scope==='all'?`1-${numPages}`:range,numPages);
    const mime=format==='png'?'image/png':'image/jpeg';
    const zip=pages.length>1?new (await import('jszip')).default():null;let output:Uint8Array|null=null,total=0;
    // Validate every requested page size before starting output; do not silently reduce DPI.
    for(const n of pages){check();const p=await pdf.getPage(n);const v=p.getViewport({scale:1,rotation:pdfPageRotation(p.rotate,rotation)});pdfExportDimensions(v.width,v.height,dpi);}
    for(const [index,n] of pages.entries()){
      check();setMessage(`Đang xuất ${index+1}/${pages.length} · Trang ${n}`);
      const p=await pdf.getPage(n);check();const rot=pdfPageRotation(p.rotate,rotation),v0=p.getViewport({scale:1,rotation:rot});
      const size=pdfExportDimensions(v0.width,v0.height,dpi),viewport=p.getViewport({scale:size.scale,rotation:rot});
      const c=document.createElement('canvas');c.width=size.width;c.height=size.height;
      try{
       const ctx=c.getContext('2d',{alpha:false});if(!ctx)throw new Error('Thiết bị không đủ bộ nhớ tạo ảnh.');
       ctx.fillStyle='#fff';ctx.fillRect(0,0,c.width,c.height);
       // pdf.js current render API matches the page viewer; optional-content snapshot is read only.
       const task=p.render({canvasContext:ctx,viewport,...(ocg?{optionalContentConfigPromise:Promise.resolve(ocg)}:{})} as Parameters<typeof p.render>[0]);
       const cancel=()=>task.cancel();signal.addEventListener('abort',cancel,{once:true});try{await task.promise;}finally{signal.removeEventListener('abort',cancel);}
       check();if(include)drawMarks(ctx,annotations[n]||[],c.width,c.height);
       const data=await new Promise<Blob>((resolve,reject)=>c.toBlob(b=>b?resolve(b):reject(new Error('Không thể tạo ảnh.')),mime,format==='jpeg'?.92:undefined));
       check();if(data.type!==mime)throw new Error('Thiết bị không hỗ trợ mã hóa định dạng đã chọn.');
       const bytes=setImageDpi(new Uint8Array(await data.arrayBuffer()),format,dpi);check();total+=bytes.length;
       if(total>PDF_EXPORT_MAX_BYTES)throw new Error('Ảnh xuất vượt 32 MB. Hãy chia phạm vi hoặc giảm DPI.');
       if(zip)zip.file(pdfImageName(fileName,n,format),bytes);else output=bytes;
      }finally{c.width=1;c.height=1;}
      await new Promise(r=>setTimeout(r,0));
    }
    if(zip){setMessage('Đang đóng gói ZIP…');output=await zip.generateAsync({type:'uint8array',compression:'STORE'});check();if(output.length>PDF_EXPORT_MAX_BYTES)throw new Error('ZIP vượt 32 MB. Hãy chia phạm vi.');}
    if(!output)throw new Error('Không tạo được ảnh.');
    const archiveName=pdfImageName(fileName,pages[0],format).replace(/_trang_\d+\.(png|jpg)$/i,'')+'_anh.zip';
    check();saveOrDownloadFile(zip?archiveName:pdfImageName(fileName,pages[0],format),output,zip?'application/zip':mime);
    setMessage(`Đã tạo ${pages.length} ảnh. Chọn nơi lưu tệp.`);
   }catch(e){if(!signal.aborted)setError(e instanceof Error?e.message:'Không xuất được ảnh PDF.');}
   finally{if(ctrl.current===abort){ctrl.current=null;if(!signal.aborted)setBusy(false);}}
 };
 return <div className="absolute inset-0 z-[80] grid place-items-center bg-black/75 p-3" role="dialog" aria-label="Xuất PDF ra hình ảnh">
  <div className="w-full max-w-sm max-h-[90%] overflow-auto rounded-2xl bg-[#141d2b] border border-slate-700 p-4 space-y-3 text-sm">
   <header className="flex items-center justify-between"><h2 className="font-bold">Xuất PDF ra hình ảnh</h2><button aria-label="Đóng xuất ảnh" onClick={close}><X className="w-5 h-5"/></button></header>
   <fieldset disabled={busy} className="space-y-3 disabled:opacity-60">
    <div className="space-y-2"><label className="flex gap-2 items-center"><input type="radio" name="exportScope" checked={scope==='current'} onChange={()=>setScope('current')}/> Trang hiện tại ({pageNum})</label><label className="flex gap-2 items-center"><input type="radio" name="exportScope" checked={scope==='range'} onChange={()=>setScope('range')}/> Phạm vi trang</label>{scope==='range'&&<input aria-label="Phạm vi trang" value={range} onChange={e=>setRange(e.target.value)} placeholder="1-3,5" className="w-full p-2 rounded-lg bg-slate-900 border border-slate-700"/>}<label className="flex gap-2 items-center"><input type="radio" name="exportScope" checked={scope==='all'} onChange={()=>setScope('all')}/> Tất cả ({numPages} trang)</label></div>
    <div className="grid grid-cols-2 gap-2"><label>Định dạng<select aria-label="Định dạng ảnh" value={format} onChange={e=>setFormat(e.target.value as ImageFormat)} className="w-full mt-1 p-2 bg-slate-900 rounded-lg"><option value="png">PNG</option><option value="jpeg">JPEG</option></select></label><label>Độ phân giải<select aria-label="DPI" value={dpi} onChange={e=>setDpi(Number(e.target.value))} className="w-full mt-1 p-2 bg-slate-900 rounded-lg">{[72,150,200,300].map(v=><option key={v} value={v}>{v} DPI</option>)}</select></label></div>
    <label className="flex gap-2 items-center"><input type="checkbox" checked={include} onChange={e=>setInclude(e.target.checked)}/> Kèm đánh dấu trên PDF</label>
   </fieldset>
   <p className="text-xs text-slate-400">Giữ hướng trang và layer đang hiển thị. Một ảnh lưu trực tiếp; nhiều ảnh đóng gói ZIP. Tối đa 100 trang, 32 MB mỗi lượt.</p>
   {message&&<p role="status" className="text-xs text-sky-300">{message}</p>}{error&&<p role="alert" className="text-xs text-rose-300">{error}</p>}
   <div className="flex gap-2"><button type="button" className="flex-1 py-2 rounded-lg bg-slate-800" onClick={close}>{busy?'Hủy xuất':'Đóng'}</button><button type="button" className="flex-1 py-2 rounded-lg bg-emerald-600 disabled:opacity-50 flex justify-center items-center gap-2" onClick={run} disabled={busy}><Download className="w-4 h-4"/>Xuất ảnh</button></div>
  </div>
 </div>;
}
