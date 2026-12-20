import assert from 'node:assert/strict';
import {parseDxfString} from '../src/cad2d/dxfParser';
import type { SolidEntity, TextEntity } from '../src/cad2d/types';
const dstyle=(code:number,value:number)=>[1001,'ACAD',1000,'DSTYLE',1002,'{',1070,code,1040,value,1002,'}'];
const leader=(y:number,...xdata:(string|number)[])=>[0,'LEADER',8,'0',3,'SAMPLE',71,1,41,70,10,0,20,y,10,50,20,y,...xdata];
const mleWithArrow=(label:string,arrow:string,...xy:(string|number)[])=>[
  0,'MULTILEADER',8,'0',300,'CONTEXT_DATA{',40,2,10,998,20,999,41,2.5,140,1,
  290,1,304,label,...xy,43,8,44,30,171,1,
  302,'LEADER{',290,1,10,15,20,20,
  304,'LEADER_LINE{',10,1,20,20,10,11,20,20,91,0,305,'}',303,'}',301,'}',170,1,342,arrow,
];
const mle=(label:string,...xy:(string|number)[])=>mleWithArrow(label,'0',...xy);
const data=[0,'SECTION',2,'TABLES',0,'TABLE',2,'BLOCK_RECORD',
  0,'BLOCK_RECORD',5,'B2',2,'_DOT',0,'BLOCK_RECORD',5,'B3',2,'_NONE',0,'ENDTAB',
  0,'TABLE',2,'DIMSTYLE',
  0,'DIMSTYLE',2,'SAMPLE',40,2,41,8,341,'0',0,'ENDTAB',0,'ENDSEC',
  0,'SECTION',2,'ENTITIES',
  ...leader(10,...dstyle(41,1.25)),
  ...leader(20,...dstyle(40,1.5)),
  ...leader(30,...dstyle(41,0)),
  ...leader(40,1001,'ACAD',1000,'DSTYLE',1002,'{',1070,341,1005,'FF',1002,'}'),
  ...leader(50,1001,'OTHER',1000,'DSTYLE',1002,'{',1070,41,1040,1,1002,'}'),
  ...leader(60,1001,'ACAD',1000,'DSTYLE',1002,'{',1070,341,1005,'B2',1002,'}'),
  ...leader(70,1001,'ACAD',1000,'DSTYLE',1002,'{',1070,341,1005,'B3',1002,'}'),
  ...mleWithArrow('Dot', 'B2',12,0,22,0),
  ...mle('Stored origin',12,0,22,0),
  ...mle('Anchor absent'),
  ...mle('Anchor blank',12,' ',22,10),
  0,'ENDSEC',0,'EOF'].join('\n')+'\n';
const doc=parseDxfString(data,'stored-style.dxf');
const arrows=doc.entities.filter((e):e is SolidEntity=>e.type==='SOLID'&&!!e.leaderArrowhead);
const length=(y:number)=>arrows.find(a=>a.points[0].x===0&&a.points[0].y===y)?.points[1].x;
assert.equal(length(10),2.5,'explicit DIMASZ overrides style; text width is unrelated');
assert.equal(length(20),12,'explicit DIMSCALE overrides style');
assert.equal(length(30),undefined,'saved zero is not replaced by default');
assert.equal(length(40),undefined,'do not draw a filled default for an unknown custom block');
assert.equal(length(50),16,'other applications xdata not treated as ACAD');
const leaderDot=arrows.find(a=>a.points.length===32&&a.points[0].y===60);
assert.deepEqual(leaderDot?.points[0],{x:8,y:60},'resolved DOT takes radius from saved DIMASZ × DIMSCALE');
assert(arrows.some(a=>a.points.length===32&&a.points[0].x===1.5&&a.points[0].y===20),'MLeader resolves saved DOT block handle');
assert(!arrows.some(a=>a.points[0].y===70),'NONE stays absent');
const texts=doc.entities.filter((e):e is TextEntity=>e.type==='TEXT');
const placed=texts.find(x=>x.text==='Stored origin');
assert(placed);
assert.deepEqual([placed.x,placed.y,placed.height],[0,0,2.5],'saved char height 41 takes precedence over box height');
assert.equal(placed.annotationLayout?.width,16,'stored text box width uses its annotation context scale');
assert(!texts.some(x=>x.text==='Anchor absent'||x.text==='Anchor blank'),'do not substitute content base for missing anchor');
console.log('PASS exact DXF: per-entity arrow size/style overrides, valid origin preserved, character height not box height, no guessed anchor');
