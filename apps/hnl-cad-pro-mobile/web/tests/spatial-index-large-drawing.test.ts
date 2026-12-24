import assert from 'node:assert/strict';
import { SpatialIndex2D } from '../src/cad2d/spatialIndex';
import { entityBounds } from '../src/cad2d/geometry';
import type { CadEntity,Bounds2D } from '../src/cad2d/types';
const fixtures:CadEntity[]=Array.from({length:12000},(_,i)=>({id:'line-'+i,type:'LINE',layer:'0',x1:1e9+(i%120)*35,y1:2e9+Math.floor(i/120)*35,x2:1e9+(i%120)*35+20,y2:2e9+Math.floor(i/120)*35+20}));
fixtures.splice(50,0,{id:'outlier',type:'LINE',layer:'0',x1:-1e10,y1:-1e10,x2:1e9+100,y2:2e9+100});
fixtures.splice(100,0,{id:'wipeout',type:'WIPEOUT',layer:'0',points:[{x:1e9+90,y:2e9+90},{x:1e9+200,y:2e9+90},{x:1e9+200,y:2e9+200},{x:1e9+90,y:2e9+200}]});
const ix=new SpatialIndex2D(fixtures);
const boxes:Bounds2D[]=[{minX:1e9+80,minY:2e9+80,maxX:1e9+210,maxY:2e9+210},{minX:-1e10-10,minY:-1e10-10,maxX:-1e10+10,maxY:-1e10+10},{minX:1e9+99999,minY:2e9+99999,maxX:1e9+100000,maxY:2e9+100000}];
for(const box of boxes){
 const expected=fixtures.filter(e=>{const b=entityBounds(e);return b.maxX>=box.minX&&b.minX<=box.maxX&&b.maxY>=box.minY&&b.minY<=box.maxY});
 assert.deepEqual(ix.query(box).map(e=>e.id),expected.map(e=>e.id),'precise bounds and drawing order; outliers retained');
}
console.log('PASS precise spatial queries on large translated drawing; outlier and WIPEOUT draw order preserved');
