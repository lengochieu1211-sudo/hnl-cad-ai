import type { createExtractorFromData } from 'node-unrar-js';
import type { SevenZipModule, FileSystem, FSStream } from '7z-wasm';
import { ZIP_MEMBER_MAX_BYTES } from './archiveZipBytes';

export interface ListedArchiveMember { rawPath:string; path:string; size:number; isDir:boolean; encrypted?:boolean }
const MAX_LIST_ENTRIES=10_000;
const memberLimit=(size:number)=>Number.isSafeInteger(size)&&size>=0&&size<=ZIP_MEMBER_MAX_BYTES;
const fail=(message:string):never=>{throw new Error(message);};
export function safeLazyArchivePath(raw:string,isDir:boolean):string {
  const path=raw.replace(/\\/g,'/').replace(isDir?/\/$/:/$^/,'');
  if(!path||path.length>512||path.split('/').length>24||path.startsWith('@')||
      path.split('/').some(p=>!p||p==='.'||p==='..'||p.length>128||/[\u0000-\u001f\u007f:*?"<>|]/u.test(p)||p!==p.trim()||p.endsWith('.')))
    fail('Gói nén có đường dẫn không an toàn hoặc chưa hỗ trợ.');
  return path;
}
function validateMembers(list:ListedArchiveMember[]):ListedArchiveMember[] {
  if(list.length>MAX_LIST_ENTRIES)fail('Gói nén chứa quá nhiều mục để xem trên thiết bị.');
  const seen=new Set<string>();
  for(const m of list){
    if(!Number.isSafeInteger(m.size)||m.size<0) fail('Không xác định được kích thước tệp trong gói nén.');
    const key=m.path.normalize('NFC').toLowerCase();
    if(seen.has(key))fail('Gói nén có đường dẫn trùng hoặc không rõ ràng.');
    seen.add(key);
  }
  return list;
}
type RarExtractor=Awaited<ReturnType<typeof createExtractorFromData>>;
/** Consume the native generator once, without extracting file payloads. */
export function listRarMembers(extractor:RarExtractor):ListedArchiveMember[]{
  const headers:ListedArchiveMember[]=[];let count=0;let invalid:unknown;
  // Consume the native generator to its end so its internal archive closes.
  // Do not retain an unbounded list or throw mid-iteration on a bad path.
  for(const h of extractor.getFileList().fileHeaders){
    count++;if(count>MAX_LIST_ENTRIES||invalid)continue;
    try{headers.push({rawPath:h.name,path:safeLazyArchivePath(h.name,h.flags.directory),size:h.flags.directory?0:h.unpSize,isDir:h.flags.directory,encrypted:h.flags.encrypted});}catch(error){invalid=error;}
  }
  if(invalid)throw invalid;
  if(count>MAX_LIST_ENTRIES)fail('Gói nén chứa quá nhiều mục để xem trên thiết bị.');
  return validateMembers(headers);
}
/** node-unrar-js 2.0.2 dispatches decoded bytes through instance write().
 * Limit that callback before materialization and restore it even on failure. */
export function readSelectedRar(extractor:RarExtractor,m:ListedArchiveMember,password?:string):Uint8Array {
  if(m.isDir||!memberLimit(m.size))fail('Tệp RAR vượt giới hạn 128 MiB hoặc thiếu kích thước.');
  if(m.encrypted&&!password)fail('Tệp RAR yêu cầu mật khẩu.');
  const io=extractor as unknown as {write?:(fd:number,buf:number,size:number)=>boolean};
  const original=io.write;
  if(typeof original!=='function')fail('Bộ đọc RAR không hỗ trợ giới hạn giải nén.');
  let written=0,overflow=false;
  io.write=function(fd,buf,size){
    if(!Number.isSafeInteger(size)||size<0||written+size>m.size||written+size>ZIP_MEMBER_MAX_BYTES){overflow=true;return false;}
    written+=size;
    return original!.call(this,fd,buf,size);
  };
  try{
    const files=[...extractor.extract({files:[m.rawPath],password}).files];
    const entry=files[0],bytes=entry?.extraction;
    if(overflow||files.length!==1||entry.fileHeader.name!==m.rawPath||!(bytes instanceof Uint8Array)||bytes.length!==m.size)
      fail('Không giải nén được đầy đủ tệp RAR hoặc kích thước không khớp.');
    return bytes!;
  }finally{io.write=original;}
}
/** 7-Zip technical listing, with -ba and -bd to suppress header/progress.
 * Strict fields prevent a malformed listing selecting different members. */
export function parseSevenZipList(lines:string[]):ListedArchiveMember[]{
  const records:ListedArchiveMember[]=[];let fields:Record<string,string>=Object.create(null);
  const end=()=>{
    if(!Object.keys(fields).length)return;
    if(!('Path' in fields)||!/^\d+$/.test(fields.Size??''))fail('Không đọc được danh sách tệp 7z an toàn.');
    const attributes=fields.Attributes??'';
    if(fields['Symbolic Link']!==undefined||fields['Hard Link']!==undefined||/\s[lbcps]/.test(attributes))fail('Gói 7z chứa liên kết hoặc tệp đặc biệt chưa hỗ trợ.');
    let dir:boolean;
    if(fields.Folder==='+'||/^D(?:\s|$)/i.test(attributes))dir=true;
    else if(fields.Folder==='-'||/^[A-Z_]+(?:\s|$)/i.test(attributes)||attributes==='')dir=false;
    else fail('Không xác định được loại mục 7z.');
    const n=Number(fields.Size);
    records.push({rawPath:fields.Path,path:safeLazyArchivePath(fields.Path,dir!),size:dir!?0:n,isDir:dir!,encrypted:fields.Encrypted==='+'});
    if(records.length>MAX_LIST_ENTRIES)fail('Gói nén chứa quá nhiều mục để xem trên thiết bị.');
    fields=Object.create(null);
  };
  for(const line of lines.flatMap(l=>l.replace(/\r/g,'').split('\n'))){
    if(line===''){end();continue;}
    // Progress should be disabled; reject unexpected text instead of guessing.
    const at=line.indexOf(' = ');if(at<1)fail('Danh sách 7z không hợp lệ.');
    const key=line.slice(0,at),value=line.slice(at+3);
    if(Object.hasOwn(fields,key))fail('Danh sách 7z có trường trùng.');
    fields[key]=value;
  }
  end();return validateMembers(records);
}
type FileSystemRuntime=FileSystem&{getStream?:(fd:number)=>{path?:string;position?:number}|undefined};
type StreamRuntime=FSStream&{path?:string;position?:number};
/** Limit writes from the pinned 7z WASM virtual file system. No host FS is mounted.
 * Allow one exact output path, bound writer and preallocation/truncation. */
export function withSevenZipWriteLimit<T>(fs:FileSystem,m:ListedArchiveMember,action:()=>T):T {
  const r=fs as FileSystemRuntime;const target='/out/'+m.path;
  const write=r.write,truncate=r.truncate,ftruncate=r.ftruncate,allocate=r.allocate,symlink=r.symlink;
  if(typeof write!=='function'||typeof truncate!=='function'||typeof ftruncate!=='function'||typeof symlink!=='function')fail('Bộ đọc 7z không hỗ trợ giới hạn giải nén.');
  const allowed=(path:string|undefined,end:number)=>{
    if(path?.startsWith('/dev/'))return;
    if(path!==target||!Number.isSafeInteger(end)||end<0||end>m.size||end>ZIP_MEMBER_MAX_BYTES)
      fail('Dữ liệu 7z vượt giới hạn hoặc ghi ngoài mục đã chọn.');
  };
  r.write=function(stream,buffer,offset,length,position,canOwn){
    const s=stream as StreamRuntime;allowed(s.path,(position??s.position??NaN)+length);
    return write.call(this,stream,buffer,offset,length,position,canOwn);
  };
  r.truncate=function(path,len){allowed(path,len);return truncate.call(this,path,len);};
  r.ftruncate=function(fd,len){allowed(r.getStream?.(fd)?.path,len);return ftruncate.call(this,fd,len);};
  if(typeof allocate==='function')r.allocate=function(stream,offset,length){allowed((stream as StreamRuntime).path,offset+length);return allocate.call(this,stream,offset,length);};
  r.symlink=function(){return fail('Gói 7z chứa liên kết chưa được hỗ trợ.');};
  try{return action();}finally{r.write=write;r.truncate=truncate;r.ftruncate=ftruncate;if(typeof allocate==='function')r.allocate=allocate;r.symlink=symlink;}
}
export function readSelectedSevenZip(z:SevenZipModule,input:string,m:ListedArchiveMember,password?:string):Uint8Array{
  if(m.isDir||!memberLimit(m.size)||safeLazyArchivePath(m.rawPath,false)!==m.path)fail('Tệp 7z vượt giới hạn 128 MiB hoặc đường dẫn không hợp lệ.');
  if(m.encrypted&&!password)fail('Tệp 7z yêu cầu mật khẩu.');
  const args=['x',input,'-o/out','-y','-spd','-bd',...(password?['-p'+password]:[]),'--',m.rawPath];
  // 7z-wasm d.ts returns void; the pinned runtime actually returns its exit code.
  const exit=withSevenZipWriteLimit(z.FS,m,()=>z.callMain(args) as unknown as number);
  if(exit!==0)fail(m.encrypted?'Không giải nén được mục 7z hoặc mật khẩu không đúng.':'Không giải nén được đầy đủ mục 7z.');
  const path='/out/'+m.path,stat=z.FS.lstat(path);
  if(!z.FS.isFile(stat.mode)||z.FS.isLink(stat.mode)||stat.size!==m.size)
    fail('Kích thước thực của mục 7z không khớp.');
  return new Uint8Array(z.FS.readFile(path));
}
