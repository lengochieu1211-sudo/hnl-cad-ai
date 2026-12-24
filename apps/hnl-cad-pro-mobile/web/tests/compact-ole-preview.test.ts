import assert from 'node:assert/strict';
import {withCompactOlePreview} from '../src/cad2d/compactOlePreview';
const bytes=new Uint8Array(1000000);for(let i=0;i<128;i++)bytes[i]=i;
let legacy=0;
const reader={dwg_entity_ole2frame_get_data(){return bytes;},dwg_entity_oleframe_get_data(){legacy++;return bytes;}};
const original=reader.dwg_entity_ole2frame_get_data;
withCompactOlePreview(reader,()=>{
 const view=reader.dwg_entity_ole2frame_get_data();assert.equal(view!.byteLength,128);
 assert.deepEqual([...view!],[...bytes.subarray(0,128)]);
 assert.equal(reader.dwg_entity_oleframe_get_data(),null);
});
assert.equal(reader.dwg_entity_ole2frame_get_data,original);assert.equal(reader.dwg_entity_oleframe_get_data(),bytes);assert.equal(legacy,1);
assert.throws(()=>withCompactOlePreview(reader,()=>{throw Error('fixture');}));
assert.equal(reader.dwg_entity_ole2frame_get_data(),bytes);
console.log('PASS compact OLE metadata header, no legacy blob conversion, restoration on success/failure');
