import assert from 'node:assert/strict';
import { parseDxfString } from '../src/cad2d/dxfParser';

const tags = [
  0,'SECTION',2,'TABLES',0,'TABLE',2,'STYLE',
  0,'STYLE',5,'AA',2,'GHI_CHU',3,'Arial',0,'ENDTAB',0,'ENDSEC',
  0,'SECTION',2,'ENTITIES',0,'MLEADER',8,'0',
  300,'CONTEXT_DATA{',
  10,100,20,100,30,0, 290,1,304,'Ghi chú\\P中文注释',
  12,109,22,90,32,0,340,'AA',13,0,23,1,33,0,42,Math.PI/2,44,2.5,43,18,45,1.3,171,3,
  302,'LEADER{',290,1,291,1,10,105,20,90,11,1,21,0,40,3,
  304,'LEADER_LINE{',10,80,20,85,12,600,22,700,10,95,20,89,305,'}',
  303,'}',
  302,'LEADER{',290,1,291,1,10,106,20,95,11,1,21,0,40,2,
  304,'LEADER_LINE{',10,77,20,105,10,98,20,97,305,'}',
  303,'}',301,'}',
  0,'ENDSEC',0,'EOF',
];
const d = parseDxfString(tags.join('\n')+'\n','mleader-context.dxf');
const text = d.entities.filter(e=>e.type==='TEXT');
const lines = d.entities.filter(e=>e.type==='LWPOLYLINE');
assert.equal(text.length,1);
assert.deepEqual([text[0].rawText,text[0].x,text[0].y,text[0].rotation,text[0].align,text[0].height],
  ['Ghi chú\\P中文注释',109,90,Math.PI/2,'right',2.5]);
assert.deepEqual(text[0].annotationLayout,{attachment:3,width:18,spacing:1.3});
assert.equal(text[0].fontName,'Arial');
assert.equal(text[0].text,'Ghi chú\n中文注释');
assert.deepEqual(lines.map(e=>e.points),[
  [{x:80,y:85},{x:95,y:89},{x:105,y:90},{x:108,y:90}],
  [{x:77,y:105},{x:98,y:97},{x:106,y:95},{x:108,y:95}],
]);
console.log('PASS DXF MLEADER nested context text, rotation, right attachment and two separate leader lines');
