import assert from 'node:assert/strict';
import { parseDxfString } from '../src/cad2d/dxfParser';

const circle = (r: number, flag = 2, closed = 1, declared = 2, bulge: number|string = 1) =>
  [92, flag, 72, 1, 73, closed, 93, declared,
    10, -r, 20, 0, 42, bulge, 10, r, 20, 0, 42, bulge, 97, 0];
const read = (outer: Array<number|string>, inner?: Array<number|string>) =>
  parseDxfString([0,'SECTION',2,'ENTITIES',0,'HATCH',8,'0',2,'SOLID',70,1,91,inner?2:1,
    ...outer,...(inner||[]),75,0,76,1,98,0,0,'ENDSEC',0,'EOF'].join('\n')+'\n','hatch-test.dxf')
  .entities.find(x=>x.type==='HATCH');

const hatch = read(circle(10,3),circle(3));
assert(hatch?.type==='HATCH');
assert.equal(hatch.loops.length,2);
for(const [idx,radius] of [10,3].entries()){
  const loop=hatch.loops[idx];
  assert.equal(loop.length,48);
  assert(loop.every(p=>Math.abs(Math.hypot(p.x,p.y)-radius)<1e-7));
}
const reverse=read(circle(10,3,1,2,-1));
assert(reverse?.type==='HATCH');
assert(reverse.loops[0][1].y>0,'negative bulge reverses the sweep');
const large=read(circle(10,3,1,2,2));
assert(large?.type==='HATCH');
assert(large.loops[0].length>48,'bulge >1 takes a sweep above 180° per edge');
for (const invalid of [circle(3,2,0),circle(3,2,1,3),circle(3,2,1,2,0),circle(3,2,1,2,'bad')]){
  assert.equal(read(circle(10,3),invalid),undefined,'never fill over an invalid hole');
}
console.log('PASS DXF curved hatch, inner hole, signed/major bulge and fail-closed invalid hole');
