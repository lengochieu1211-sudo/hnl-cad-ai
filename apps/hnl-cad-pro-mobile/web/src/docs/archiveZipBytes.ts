import type { JSZipObject } from 'jszip';

/** A native viewer keeps the full opened member in memory. Bound ZIP member
 * inflation before and during extraction, rather than after accumulating it. */
export const ZIP_MEMBER_MAX_BYTES = 128 * 1024 * 1024;
interface ZipByteStream {
  on(event: 'data', listener: (data: Uint8Array)=>void): ZipByteStream;
  on(event: 'end', listener: ()=>void): ZipByteStream;
  on(event: 'error', listener: (error: unknown)=>void): ZipByteStream;
  pause(): ZipByteStream;
  resume(): ZipByteStream;
}

export async function zipMemberSize(file: JSZipObject): Promise<number> {
  if (file.dir) return 0;
  const source = (file as unknown as {_data?:{uncompressedSize?:number}|Promise<unknown>})._data;
  if (source && 'uncompressedSize' in source && typeof source.uncompressedSize === 'number') return source.uncompressedSize;
  // JSZip replaces compressed empty members with a resolved empty payload.
  if (source instanceof Promise) {
    const prepared=await source;
    if (prepared === '' || (prepared instanceof Uint8Array && prepared.length===0)) return 0;
  }
  return NaN;
}
export function readBoundedZipMember(file: JSZipObject, expected:number, max=ZIP_MEMBER_MAX_BYTES):Promise<Uint8Array> {
  if (!Number.isSafeInteger(expected)||expected<0||expected>max)
    return Promise.reject(new Error('Tệp trong gói ZIP quá lớn hoặc thiếu kích thước an toàn để mở.'));
  return new Promise((resolve,reject)=>{
    const source=file as JSZipObject & {internalStream?: (output:'uint8array')=>ZipByteStream};
    if(typeof source.internalStream!=='function'){reject(new Error('Bộ đọc ZIP không hỗ trợ giải nén giới hạn.'));return;}
    const stream=source.internalStream('uint8array');
    // The declared limit is validated before allocating any output. A lying
    // archive cannot make the destination grow.
    let output:Uint8Array|null=new Uint8Array(expected),pos=0,done=false;
    const fail=(error:unknown)=>{
      if(done)return;done=true;output=null;stream.pause();
      reject(error instanceof Error?error:new Error('Không giải nén được đầy đủ tệp ZIP.'));
    };
    stream.on('data',data=>{
      if(done||!output)return;
      if(pos+data.length>expected||pos+data.length>max){fail(new Error('Kích thước thực của tệp ZIP vượt giới hạn.'));return;}
      output.set(data,pos);pos+=data.length;
    });
    stream.on('error',fail);
    stream.on('end',()=>{
      if(done||!output)return;
      if(pos!==expected){fail(new Error('Kích thước giải nén ZIP không khớp.'));return;}
      done=true;const bytes=output;output=null;resolve(bytes);
    });
    stream.resume();
  });
}
