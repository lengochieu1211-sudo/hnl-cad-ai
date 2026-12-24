/** LibreDWG 0.9.14 converts complete embedded OLE payloads to hex strings.
 * This viewer cannot open OLE. Preserve the 128-byte OLE2FRAME geometry header
 * for the converter and do not construct unused multi-megabyte payload strings.
 * Original DWG bytes remain unchanged. Scope the override strictly to the
 * synchronous conversion; if a getter is unavailable, leave it unchanged.
 */
type BinaryGetter=(...args:any[])=>Uint8Array|null;
type OleReader={dwg_entity_ole2frame_get_data?:BinaryGetter;dwg_entity_oleframe_get_data?:BinaryGetter};
export function withCompactOlePreview<R>(reader:OleReader,convert:()=>R):R {
 const restorers:(()=>void)[]=[];
 const install=(key:keyof OleReader,transform:(original:BinaryGetter,args:any[])=>Uint8Array|null)=>{
  const original=reader[key];if(typeof original!=='function')return;
  const descriptor=Object.getOwnPropertyDescriptor(reader,key);
  try {
   Object.defineProperty(reader,key,{configurable:true,writable:true,value:(...args:any[])=>transform(original,args)});
   restorers.push(()=>{if(descriptor)Object.defineProperty(reader,key,descriptor);else delete reader[key];});
  }catch{/* Fail open: use standard converter if the runtime forbids override. */}
 };
 install('dwg_entity_ole2frame_get_data',(original,args)=>{
  const bytes=original.apply(reader,args);
  return bytes instanceof Uint8Array?bytes.subarray(0,128):bytes;
 });
 // Legacy OLEFRAME conversion has no corners, only an unused payload.
 install('dwg_entity_oleframe_get_data',()=>null);
 try{return convert();}finally{for(let i=restorers.length-1;i>=0;i--)restorers[i]();}
}
