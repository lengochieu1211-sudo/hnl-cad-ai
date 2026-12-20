import assert from 'node:assert/strict';
import { parseDxfString } from '../src/cad2d/dxfParser';
import { convertDwgEntity } from '../src/cad2d/dwgLoader';
import { imageReferenceLabel } from '../src/cad2d/imageReference';
import type { CadEntity } from '../src/cad2d/types';

const makeDxf = (...entities:(string|number)[]) =>
  [0,'SECTION',2,'ENTITIES',...entities,0,'ENDSEC',0,'SECTION',2,'OBJECTS',
   0,'IMAGEDEF',5,'AF',100,'AcDbRasterImageDef',1,'C:\\project\\site.png',0,'ENDSEC',0,'EOF'].join('\n')+'\n';
const coords=[10,10,20,20,11,2,21,0,12,0,22,3,13,100,23,50];
const doc=parseDxfString(makeDxf(
  0,'IMAGE',8,'0',...coords,340,'af',
  0,'IMAGE',8,'0',...coords,340,'bb',
  0,'OLE2FRAME',8,'0',100,'AcDbOle2Frame',71,2,90,4,310,'D0CF11E0',
  0,'OLEFRAME',8,'0',310,'AABBCCDD',
  0,'LINE',8,'0',10,1,20,2,11,3,21,4,
  0,'TEXT',8,'0',1,'OLE2FRAME',10,5,20,6,40,2,
),'reference.dxf');
const frames=doc.entities.filter(e=>e.type==='LWPOLYLINE');
assert.equal(frames.length,2);
assert.deepEqual(frames[0].imageRef,{definitionHandle:'AF',fileName:'site.png'});
assert.deepEqual(frames[1].imageRef,{definitionHandle:'BB'});
const expected=[{x:10,y:20},{x:210,y:20},{x:210,y:170},{x:10,y:170}];
assert.deepEqual(frames[0].points,expected);
assert.equal(doc.unsupportedOleFrames,2);
assert(doc.entities.some(e=>e.type==='LINE'));
assert(doc.entities.some(e=>e.type==='TEXT'&&e.text==='OLE2FRAME'));
for(const hidden of ['project','D0CF11E0','AABBCCDD'])assert(!JSON.stringify(doc).includes(hidden));
assert.equal(parseDxfString(makeDxf(0,'TEXT',8,'0',1,'OLE2FRAME',10,1,20,1,40,2),'ordinary.dxf').unsupportedOleFrames,undefined);
assert.equal(imageReferenceLabel('..'),undefined);
assert.equal(imageReferenceLabel('a.png?token=test'),undefined);
assert.equal(imageReferenceLabel('x\u202ey.png'),'xy.png');
assert.equal(imageReferenceLabel('A'.repeat(500)).length,160);
const entities:CadEntity[]=[];
convertDwgEntity({
  type:'IMAGE',layer:'0',position:{x:10,y:20},uPixel:{x:2,y:0},vPixel:{x:0,y:3},imageSize:{x:100,y:50},imageDefHandle:'af',
} as Parameters<typeof convertDwgEntity>[0],{
  layersMap:new Map(), renderedAttribHandles:new Set(), blockMap:new Map(),
  styleFonts:new Map(), ltypeDashes:new Map(), insertXClipMap:new Map(), dictXClipMap:new Map(),
  imageDefs:new Map([['AF','site.png']]),
},entities,0);
const frame=entities[0];
assert(frame?.type==='LWPOLYLINE');
assert.deepEqual(frame.points,expected);
assert.deepEqual(frame.imageRef,{definitionHandle:'AF',fileName:'site.png'});
console.log('PASS CAD references: exact image frame, basename only, missing link fallback; OLE detection with no payload retention');
