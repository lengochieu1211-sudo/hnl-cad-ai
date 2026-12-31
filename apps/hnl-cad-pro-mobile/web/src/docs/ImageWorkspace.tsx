import React,{useEffect,useRef,useState} from 'react';
import {ArrowLeft,Download,RotateCcw,RotateCw,ZoomIn,ZoomOut,Maximize2,Minimize2,Image as ImageIcon,Share2} from 'lucide-react';
import {saveOrDownloadFile,shareFileNative,notifyUser,registerAndroidBackHandler} from '../bridge/androidBridge';
import {readViewerState,resumeNumber,useViewerCheckpoint} from '../bridge/viewerResume';
import type {ImageInfo} from './imageFile';
type Point={x:number;y:number};
type Camera={zoom:number;x:number;y:number;rotation:number};
const initial:Camera={zoom:1,x:0,y:0,rotation:0};
const clamp=(x:number,lo:number,hi:number)=>Math.min(hi,Math.max(lo,x));
const midpoint=(a:Point,b:Point)=>({x:(a.x+b.x)/2,y:(a.y+b.y)/2});
const distance=(a:Point,b:Point)=>Math.hypot(a.x-b.x,a.y-b.y);
export function ImageWorkspace({fileName,bytes,info,resumeId,onBack,onDecoded}:{fileName:string;bytes:Uint8Array;info:ImageInfo;resumeId?:string;onBack:()=>void;onDecoded:()=>void}){
 const viewport=useRef<HTMLDivElement>(null);
 const saved=useRef(readViewerState(resumeId,'image')).current;
 const [cam,setCam]=useState<Camera>(()=>({zoom:resumeNumber(saved?.zoom,.001,32,1),x:resumeNumber(saved?.x,-100000,100000,0),y:resumeNumber(saved?.y,-100000,100000,0),rotation:[0,90,180,270].includes(Number(saved?.rotation))?Number(saved?.rotation):0}));
 const current=useRef(cam);current.current=cam;
 const update=(c:Camera)=>{current.current=c;setCam(c);};
 const [full,setFull]=useState(false),[url,setUrl]=useState(''),[error,setError]=useState('');
 useEffect(()=>registerAndroidBackHandler(()=>{if(full)setFull(false);else onBack();return true;}),[full,onBack]);
 useEffect(()=>{if(!full)return;const escape=(e:KeyboardEvent)=>{if(e.key==='Escape'){e.preventDefault();setFull(false);}};window.addEventListener('keydown',escape);return()=>window.removeEventListener('keydown',escape);},[full]);
 const [size,setSize]=useState({w:info.width,h:info.height}),[bounds,setBounds]=useState({w:1,h:1});
 const pointers=useRef(new Map<number,Point>());
 const loaded=useRef(false);
 const userMoved=useRef(!!saved);
 const fit=(rotation=0,w=size.w,h=size.h,b=bounds)=>{
  const swapped=rotation%180!==0; const ratio=Math.min((b.w-24)/(swapped?h:w),(b.h-24)/(swapped?w:h),1);
  return {zoom:Math.max(.001,ratio),x:0,y:0,rotation};
 };
 useEffect(()=>{const blob=new Blob([bytes.slice().buffer as ArrayBuffer],{type:info.mime});const u=URL.createObjectURL(blob);setUrl(u);return()=>URL.revokeObjectURL(u);},[bytes,info.mime]);
 useEffect(()=>{const el=viewport.current;if(!el)return;const resize=()=>setBounds({w:el.clientWidth,h:el.clientHeight});resize();const ro=new ResizeObserver(resize);ro.observe(el);return()=>ro.disconnect();},[]);
 useEffect(()=>{if(!userMoved.current&&bounds.w>1&&bounds.h>1)update(fit(current.current.rotation));},[bounds.w,bounds.h,size.w,size.h]);
 useViewerCheckpoint(resumeId,'image',()=>({...current.current}));
 const local=(event:{clientX:number;clientY:number})=>{const rect=viewport.current!.getBoundingClientRect();return {x:event.clientX-rect.left-rect.width/2,y:event.clientY-rect.top-rect.height/2};};
 const zoomAt=(z:number,at:Point)=>{userMoved.current=true; const c=current.current;const zoom=clamp(z,.001,32);const k=zoom/c.zoom;update({...c,zoom,x:at.x-(at.x-c.x)*k,y:at.y-(at.y-c.y)*k});};
 const rotate=(delta:number)=>{userMoved.current=true;const rotation=(current.current.rotation+delta+360)%360;update(fit(rotation));};
 const reset=()=>{userMoved.current=false;update(fit(current.current.rotation));};
 useEffect(()=>{const el=viewport.current;if(!el)return;const wheel=(e:WheelEvent)=>{e.preventDefault();zoomAt(current.current.zoom*Math.exp(-e.deltaY/500),local(e));};el.addEventListener('wheel',wheel,{passive:false});return()=>el.removeEventListener('wheel',wheel);},[]);
 const btn='h-9 w-9 shrink-0 rounded-xl bg-slate-800/80 grid place-items-center text-slate-100 active:bg-sky-700';
 const button=(label:string,Icon:React.ElementType,action:()=>void)=> <button type="button" className={btn} title={label} aria-label={label} onClick={action}><Icon className="h-4 w-4"/></button>;
 const hasNative=!!window.AndroidBridge?.shareFileBase64;
 return <div data-image-workspace className="relative flex flex-col h-full w-full bg-[#0d1219] text-slate-100 safe-top safe-bottom">
  {!full&&<header className="h-12 px-2 flex items-center gap-2 border-b border-slate-800 bg-[#141d2b] shrink-0">{button('Quay lại',ArrowLeft,onBack)}<ImageIcon className="h-4 w-4 text-sky-400 shrink-0"/><div className="min-w-0 flex-1"><div className="text-xs font-bold truncate">{fileName}</div><div className="text-[10px] text-slate-400">{size.w} × {size.h}px · {(bytes.length/1048576).toFixed(2)} MB</div></div>{button('Lưu ảnh gốc',Download,()=>saveOrDownloadFile(fileName,bytes,info.mime))}{hasNative&&button('Chia sẻ ảnh gốc',Share2,()=>shareFileNative(fileName,bytes,info.mime))}</header>}
  {!full&&<div className="flex flex-wrap gap-1.5 justify-center items-center px-2 py-1.5 bg-[#141d2b] border-b border-slate-800 shrink-0">
   {button('Thu nhỏ',ZoomOut,()=>zoomAt(current.current.zoom/1.25,{x:0,y:0}))}{button('Phóng to',ZoomIn,()=>zoomAt(current.current.zoom*1.25,{x:0,y:0}))}
   <button className="px-2 h-9 rounded-xl bg-slate-800 font-semibold text-xs" onClick={reset}>Vừa khung</button>
   <button className="px-2 h-9 rounded-xl bg-slate-800 font-semibold text-xs" onClick={()=>{userMoved.current=true;update({...current.current,zoom:1,x:0,y:0});}}>100%</button>
   {button('Xoay trái',RotateCcw,()=>rotate(-90))}{button('Xoay phải',RotateCw,()=>rotate(90))}{button('Toàn màn hình',Maximize2,()=>setFull(true))}
  </div>}
  <div data-image-viewport ref={viewport} className="relative flex-1 min-h-0 overflow-hidden bg-[#090e15]" style={{touchAction:'none',cursor:'grab'}} onDoubleClick={()=>zoomAt(current.current.zoom*1.5,{x:0,y:0})}
   onPointerDown={e=>{if((e.target as HTMLElement).closest('button'))return;if(e.pointerType==='mouse'&&e.button!==0)return; e.currentTarget.setPointerCapture(e.pointerId);pointers.current.set(e.pointerId,local(e));userMoved.current=true;}}
   onPointerMove={e=>{const map=pointers.current;const old=map.get(e.pointerId);if(!old)return;const before=[...map.values()];const next=local(e);map.set(e.pointerId,next);const after=[...map.values()];const c=current.current;
    if(before.length>=2){const d=distance(before[0],before[1]);if(d<2)return;const z=clamp(c.zoom*distance(after[0],after[1])/d,.001,32),k=z/c.zoom,a=midpoint(before[0],before[1]),b=midpoint(after[0],after[1]);update({...c,zoom:z,x:b.x-(a.x-c.x)*k,y:b.y-(a.y-c.y)*k});}
    else update({...c,x:c.x+next.x-old.x,y:c.y+next.y-old.y});}}
   onPointerUp={e=>pointers.current.delete(e.pointerId)} onPointerCancel={e=>pointers.current.delete(e.pointerId)} onLostPointerCapture={e=>pointers.current.delete(e.pointerId)}>
   {url&&!error&&<img data-view-image alt={fileName} src={url} draggable={false} className="absolute pointer-events-none select-none max-w-none" style={{width:size.w,height:size.h,left:'50%',top:'50%',transformOrigin:'center',transform:`translate(calc(-50% + ${cam.x}px),calc(-50% + ${cam.y}px)) rotate(${cam.rotation}deg) scale(${cam.zoom})`}} onLoad={e=>{const img=e.currentTarget;setSize({w:img.naturalWidth,h:img.naturalHeight});if(!loaded.current){loaded.current=true;onDecoded();}}} onError={()=>{setError('Không thể giải mã ảnh này. Tệp có thể bị hỏng hoặc không được thiết bị hỗ trợ.');notifyUser('Không đọc được ảnh.');}}/>}
   {error&&<div role="alert" className="absolute inset-0 grid place-items-center p-4 text-center text-xs text-rose-300">{error}</div>}
   {full&&<div className="absolute top-2 right-2" onDoubleClick={e=>e.stopPropagation()}>{button('Thoát toàn màn hình',Minimize2,()=>setFull(false))}</div>}
   {!error&&<span className="absolute bottom-2 right-2 text-[10px] rounded bg-slate-950/80 p-1.5" data-image-zoom>{Math.round(cam.zoom*100)}%</span>}
  </div>
 </div>;
}
