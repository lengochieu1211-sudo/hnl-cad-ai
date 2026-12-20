import assert from 'node:assert/strict';
import { convertDwgEntity } from '../src/cad2d/dwgLoader';
import type { CadEntity } from '../src/cad2d/types';
const ctx = { layersMap:new Map(), renderedAttribHandles:new Set<string>(), blockMap:new Map(), styleFonts:new Map(),
  ltypeDashes:new Map(), insertXClipMap:new Map(), dictXClipMap:new Map() };
const pt=(x:number,y:number)=>({x,y});
function parse(isRight:boolean, doglegEnabled:boolean){
 const entities:CadEntity[]=[];
 convertDwgEntity({type:'MULTILEADER',layer:'0',hasMText:true,textContent:'Note',
  contentBasePosition:pt(500,500), contextData:{textLocation:pt(100,40)},textDirection:pt(0,1),textRotation:0,
  textAttachment:isRight?3:1,textHeight:2.5,textWidth:18,textLineSpacingFactor:1.3,doglegEnabled,
  leaderSections:[
    {lastLeaderLinePoint:pt(90,40),doglegVector:pt(1,0),doglegLength:6,leaderLines:[{vertices:[pt(10,0),pt(15,3)]}]},
    {lastLeaderLinePoint:pt(120,40),doglegVector:pt(-1,0),doglegLength:7,leaderLines:[{vertices:[pt(150,12)]}]},
  ]
 } as unknown as Parameters<typeof convertDwgEntity>[0],ctx,entities);
 const tx=entities.find(e=>e.type==='TEXT');
 assert(tx);
 assert.deepEqual([tx.x,tx.y,tx.align,tx.rotation,tx.annotationLayout],
  [100,40,isRight?'right':'left',Math.PI/2,{attachment:isRight?3:1,width:18,spacing:1.3}]);
 assert.deepEqual(entities.filter(e=>e.type==='LWPOLYLINE').map(e=>e.points),[
  [pt(10,0),pt(15,3),pt(90,40)],[pt(150,12),pt(120,40)]
 ]);
 assert.deepEqual(entities.filter(e=>e.type==='LINE').map(e=>[e.x1,e.y1,e.x2,e.y2]),
  doglegEnabled?[[90,40,96,40],[120,40,113,40]]:[]);
}
parse(true,true); parse(false,false);
console.log('PASS DWG converter favors stored annotation location over content base, retains alignment/rotation/width and two distinct branches');
