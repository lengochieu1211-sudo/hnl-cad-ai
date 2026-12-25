import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {createExtractorFromData} from 'node-unrar-js';
import SevenZip from '7z-wasm';
import {listRarMembers,readSelectedRar,parseSevenZipList,readSelectedSevenZip,safeLazyArchivePath} from '../src/docs/lazyArchiveMembers';
const fixture=(name:string)=>new URL('./fixtures/archive-unrar/'+name,import.meta.url);
const rar=async(name:string,password?:string)=>createExtractorFromData({data:Uint8Array.from(readFileSync(fixture(name))).buffer,password});
const list=listRarMembers(await rar('FolderTest.rar'));
assert.equal(list.length,5);
const long=list.find(m=>m.path.endsWith('long.txt'))!;assert.equal(long.size,1049076);
const short=list.find(m=>m.path.endsWith('2中文.txt'))!;
assert.equal(readSelectedRar(await rar('FolderTest.rar'),short).length,15);
assert.equal(readSelectedRar(await rar('FolderTest.rar'),long).length,1049076);
const wrongRar=await rar('FolderTest.rar');assert.throws(()=>readSelectedRar(wrongRar,{...long,size:10}));
const empty=listRarMembers(await rar('WithComment.rar'))[0];assert.equal(readSelectedRar(await rar('WithComment.rar'),empty).length,0);
const encrypted=listRarMembers(await rar('HeaderEnc1234.rar','1234'));
assert(encrypted.every(x=>x.encrypted));
assert.equal(readSelectedRar(await rar('HeaderEnc1234.rar','1234'),encrypted.find(m=>m.size===5)!,'1234').length,5);
const lines:string[]=[];const z=await SevenZip({print:s=>lines.push(s),printErr:()=>{}});
z.FS.mkdir('/in');z.FS.mkdir('/out');z.FS.mkdir('/src');z.FS.mkdir('/src/sub');
const payload=new TextEncoder().encode('hello 7z');z.FS.writeFile('/src/sub/a.txt',payload);z.FS.writeFile('/src/b.txt',new Uint8Array(0));
z.FS.chdir('/src');assert.equal(z.callMain(['a','/in/test.7z','sub','b.txt','-y']) as unknown as number,0);
lines.length=0;assert.equal(z.callMain(['l','-slt','-ba','-bd','/in/test.7z']) as unknown as number,0);
const members=parseSevenZipList(lines);assert.equal(members.length,3);assert.equal(members.find(m=>m.path==='sub')?.isDir,true);
const file=members.find(m=>m.path==='sub/a.txt')!;
assert.deepEqual(readSelectedSevenZip(z,'/in/test.7z',file),payload);
const empty7=members.find(m=>m.path==='b.txt')!;assert.equal(readSelectedSevenZip(z,'/in/test.7z',empty7).length,0);
// Expected rejected native extraction can set Node's global exitCode via Emscripten.
const exitBefore=process.exitCode;assert.throws(()=>readSelectedSevenZip(z,'/in/test.7z',{...file,size:2}));process.exitCode=exitBefore;
assert.throws(()=>safeLazyArchivePath('../a',false));
assert.throws(()=>parseSevenZipList(['Path = x','Size = 0','Path = y']));
// Header-encrypted 7z: list requires correct password, then extract a single
// selected file in a fresh virtual output directory.
const encLines:string[]=[];const enc=await SevenZip({print:s=>encLines.push(s),printErr:()=>{}});
enc.FS.mkdir('/in');enc.FS.mkdir('/out');enc.FS.mkdir('/src');enc.FS.writeFile('/src/中文.txt',payload);
enc.FS.chdir('/src');assert.equal(enc.callMain(['a','/in/encrypted.7z','中文.txt','-p1234','-mhe=on','-y']) as unknown as number,0);
encLines.length=0;assert.equal(enc.callMain(['l','-slt','-ba','-bd','-p1234','/in/encrypted.7z']) as unknown as number,0);
const encFile=parseSevenZipList(encLines)[0];assert(encFile.encrypted);
assert.deepEqual(readSelectedSevenZip(enc,'/in/encrypted.7z',encFile,'1234'),payload);
assert.throws(()=>readSelectedSevenZip(enc,'/in/encrypted.7z',encFile),/mật khẩu/);

console.log('PASS actual RAR selected/empty/encrypted and bounded invalid size; actual 7z metadata and selected/empty/bounded writes');
