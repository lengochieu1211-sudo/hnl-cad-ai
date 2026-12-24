import assert from 'node:assert/strict';
import {parseDxfString} from '../src/cad2d/dxfParser';
import {convertDwgEntity} from '../src/cad2d/dwgLoader';
import type {CadEntity} from '../src/cad2d/types';
const DXF=[0,'SECTION',2,'HEADER',9,'$DIMASZ',40,2,9,'$DIMSCALE',40,4,0,'ENDSEC',
 0,'SECTION',2,'ENTITIES',0,'LEADER',8,'0',3,'NONEXISTENT',71,1,10,0,20,0,10,100,20,0,0,'ENDSEC',0,'EOF'].join('\n')+'\n';
const xs=parseDxfString(DXF,'header-scale.dxf').entities;
const head=xs.find(e=>e.type==='SOLID');
assert(head?.type==='SOLID');assert.equal(head.points[1].x,8,'honor DXF saved header scale with no style');
const ctx={layersMap:new Map(),renderedAttribHandles:new Set<string>(),blockMap:new Map(),
 styleFonts:new Map(),ltypeDashes:new Map(),insertXClipMap:new Map(),dictXClipMap:new Map(),
 leaderStyles:{dim:new Map(),multi:new Map(),header:{DIMASZ:2,DIMSCALE:4}}};
const es:CadEntity[]=[];
convertDwgEntity({type:'LEADER',layer:'0',styleName:'NONEXISTENT',isArrowheadEnabled:true,
 vertices:[{x:0,y:0},{x:100,y:0}]} as Parameters<typeof convertDwgEntity>[0],ctx,es);
const h=es.find(e=>e.type==='SOLID');
assert(h?.type==='SOLID');assert.equal(h.points[1].x,8,'honor DWG saved header scale with no style');
console.log('PASS LEADER fallback header size × scale, no invented style');
