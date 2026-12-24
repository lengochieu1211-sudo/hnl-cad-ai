import assert from 'node:assert/strict';
import { convertDwgEntity } from '../src/cad2d/dwgLoader';
import type { CadEntity } from '../src/cad2d/types';
type Raw = Parameters<typeof convertDwgEntity>[0];
const asRaw = (x: unknown) => x as Raw;
const pt = (x:number,y:number) => ({x,y});
const line = asRaw({
  type:'LINE', layer:'0', colorIndex:0, lineType:'BYBLOCK', lineweight:30,
  transparency:127, transparencyType:3, startPoint:pt(1,2), endPoint:pt(3,4),
  extrusionDirection:{x:0,y:0,z:-1}, // LINE is WCS, no OCS flip.
});
const ctx = {
 layersMap:new Map(), renderedAttribHandles:new Set<string>(), blockMap:new Map(),
 styleFonts:new Map(), ltypeDashes:new Map([['DASHED',[3,2]]]), insertXClipMap:new Map(), dictXClipMap:new Map(),
};
const entities:CadEntity[]=[];
convertDwgEntity(line,ctx,entities,1,'INNER',4,[-2,0,0,3,7,11],'DASHED','#123456',['OUTER','INNER']);
assert.equal(entities.length,1);
const e=entities[0]; assert(e.type==='LINE');
assert.deepEqual([e.x1,e.y1,e.x2,e.y2],[5,17,1,23]);
assert.deepEqual([e.layer,e.colorIndex,e.hexColor,e.lineType,e.dashPattern,e.lineWidth,e.alpha,e.insertLayers],
 ['INNER',4,'#123456','DASHED',[3,2],1.35,127/255,['OUTER','INNER']]);
convertDwgEntity(asRaw({...line,isVisible:false}),ctx,entities);
convertDwgEntity(asRaw({...line,endPoint:null}),ctx,entities);
assert.equal(entities.length,1,'Invisible or invalid line is not emitted');

const nested = asRaw({type:'INSERT',name:'LINE_BLOCK',layer:'INNER',colorIndex:4,lineType:'DASHED',insertionPoint:pt(10,20),xScale:2,yScale:-3});
ctx.blockMap.set('LINE_BLOCK',{baseX:1,baseY:2,entities:[line]});
ctx.blockMap.set('WRAPPER',{baseX:0,baseY:0,entities:[nested]});
const outer=asRaw({type:'INSERT',name:'WRAPPER',layer:'OUTER',colorIndex:1,insertionPoint:pt(100,200),columnCount:2,columnSpacing:50,xScale:1,yScale:1});
const repeated:CadEntity[]=[];
convertDwgEntity(outer,ctx,repeated);
assert.equal(repeated.length,2);
assert(repeated[0].type==='LINE' && repeated[1].type==='LINE');
assert.deepEqual([repeated[0].x1,repeated[0].y1,repeated[0].x2,repeated[0].y2],[110,220,114,214]);
assert.deepEqual([repeated[1].x1,repeated[1].y1,repeated[1].x2,repeated[1].y2],[160,220,164,214]);
assert.deepEqual(repeated[0].insertLayers,['OUTER','INNER']);
assert.equal(repeated[0].blockGroupId,repeated[1].blockGroupId);
assert.notEqual(repeated[0].id,repeated[1].id);
assert.equal(repeated[0].blockName,'WRAPPER');
console.log('PASS WCS LINE, inherited styles, transparency, visibility, nested INSERT, base point, nonuniform mirror, array offsets and selection identities');
