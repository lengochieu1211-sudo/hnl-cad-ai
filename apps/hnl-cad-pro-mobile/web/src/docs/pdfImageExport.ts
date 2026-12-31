export const PDF_EXPORT_MAX_PAGES=100;
export const PDF_EXPORT_MAX_PIXELS=24_000_000;
export const PDF_EXPORT_MAX_BYTES=32*1024*1024;
export type ImageFormat='png'|'jpeg';
export function parsePdfPages(input:string,total:number):number[]{
 if(!input.trim())throw new Error('Nhập số trang cần xuất.');
 const pages=new Set<number>();
 for(const part of input.split(',')){
  const m=part.trim().match(/^(\d+)(?:\s*-\s*(\d+))?$/);
  if(!m)throw new Error('Nhập phạm vi như 1-3,5.');
  const a=Number(m[1]),b=Number(m[2]??m[1]);
  if(!Number.isSafeInteger(a)||!Number.isSafeInteger(b)||a<1||b<a||b>total)throw new Error(`Trang phải nằm trong 1–${total}.`);
  if(b-a+1>PDF_EXPORT_MAX_PAGES)throw new Error('Mỗi lượt tối đa 100 trang. Vui lòng chia phạm vi.');
  for(let n=a;n<=b;n++){pages.add(n);if(pages.size>PDF_EXPORT_MAX_PAGES)throw new Error('Mỗi lượt tối đa 100 trang. Vui lòng chia phạm vi.');}
 }
 return [...pages].sort((a,b)=>a-b);
}
export function pdfExportDimensions(w:number,h:number,dpi:number){
 if(![72,150,200,300].includes(dpi)||!Number.isFinite(w)||!Number.isFinite(h)||w<=0||h<=0)throw new Error('Kích thước trang hoặc DPI không hợp lệ.');
 const width=Math.max(1,Math.round(w*dpi/72)),height=Math.max(1,Math.round(h*dpi/72));
 if(width*height>PDF_EXPORT_MAX_PIXELS||Math.max(width,height)>8192)throw new Error('Trang quá lớn ở DPI này. Hãy chọn DPI thấp hơn.');
 return {width,height,scale:dpi/72};
}
const crc32=(u:Uint8Array)=>{let crc=0xffffffff;for(const b of u){crc^=b;for(let k=0;k<8;k++)crc=(crc>>>1)^((crc&1)?0xedb88320:0);}return (crc^0xffffffff)>>>0;};
const join=(parts:Uint8Array[])=>{const out=new Uint8Array(parts.reduce((s,p)=>s+p.length,0));let o=0;for(const p of parts){out.set(p,o);o+=p.length;}return out;};
/** Canvas encoders often use a 96 dpi metadata default. Rewrite the density to match actual raster pixels. */
export function setImageDpi(bytes:Uint8Array,format:ImageFormat,dpi:number):Uint8Array{
 if(format==='png'){
  if(bytes.length<33||bytes[0]!==137||bytes[1]!==80)throw new Error('Mã hóa PNG không hợp lệ.');
  const v=new DataView(bytes.buffer,bytes.byteOffset,bytes.byteLength),ppm=Math.round(dpi/0.0254);
  const c=new Uint8Array(21),d=new DataView(c.buffer);d.setUint32(0,9);c.set([112,72,89,115],4);d.setUint32(8,ppm);d.setUint32(12,ppm);c[16]=1;d.setUint32(17,crc32(c.subarray(4,17)));
  const parts=[bytes.subarray(0,8)];let i=8,inserted=false,ended=false;
  while(i+12<=bytes.length){const len=v.getUint32(i),end=i+len+12;if(end>bytes.length)throw new Error('PNG bị lỗi khi xuất.');
   const type=String.fromCharCode(...bytes.subarray(i+4,i+8));if(type!=='pHYs')parts.push(bytes.subarray(i,end));
   if(type==='IHDR'&&!inserted){parts.push(c);inserted=true;}i=end;if(type==='IEND'){ended=true;break;}
  }
  if(!inserted||!ended)throw new Error('PNG thiếu dữ liệu khi xuất.');return join(parts);
 }
 if(bytes.length<4||bytes[0]!==255||bytes[1]!==216)throw new Error('Mã hóa JPEG không hợp lệ.');
 // Standard APP0 JFIF marker at start of encoder output; replace density, or insert an APP0 marker.
 if(bytes.length>=20&&bytes[2]===255&&bytes[3]===224&&String.fromCharCode(...bytes.subarray(6,11))==='JFIF\x00'){
  const out=bytes.slice();out[13]=1;const d=new DataView(out.buffer);d.setUint16(14,dpi);d.setUint16(16,dpi);return out;
 }
 const app=Uint8Array.from([255,224,0,16,74,70,73,70,0,1,1,1,dpi>>8,dpi&255,dpi>>8,dpi&255,0,0]);
 return join([bytes.subarray(0,2),app,bytes.subarray(2)]);
}
export function pdfImageName(name:string,page:number,format:ImageFormat){
 const base=name.replace(/\.pdf$/i,'').replace(/[\\/:*?"<>|\u0000-\u001f]/g,'_').trim().slice(0,120)||'PDF';
 return `${base}_trang_${String(page).padStart(3,'0')}.${format==='jpeg'?'jpg':'png'}`;
}
