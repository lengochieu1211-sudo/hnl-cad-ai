import assert from 'node:assert/strict';
import { parseDxfString } from '../src/cad2d/dxfParser';
import { isEntityVisibleOnLayers } from '../src/cad2d/geometry';
const dxf = [
0,'SECTION',2,'TABLES',0,'TABLE',2,'LAYER',
0,'LAYER',2,'OUTER',62,1,0,'LAYER',2,'INNER',62,5,0,'LAYER',2,'EXPLICIT',62,4,
0,'ENDTAB',0,'ENDSEC',
0,'SECTION',2,'BLOCKS',
0,'BLOCK',2,'*U14',8,'0',10,0,20,0,
0,'LINE',8,'0',62,0,10,0,20,0,11,1,21,1,
0,'ATTDEF',8,'0',2,'CODE',1,'DEFAULT_SHOULD_NOT_SHOW',10,0,20,0,40,1,70,0,
0,'ENDBLK',
0,'BLOCK',2,'WRAPPER',8,'0',10,0,20,0,
0,'INSERT',8,'INNER',2,'*U14',62,3,420,1193046,10,3,20,4,66,1,
0,'ATTRIB',8,'0',62,0,2,'CODE',1,'Child ByBlock',10,5,20,6,40,1,70,0,
0,'ATTRIB',8,'0',62,256,2,'LAYER',1,'Child ByLayer',10,7,20,8,40,1,70,0,
0,'ATTRIB',8,'EXPLICIT',62,2,2,'EXPLICIT',1,'Explicit style',10,9,20,11,40,1,70,0,
0,'ENDBLK',0,'ENDSEC',
0,'SECTION',2,'ENTITIES',0,'INSERT',8,'OUTER',2,'WRAPPER',62,1,10,10,20,20,
0,'ENDSEC',0,'EOF'
].join('\n')+'\n';
const doc = parseDxfString(dxf,'demo.dxf');
const e = doc.entities.filter(x=>x.type==='TEXT');
const byBlock=e.find(x=>x.text==='Child ByBlock')!;
const byLayer=e.find(x=>x.text==='Child ByLayer')!;
const explicit=e.find(x=>x.text==='Explicit style')!;
assert.equal(e.length,3,'suppress matched default; preserve actual attached attributes');
assert.deepEqual([byBlock.layer,byBlock.colorIndex,byBlock.hexColor,byBlock.x,byBlock.y],['INNER',3,'#123456',15,26]);
assert.deepEqual([byLayer.layer,byLayer.colorIndex,byLayer.hexColor],['INNER',256,undefined]);
assert.deepEqual([explicit.layer,explicit.colorIndex],['EXPLICIT',2]);
const line=doc.entities.find(x=>x.type==='LINE')!;
assert.deepEqual([line.layer,line.colorIndex,line.hexColor],['INNER',3,'#123456']);
assert.equal(byBlock.blockGroupId,line.blockGroupId);
const layers=new Map(doc.layers.map(l=>[l.name,l]));
assert(isEntityVisibleOnLayers(byBlock,layers));
for(const name of ['INNER','OUTER']){
 const layer=layers.get(name)!;layer.visible=false;
 assert(!isEntityVisibleOnLayers(byBlock,layers));
 assert(!isEntityVisibleOnLayers(explicit,layers));
 layer.visible=true;
}
console.log('PASS nested ATTRIB child truecolor/ByBlock, ByLayer, explicit overrides, position, ancestor visibility & rendered anonymous-block geometry');
import { exportDocumentToSvg } from '../src/cad2d/svgExporter';
assert.match(exportDocumentToSvg(doc,false), /<text[^\n]+fill="#123456"[^\n]+>Child ByBlock<\/text>/);
layers.get('OUTER')!.visible=false;
assert(!exportDocumentToSvg(doc,false).includes('Child ByBlock'));
layers.get('OUTER')!.visible=true;
console.log('PASS real SVG rendering preserves inherited color and hidden insert behavior');
const repeated = dxf.replace('0\nENDSEC\n0\nEOF', '0\nINSERT\n8\nOUTER\n2\nWRAPPER\n62\n1\n10\n10\n20\n20\n'.repeat(5000)+'0\nENDSEC\n0\nEOF');
const timings=[];
for(let run=0;run<6;run++){
 const start=performance.now();
 const drawing=parseDxfString(repeated,'bench.dxf');
 const duration=performance.now()-start;
 assert.equal(drawing.entities.length,20004);
 if(run>0)timings.push(duration);
}
console.log(JSON.stringify({test:'desktop Node DXF parse only; 1 warmup, 5 runs',bytes:Buffer.byteLength(repeated),entities:20004,milliseconds:timings.map(x=>Math.round(x)),median:Math.round(timings.sort((a,b)=>a-b)[2])}));
