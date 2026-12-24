import assert from 'node:assert/strict';
import {convertDwgEntity} from '../src/cad2d/dwgLoader';
import type {CadEntity} from '../src/cad2d/types';
type Ctx=Parameters<typeof convertDwgEntity>[1];
const p=(x:number,y:number)=>({x,y,z:0});
const handleBlock={name:'CUSTOM_MARK',baseX:0,baseY:0,entities:[
  {type:'LINE',layer:'0',startPoint:p(0,0),endPoint:p(-1,.35),colorIndex:0},
]} as unknown as NonNullable<Ctx['blockByHandle']> extends ReadonlyMap<string,infer V> ? V : never;
const ctx = {
  layersMap:new Map(),renderedAttribHandles:new Set(),blockMap:new Map(),
  styleFonts:new Map([['CADP','Arial']]), styleNameByHandle:new Map([['CC','CADP']]),
  blockByHandle:new Map([['B1',handleBlock]]),
  ltypeDashes:new Map(),insertXClipMap:new Map(),dictXClipMap:new Map(),
  leaderStyles:{multi:new Map([['S',{arrowheadId:'B1',arrowheadSize:20,leaderLineType:1}]]),dim:new Map(),header:{}},
  mleaderEffectiveArrowSizes:new Map([['A1',2],['A2',0]]),
} as Ctx;
const sample={type:'MULTILEADER',handle:'A1',layer:'0',leaderStyleId:'S',arrowheadSize:20,propertyOverrideFlag:0,
  hasMText:true,textContent:'Aligned note',textAnchor:p(26,4),textStyleId:'CC',textHeight:2,textWidth:10,contentScale:2,textAttachment:3,
  leaderSections:[{leaderLines:[{vertices:[p(0,0),p(50,0)],leaderLineIndex:0},{vertices:[p(0,10),p(50,10)],leaderLineIndex:1}]}],
  arrowheadOverrides:[{index:1,handle:'_DOT'}]};
function render(e:Record<string,unknown>){const out:CadEntity[]=[];convertDwgEntity(e as Parameters<typeof convertDwgEntity>[0],ctx,out);return out;}
const out=render(sample);
const letter=out.find(e=>e.type==='TEXT');assert(letter?.type==='TEXT');
assert.deepEqual([letter.x,letter.y,letter.styleName,letter.fontName],[26,4,'CADP','Arial']);
assert.equal(letter.annotationLayout?.width,20);
const block=out.find(e=>e.type==='LINE');assert(block?.type==='LINE');
assert(Math.abs(block.x2-2)<1e-8 && Math.abs(block.y2+.7)<1e-8,'use saved block at original angle and effective size');
const dot=out.find(e=>e.type==='SOLID');assert(dot?.type==='SOLID');
assert.equal(dot.points.length,32);assert.equal(dot.points[0].x,1,'dot radius follows effective context size');
assert.equal(dot.points[0].y,10);
const zero=render({...sample,handle:'A2'});
assert(!zero.some(e=>e.type==='SOLID'||e.type==='LINE'),'explicit zero disables arrow without a size fallback');
const no=render({...sample,arrowheadOverrides:[{index:0,handle:'_NONE'},{index:1,handle:'_NONE'}]});
assert(!no.some(e=>e.type==='LINE'||e.type==='SOLID'));
const def=render({...sample,arrowheadId:undefined,propertyOverrideFlag:1<<8,arrowheadOverrides:[]});
assert.equal(def.filter(e=>e.type==='SOLID').length,2,'explicit closed-filled replaces inherited custom');
console.log('PASS DWG converter: saved block and DOT, context size and zero, explicit closed/none, text style handle and original insertion');
// Regression based on the actual DWG's ACAD DSTYLE: the style has a tick
// reference but each LEADER explicitly overrides DIMLDRBLK to handle 0.
const archTick={name:'_ArchTick',baseX:0,baseY:0,entities:[{type:'LINE',layer:'0',startPoint:p(-.5,-.5),endPoint:p(.5,.5)}]};
ctx.blockByHandle!.set('245',archTick as unknown as typeof handleBlock);
(ctx.leaderStyles!.dim as Map<string,unknown>).set('TICK_STYLE',{DIMASZ:1.8,DIMSCALE:50,DIMLDRBLK:581,DIMTSZ:0});
const leader={type:'LEADER',layer:'0',styleName:'TICK_STYLE',isArrowheadEnabled:true,vertices:[p(0,0),p(1000,0)]};
const tags=(values:unknown[])=>[{appName:'ACAD',value:[{code:1000,value:'DSTYLE'},{code:1002,value:'{'},...values,{code:1002,value:'}'}]}];
const overridden=render({...leader,xdata:tags([{code:1070,value:341},{code:1005,value:'0'},{code:1070,value:40},{code:1040,value:20},{code:1070,value:41},{code:1040,value:1.5}])});
const head=overridden.find(e=>e.type==='SOLID');assert(head?.type==='SOLID');
assert(head.leaderArrowhead);assert.equal(head.points[1].x,30,'per-entity DIMASZ and DIMSCALE');
assert(!overridden.some(e=>e.type==='LINE'),'explicit closed-filled does not render inherited tick');
assert(render(leader).some(e=>e.type==='LINE'),'authored tick remains when no DSTYLE override');
const unrelated=render({...leader,xdata:[{appName:'OTHER',value:tags([{code:1070,value:341},{code:1005,value:'0'}])[0].value}]});
assert(unrelated.some(e=>e.type==='LINE'),'unrelated XDATA cannot change arrow');
console.log('PASS DWG LEADER DSTYLE 341 explicit zero overrides ArchTick; scale/size and unrelated app');
