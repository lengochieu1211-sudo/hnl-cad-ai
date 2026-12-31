/** Lightweight, local-only raster image routing. Read dimensions before handing a file to the decoder. */
export const IMAGE_MIME: Readonly<Record<string,string>> = Object.freeze({
  jpg:'image/jpeg', jpeg:'image/jpeg', jfif:'image/jpeg', png:'image/png', webp:'image/webp', gif:'image/gif', bmp:'image/bmp',
});
export const IMAGE_MAX_BYTES = 40 * 1024 * 1024;
export const IMAGE_MAX_PIXELS = 40_000_000;
export const imageExt = (name:string) => (name.split('.').pop() || '').toLowerCase();
export function imageMime(name:string) { return isRasterImage(name) ? IMAGE_MIME[imageExt(name)] : undefined; }
export function isRasterImage(name:string) { return Object.hasOwn(IMAGE_MIME,imageExt(name)); }
export function isOtherImage(name:string) { return ['heic','heif','avif','tiff','tif','ico','svg','raw','dng'].includes(imageExt(name)); }
export type ImageInfo = { mime:string; width:number; height:number };
export function inspectImage(name:string, bytes:Uint8Array):ImageInfo {
  const mime=imageMime(name);
  if(!mime)throw new Error('Định dạng ảnh chưa được hỗ trợ.');
  if(bytes.length===0||bytes.length>IMAGE_MAX_BYTES)throw new Error('Ảnh vượt giới hạn 40 MB hoặc tệp rỗng.');
  const v=new DataView(bytes.buffer,bytes.byteOffset,bytes.byteLength);
  const str=(i:number,n:number)=>String.fromCharCode(...bytes.subarray(i,i+n));
  const fail=():never=>{throw new Error('Ảnh không hợp lệ hoặc không khớp định dạng tệp.');};
  let width=0,height=0;
  if(mime==='image/png'){
    if(bytes.length<24||str(0,8)!=='\x89PNG\x0d\x0a\x1a\x0a'||str(12,4)!=='IHDR')return fail();
    width=v.getUint32(16);height=v.getUint32(20);
  }else if(mime==='image/gif'){
    if(bytes.length<10||!['GIF87a','GIF89a'].includes(str(0,6)))return fail();
    width=v.getUint16(6,true);height=v.getUint16(8,true);
  }else if(mime==='image/bmp'){
    if(bytes.length<26||str(0,2)!=='BM')return fail();
    const dib=v.getUint32(14,true);
    if(dib===12){width=v.getUint16(18,true);height=v.getUint16(20,true);}
    else if(dib>=40){width=v.getInt32(18,true);height=Math.abs(v.getInt32(22,true));}
    else return fail();
  }else if(mime==='image/jpeg'){
    if(bytes.length<4||bytes[0]!==0xff||bytes[1]!==0xd8)return fail();
    let i=2;
    while(i+3<bytes.length){
      if(bytes[i++]!==0xff)return fail();
      while(i<bytes.length&&bytes[i]===0xff)i++;
      const marker=bytes[i++];
      if(marker===0xda||marker===0xd9)break;
      if(marker===1||(marker>=0xd0&&marker<=0xd7))continue;
      if(i+2>bytes.length)return fail();
      const n=v.getUint16(i);
      if(n<2||i+n>bytes.length)return fail();
      if([0xc0,0xc1,0xc2,0xc3,0xc5,0xc6,0xc7,0xc9,0xca,0xcb,0xcd,0xce,0xcf].includes(marker)){
        if(n<8)return fail();
        height=v.getUint16(i+3);width=v.getUint16(i+5);break;
      }
      i+=n;
    }
  }else if(mime==='image/webp'){
    if(bytes.length<30||str(0,4)!=='RIFF'||str(8,4)!=='WEBP')return fail();
    const tag=str(12,4);
    if(tag==='VP8X'){width=1+bytes[24]+bytes[25]*256+bytes[26]*65536;height=1+bytes[27]+bytes[28]*256+bytes[29]*65536;}
    else if(tag==='VP8L'&&bytes[20]===0x2f){const bits=v.getUint32(21,true);width=(bits&0x3fff)+1;height=((bits>>>14)&0x3fff)+1;}
    else if(tag==='VP8 '&&str(23,3)==='\x9d\x01\x2a'){width=v.getUint16(26,true)&0x3fff;height=v.getUint16(28,true)&0x3fff;}
    else return fail();
  }
  if(!Number.isInteger(width)||!Number.isInteger(height)||width<1||height<1)return fail();
  if(width*height>IMAGE_MAX_PIXELS||Math.max(width,height)>32768)throw new Error('Ảnh quá lớn để hiển thị an toàn trên thiết bị. Hãy giảm độ phân giải ảnh.');
  return {mime,width,height};
}


/** Bound a native provider's streaming response even if it omits or lies about Content-Length. */
export async function readBoundedImageResponse(response:Response,limit=IMAGE_MAX_BYTES):Promise<Uint8Array>{
 const tooLarge=()=>new Error('Ảnh vượt giới hạn 40 MB.');
 const declared=response.headers.get('content-length');
 if(declared!==null&&Number(declared)>limit){void response.body?.cancel().catch(()=>{});throw tooLarge();}
 const reader=response.body?.getReader();
 if(!reader)throw new Error('Không thể đọc luồng ảnh.');
 let total=0;const chunks:Uint8Array[]=[];
 try{
  for(;;){
   const {done,value}=await reader.read();if(done)break;
   total+=value.byteLength;if(total>limit){void reader.cancel().catch(()=>{});throw tooLarge();}
   chunks.push(value);
  }
  const out=new Uint8Array(total);let offset=0;
  for(const chunk of chunks){out.set(chunk,offset);offset+=chunk.byteLength;}
  return out;
 }finally{reader.releaseLock();}
}
