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
    {type:2,center:pt(0,0),radius:10,startAngle:0,endAngle:Math.PI/2,isCCW:false},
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

// Reproduce the short CW edge with huge radius using a synthetic translated,
// rescaled equivalent (no customer drawing data is stored in the repository).
const radius=1e7, theta=Math.PI+0.0002, delta=0.00002;
const center=pt(-radius*Math.cos(-theta),-radius*Math.sin(-theta));
const end=pt(center.x+radius*Math.cos(-(theta+delta)), center.y+radius*Math.sin(-(theta+delta)));
const giant=read([{boundaryPathTypeFlag:1,edges:[
  {type:2,center,radius,startAngle:theta,endAngle:theta+delta,isCCW:0},
  {type:1,start:end,end:pt(50,end.y)},
  {type:1,start:pt(50,end.y),end:pt(0,0)}
]}]);
assert(giant?.type==='HATCH');
assert(giant.loops.every(loop=>loop.every(p=>Math.abs(p.x)<51&&Math.abs(p.y)<201)), 'Short clockwise hatch arc cannot expand to a full giant circle');
const reverseEllipse=read([{boundaryPathTypeFlag:1,edges:[
  {type:3,center:pt(0,0),end:pt(10,0),lengthOfMinorAxis:.5,startAngle:0,endAngle:Math.PI/2,isCCW:0},
  {type:1,start:pt(0,-5),end:pt(10,0)}
]}]);
assert(reverseEllipse?.type==='HATCH');
assert(reverseEllipse.loops.every(loop=>loop.every(p=>p.x>=-1e-7&&p.y<=1e-7)));
console.log('PASS short clockwise arcs, numeric flag, huge radius and clockwise elliptical boundary');
