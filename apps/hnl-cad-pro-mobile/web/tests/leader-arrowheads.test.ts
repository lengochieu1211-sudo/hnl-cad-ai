import assert from 'node:assert/strict';
import { parseDxfString } from '../src/cad2d/dxfParser';
import { convertDwgEntity } from '../src/cad2d/dwgLoader';
import { leaderArrowTriangle } from '../src/cad2d/leaderArrow';
import { exportDocumentToSvg } from '../src/cad2d/svgExporter';
import type { CadEntity, SolidEntity, TextEntity } from '../src/cad2d/types';
const pt=(x:number,y:number)=>({x,y});
const solids=(items:CadEntity[])=>items.filter((x):x is SolidEntity=>x.type==='SOLID'&&!!x.leaderArrowhead);
const mLeader=(x:number,custom='0',linetype=1)=>[
  0,'MULTILEADER',8,'0',420,16711680,300,'CONTEXT_DATA{',
  10,999,20,999,290,1,304,'MLeader text',12,x+12,22,21,44,2,43,20,45,1,171,4,140,4,
  302,'LEADER{',290,1,10,x+30,20,22,
  304,'LEADER_LINE{',10,x,20,0,10,x+20,20,0,91,0,305,'}',
  304,'LEADER_LINE{',10,x+50,20,0,10,x+30,20,0,91,1,305,'}',
  303,'}',301,'}',170,linetype,342,custom,
];
const source=[0,'SECTION',2,'HEADER',9,'$DIMASZ',40,3,0,'ENDSEC',
  0,'SECTION',2,'TABLES',0,'TABLE',2,'DIMSTYLE',0,'DIMSTYLE',2,'SMALL',40,2,41,2,341,'0',
  0,'DIMSTYLE',2,'CUSTOM',40,1,41,2,341,'AB',0,'ENDTAB',0,'ENDSEC',
  0,'SECTION',2,'ENTITIES',
  0,'LEADER',8,'0',3,'SMALL',71,1,73,0,340,'A2',10,0,20,50,10,20,20,50,
  0,'LEADER',8,'0',71,0,10,30,20,60,10,50,20,60,
  0,'LEADER',8,'0',71,1,10,30,20,70,10,31,20,70,
  0,'LEADER',8,'0',3,'CUSTOM',71,1,10,30,20,80,10,50,20,80,
  0,'MTEXT',5,'A2',8,'0',1,'Linked',10,22,20,48,40,2,41,8,71,5,
  0,'MTEXT',5,'B2',8,'0',1,'Standalone',10,22,20,80,40,2,41,8,71,5,
  ...mLeader(100),...mLeader(200,'_NONE'),...mLeader(300,'0',0),
  0,'ENDSEC',0,'EOF'].join('\n')+'\n';
const doc=parseDxfString(source,'leaders.dxf');
const arrows=solids(doc.entities);
assert.deepEqual(arrows.map(a=>a.points[0]),[pt(0,50),pt(100,0),pt(150,0)]);
assert.deepEqual(arrows.map(a=>a.points[1].x),[4,104,146]);
const tx=(t:string)=>doc.entities.find((e):e is TextEntity=>e.type==='TEXT'&&e.text===t);
assert.deepEqual(tx('Linked')?.annotationLayout,{attachment:5,width:8,spacing:1});
assert.equal(tx('Standalone')?.annotationLayout,undefined);
assert.equal(tx('MLeader text')?.x,112);
assert.equal((exportDocumentToSvg(doc).match(/<polygon /g)||[]).length,3);
assert.equal(leaderArrowTriangle([pt(0,0),pt(20,0)],0),undefined);
assert.equal(leaderArrowTriangle([pt(NaN,0),pt(20,0)],2),undefined);
console.log('PASS DXF: header/DIMSTYLE, group 71, attached MTEXT, default arrows, two branches, no custom/hidden substitution');

const ctx = {
  layersMap:new Map(), renderedAttribHandles:new Set<string>(), blockMap:new Map(),
  styleFonts:new Map(), ltypeDashes:new Map(), insertXClipMap:new Map(), dictXClipMap:new Map(),
};
const test=(item:Record<string,unknown>, mat?:[number,number,number,number,number,number])=>{
  const out:CadEntity[]=[];
  convertDwgEntity(item as Parameters<typeof convertDwgEntity>[0],ctx,out,0,undefined,undefined,mat);
  return out;
};
const leader={type:'LEADER',layer:'0',isArrowheadEnabled:true,vertices:[pt(0,0),pt(12,0)]};
assert.deepEqual(solids(test(leader,[0,2,-2,0,7,9]))[0].points[0],pt(7,9));
assert.equal(solids(test({...leader,isArrowheadEnabled:false})).length,0);
const multi={type:'MULTILEADER',layer:'0',arrowheadSize:4,leaderLineType:1, hasMText:true,
  textContent:'DWG note', contentBasePosition:pt(500,500), textAnchor:pt(18,9), textAttachment:6,
  leaderSections:[{lastLeaderLinePoint:pt(16,9),leaderLines:[
    {vertices:[pt(0,0),pt(12,0)],leaderLineIndex:5},{vertices:[pt(36,0)],leaderLineIndex:6}
  ]}]};
assert.deepEqual(solids(test(multi)).map(x=>x.points[0]),[pt(0,0),pt(36,0)]);
assert.deepEqual(solids(test({...multi,arrowheadOverrides:[{index:5,handle:'UNKNOWN'}]})).map(x=>x.points[0]),[pt(36,0)]);
assert.equal(solids(test({...multi,arrowheadSize:0})).length,0);
const mtxt=test(multi).find(e=>e.type==='TEXT');assert(mtxt?.type==='TEXT');
assert.deepEqual([mtxt.x,mtxt.y,mtxt.align],[18,9,'right']);
assert(!test({...multi,textAnchor:undefined}).some(e=>e.type==='TEXT'),'do not place text at unrelated content base');
console.log('PASS DWG converter: original anchor, two branches, affine transform, visibility and per-branch symbol handling');
