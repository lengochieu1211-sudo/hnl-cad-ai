import assert from 'node:assert/strict';
import { convertDwgEntity } from '../src/cad2d/dwgLoader';
import type { CadEntity } from '../src/cad2d/types';

const pt=(x:number,y:number)=>({x,y});
const poly=(r:number,isClosed=true)=>({
  boundaryPathTypeFlag:2,isClosed,hasBulge:true,numberOfVertices:2,
  vertices:[{...pt(-r,0),bulge:1},{...pt(r,0),bulge:1}],
});
const arcs={
  boundaryPathTypeFlag:1,numberOfEdges:2, edges:[
    {type:2,center:pt(0,0),radius:10,startAngle:0,endAngle:-Math.PI/2,isCCW:false},
    {type:1,start:pt(0,-10),end:pt(10,0)},
  ],
};
const ellipse={
  boundaryPathTypeFlag:1,numberOfEdges:1, edges:[
    {type:3,center:pt(0,0),end:pt(10,0),lengthOfMinorAxis:.5,startAngle:0,endAngle:0,isCCW:true},
  ],
};
const ctx = {
  layersMap:new Map(), renderedAttribHandles:new Set<string>(), blockMap:new Map(),
  styleFonts:new Map(), ltypeDashes:new Map(), insertXClipMap:new Map(), dictXClipMap:new Map(),
};
const read=(paths:unknown[],mat?:[number,number,number,number,number,number])=>{
  const entities:CadEntity[]=[];
  convertDwgEntity({
    type:'HATCH', layer:'0', patternName:'SOLID', solidFill:1, boundaryPaths:paths,
  } as Parameters<typeof convertDwgEntity>[0],ctx,entities,0,undefined,undefined,mat);
  return entities.find(e=>e.type==='HATCH');
};
const ov=read([ellipse]);
assert(ov?.type==='HATCH');
assert(ov.loops[0].every(p=>Math.abs((p.x/10)**2+(p.y/5)**2-1)<1e-8));
const cw=read([arcs]);
assert(cw?.type==='HATCH');
assert(cw.loops[0].every(p=>p.x>=-1e-7&&p.y<=1e-7));
const scaled=read([poly(10),poly(3)],[2,0,0,1,3,4]);
assert(scaled?.type==='HATCH');
assert.equal(scaled.loops.length,2);
for(const [i,r] of [10,3].entries()){
  assert(scaled.loops[i].every(p=>Math.abs(Math.hypot((p.x-3)/2,p.y-4)-r)<1e-8));
}
assert.equal(read([poly(10),poly(3,false)]),undefined);
console.log('PASS DWG converter synthetic: LibreDWG ellipse fields, clockwise arc, nonuniform transform and invalid hole');
