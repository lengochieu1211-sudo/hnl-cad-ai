import assert from 'node:assert/strict';
import { parseDxfString } from '../src/cad2d/dxfParser';
import { convertDwgEntity } from '../src/cad2d/dwgLoader';
import { exportDocumentToSvg } from '../src/cad2d/svgExporter';
import type { CadEntity, TextEntity } from '../src/cad2d/types';

const lines = [
  0,'SECTION',2,'BLOCKS',0,'BLOCK',2,'DEMO',8,'0',10,0,20,0,
  0,'LINE',8,'0',10,0,20,0,11,10,21,0,
  0,'ATTDEF',8,'0',2,'FIXED',1,'Constant bottom',10,9,20,8,11,3,21,4,40,2,70,2,72,1,74,1,
  0,'ENDBLK',0,'ENDSEC',
  0,'SECTION',2,'ENTITIES',0,'INSERT',8,'0',2,'DEMO',10,100,20,150,50,90,66,1,
  0,'ATTRIB',8,'0',2,'A',1,'Right top at origin',10,50,20,10,11,0,21,0,40,2,50,30,70,0,72,2,74,3,
  0,'ATTRIB',8,'0',2,'B',1,'Plain attribute',10,7,20,9,40,2,70,0,
  0,'ATTRIB',8,'0',2,'C',1,'Missing align point',10,21,20,22,40,2,70,0,72,1,74,0,
  0,'ATTRIB',8,'0',2,'D',1,'Malformed point',10,51,20,52,11,'bad',21,6,40,2,70,0,72,1,74,0,
  0,'ATTRIB',8,'0',2,'E',1,'Hidden attribute',10,1,20,1,40,2,70,1,
  0,'SEQEND',
  0,'TEXT',8,'0',1,'Ordinary text',10,15,20,18,11,0,21,0,40,2,72,1,73,2,
  0,'ENDSEC',0,'EOF',
];
const doc = parseDxfString(lines.join('\n')+'\n','att-anchor.dxf');
const tx=(value:string)=>doc.entities.find((e):e is TextEntity=>e.type==='TEXT'&&e.text===value);
const a=tx('Right top at origin');
assert(a);
assert.deepEqual([a.x,a.y,a.align,a.attrBaseline],[0,0,'right','top']);
assert.equal(a.rotation, Math.PI/6);
const line=doc.entities.find(e=>e.type==='LINE');
assert(line?.type==='LINE');
assert.deepEqual([line.x1,line.y1],[100,150]);
assert(a.blockGroupId);
assert.equal(a.blockGroupId,line.blockGroupId);
const fixed=tx('Constant bottom');
assert(fixed);
assert.deepEqual([fixed.x,fixed.y,fixed.align,fixed.attrBaseline],[96,153,'center','bottom']);
for(const [name,x,y] of [['Plain attribute',7,9],['Missing align point',21,22],['Malformed point',51,52],['Ordinary text',15,18]] as const){
 const ent=tx(name); assert(ent); assert.deepEqual([ent.x,ent.y,ent.attrBaseline],[x,y,undefined],name);
}
assert(!tx('Hidden attribute'));
const svg=exportDocumentToSvg(doc);
assert.match(svg,/text-anchor="end" dominant-baseline="text-before-edge"[^>]*>Right top at origin/);
assert.match(svg,/text-anchor="middle" dominant-baseline="text-after-edge"[^>]*>Constant bottom/);
assert(!svg.split('\n').find(s=>s.includes('Ordinary text'))?.includes('dominant-baseline'));
console.log('PASS DXF parser + SVG: justified origin, rotated INSERT, constant, hidden, malformed and legacy TEXT');

const ctx = {
  layersMap:new Map(), renderedAttribHandles:new Set<string>(), blockMap:new Map(),
  styleFonts:new Map(), ltypeDashes:new Map(), insertXClipMap:new Map(), dictXClipMap:new Map(),
};
const read=(item:Record<string,unknown>)=>{
  const entities:CadEntity[]=[];
  convertDwgEntity(item as Parameters<typeof convertDwgEntity>[0],ctx,entities,1);
  return entities.find((e):e is TextEntity=>e.type==='TEXT');
};
const base={layer:'0',tag:'CODE',flags:0,text:{text:'test',startPoint:{x:50,y:10},endPoint:{x:0,y:0},textHeight:2,halign:2,valign:3}};
const attr=read({...base,type:'ATTRIB'});assert(attr);
assert.deepEqual([attr.x,attr.y,attr.align,attr.attrBaseline],[0,0,'right','top']);
const middle=read({...base,type:'ATTDEF',flags:2,text:{...base.text,halign:4,valign:0,endPoint:{x:3,y:4}}});assert(middle);
assert.deepEqual([middle.x,middle.y,middle.align,middle.attrBaseline],[3,4,'center','middle']);
const text=read({...base,type:'TEXT'});assert(text);
assert.deepEqual([text.x,text.y,text.attrBaseline],[50,10,undefined]);
const mtext=read({...base,type:'ATTRIB',mtextFlag:true,mtext:{text:'multi',insertionPoint:{x:7,y:8}}});assert(mtext);
assert.deepEqual([mtext.x,mtext.y,mtext.attrBaseline],[7,8,undefined]);
assert.equal(read({...base,type:'ATTRIB',flags:1}),undefined);
console.log('PASS DWG converter: origin, constant middle, hidden, unaffected TEXT and multiline');
