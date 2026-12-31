import assert from 'node:assert/strict';
import {OpenRequestGate} from '../src/bridge/openRequestGate.ts';
import {registerNativeFileReceiver, cancelNativeFileTransfer, isNativeFileUrl} from '../src/bridge/androidBridge.ts';

let count=0;
async function check(name, fn) { await fn(); count++; console.log('PASS', name); }
function deferred() { let resolve,reject; const promise=new Promise((a,b)=>{resolve=a;reject=b;});return {promise,resolve,reject}; }
const gate=new OpenRequestGate();
await check('latest selection wins even when previous read completes last', async()=>{
  const a=gate.begin(), slow=deferred(), committed=[];
  const work=slow.promise.then(()=>{if(gate.isCurrent(a)) committed.push('A');});
  const b=gate.begin(); assert(a.signal.aborted); assert(gate.isCurrent(b)); committed.push('B'); gate.finish(b);
  slow.resolve(); await work; assert.deepEqual(committed,['B']);
});
await check('cancel also invalidates work awaiting parser or IndexedDB',()=>{
  const a=gate.begin(); gate.cancel(); assert(a.signal.aborted); assert(!gate.isCurrent(a)); assert(!gate.busy);
});
await check('stale finalizer cannot clear newest progress',()=>{
  const a=gate.begin(),b=gate.begin(); assert(!gate.finish(a)); assert(gate.busy); assert(gate.finish(b)); assert(!gate.busy);
});
await check('new drawing/session keys are unique and initial restore gate stays claimed',()=>{
  const g=new OpenRequestGate(); assert(!g.hasStarted);const a=g.begin();g.finish(a);const b=g.begin();
  assert.notEqual(a.generation,b.generation); assert(g.hasStarted);
});

const base='https://appassets.androidplatform.net/native-file/';
const aUrl=base+'12345678-1234-1234-1234-123456789abc';
const bUrl=base+'87654321-1234-1234-1234-123456789abc';
await check('local file endpoint accepts UUID only',()=>{
  assert(isNativeFileUrl(aUrl));assert(isNativeFileUrl(bUrl));
  for(const url of ['https://evil.invalid/native-file/12345678-1234-1234-1234-123456789abc',
    'http://appassets.androidplatform.net/native-file/12345678-1234-1234-1234-123456789abc',
    'https://appassets.androidplatform.net:444/native-file/12345678-1234-1234-1234-123456789abc',
    'https://user@appassets.androidplatform.net/native-file/12345678-1234-1234-1234-123456789abc',
    aUrl+'?x=1',aUrl+'#x',base+'not-uuid','content://provider/file','file:///data/local'])
    assert(!isNativeFileUrl(url),url);
});
globalThis.window={AndroidBridge:{checkPendingIntentFile:()=>false}};
const delivered=[],errors=[],reads=new Map(),signals=new Map();
globalThis.fetch=async (url, options)=>{
  signals.set(url,options.signal);
  const task=reads.get(url);assert(task,'unexpected fetch: '+url);
  if(task.response)return task.response;
  return {ok:true,arrayBuffer:()=>task.promise};
};
registerNativeFileReceiver(
  (file,ticket)=>{if(gate.isCurrent(ticket)){delivered.push([file.name,[...file.bytes]]);gate.finish(ticket);}},
  ()=>{cancelNativeFileTransfer();return gate.begin();},
  (name,ticket)=>{if(gate.isCurrent(ticket)){errors.push(name);gate.finish(ticket);}},
);
await check('native second open aborts old transfer and discards out of order completion',async()=>{
  const slow=deferred(),fast=deferred();reads.set(aUrl,slow);reads.set(bUrl,fast);
  const first=window.__onAndroidFileUrl('A.dwg',aUrl);await Promise.resolve();
  const second=window.__onAndroidFileUrl('B.dxf',bUrl);await Promise.resolve();
  assert(signals.get(aUrl).aborted);fast.resolve(Uint8Array.of(2).buffer);await second;
  slow.resolve(Uint8Array.of(1).buffer);await first;
  assert.deepEqual(delivered,[['B.dxf',[2]]]);assert.deepEqual(errors,[]);
});
await check('cancel during native bytes read does not open or report stale error',async()=>{
  const slow=deferred();reads.set(aUrl,slow);const work=window.__onAndroidFileUrl('Cancel.pdf',aUrl);
  await Promise.resolve();cancelNativeFileTransfer();gate.cancel();slow.reject(new Error('read failed'));await work;
  assert(signals.get(aUrl).aborted);assert.equal(delivered.length,1);assert.equal(errors.length,0);
});
await check('invalid URL denied before any fetch and reported to current open',async()=>{
  const before=signals.size;await window.__onAndroidFileUrl('bad','https://example.invalid/file');
  assert.equal(signals.size,before);assert.deepEqual(errors,['bad']);
});
await check('legacy base64 opens still work',()=>{
  window.__onAndroidFileSelected('legacy.dxf','AQI=');assert.deepEqual(delivered.at(-1),['legacy.dxf',[1,2]]);
});
await check('legacy ordered chunks reject obsolete transfer after new selection',()=>{
  window.__onAndroidFileChunk('old.dwg',0,2,'AQ','old');
  window.__onAndroidFileSelected('new.dwg','Aw==');
  window.__onAndroidFileChunk('old.dwg',1,2,'I=','old');
  assert.deepEqual(delivered.at(-1),['new.dwg',[3]]);
});
await check('legacy chunks assemble ordered data and do not duplicate chunk',()=>{
  window.__onAndroidFileChunk('chunks.dxf',0,2,'AQ','new');
  window.__onAndroidFileChunk('chunks.dxf',1,2,'I=','new');
  assert.deepEqual(delivered.at(-1),['chunks.dxf',[1,2]]);
});
await check('native oversized image refused before arrayBuffer and valid image streams',async()=>{
 let cancelled=false;
 reads.set(aUrl,{response:new Response(new ReadableStream({cancel(){cancelled=true;}}),{headers:{'Content-Length':String(40*1024*1024+1)}})});
 await window.__onAndroidFileUrl('large.png',aUrl);
 assert(cancelled);assert.equal(errors.at(-1),'large.png');
 reads.set(bUrl,{response:new Response(Uint8Array.of(4,5,6))});
 await window.__onAndroidFileUrl('valid.jpg',bUrl);
 assert.deepEqual(delivered.at(-1),['valid.jpg',[4,5,6]]);
});
console.log(`Open request regression: ${count}/${count} PASS`);
