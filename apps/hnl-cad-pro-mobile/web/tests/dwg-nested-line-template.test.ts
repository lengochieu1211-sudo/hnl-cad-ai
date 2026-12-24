import assert from 'node:assert/strict';
import {convertDwgEntity} from '../src/cad2d/dwgLoader';
import type {CadEntity} from '../src/cad2d/types';
const pt=(x:number,y:number)=>({x,y});
const lines=Array.from({length:100},(_,i)=>({type:'LINE',layer:i%2?'0':'L2',colorIndex:i%2?0:256,
 lineType:i%2?'BYBLOCK':'BYLAYER',lineweight:25,transparency:i%3?255:127,transparencyType:3,
 startPoint:pt(i,Math.sin(i)*20),endPoint:pt(i+1,Math.sin(i+1)*20)}));
const leaf={type:'INSERT',name:'L',layer:'INNER',colorIndex:0,insertionPoint:pt(10,20),xScale:-2,yScale:3,rotation:.3,lineType:'BYBLOCK'};
const outer=Array.from({length:1300},(_,i)=>({type:'INSERT',name:'O',layer:'OUTER',colorIndex:i%2?4:2,
 insertionPoint:pt(i*120,0),rotation:i%2?Math.PI/6:0,xScale:i%3?1:-2,yScale:1.5,lineType:'DASHED',
 transparency:i%2?88:255,transparencyType:3}));
const parse=(disableLineBlockCache:boolean)=>{
 const ctx={disableLineBlockCache,layersMap:new Map(),renderedAttribHandles:new Set<string>(),
 blockMap:new Map([['L',{baseX:10,baseY:20,entities:lines}],['O',{baseX:0,baseY:0,entities:[leaf]}]]),
 styleFonts:new Map(),ltypeDashes:new Map([['DASHED',[3,2]]]),insertXClipMap:new Map(),dictXClipMap:new Map()};
 const out:CadEntity[]=[];for(const raw of outer)convertDwgEntity(raw as any,ctx as any,out);
 return out;
};
const ref=parse(true),fast=parse(false);assert.equal(ref.length,130000);assert.equal(fast.length,ref.length);
const canon=(e:CadEntity)=>({...e,id:'',blockGroupId:''});
for(let i=0;i<ref.length;i++){
 assert.deepEqual(canon(fast[i]),canon(ref[i]));
 assert.equal(fast[i].blockGroupId===fast[Math.floor(i/100)*100].blockGroupId,true);
}
assert.equal(new Set(fast.map(e=>e.id)).size,130000);
assert.equal(new Set(fast.map(e=>e.blockGroupId)).size,1300);
console.log('PASS nested repeated leaf, transform/ByBlock/ByLayer/alpha/ancestry, independent selection IDs and exact baseline parity');
const times={baseline:[] as number[],cached:[] as number[]};
for(let i=0;i<10;i++)for(const mode of i%2?[false,true]:[true,false]){
 globalThis.gc?.();const t=performance.now();parse(mode);times[mode?'baseline':'cached'].push(Math.round(performance.now()-t));
}
console.log(JSON.stringify(times));
