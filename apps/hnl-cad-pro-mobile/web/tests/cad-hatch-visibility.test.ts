import assert from 'node:assert/strict';
import { createCanvas, Path2D } from '@napi-rs/canvas';
import type { CadDocument, CadEntity, HatchEntity } from '../src/cad2d/types';
import { parseDxfString } from '../src/cad2d/dxfParser';
import { initialHideHatches } from '../src/cad2d/hatchVisibility';
import { findHitEntity, findSnapPoint } from '../src/cad2d/geometry';
import { renderCad2D, type RenderOverlayState } from '../src/cad2d/renderer';
import { exportDocumentToDxf } from '../src/cad2d/dxfWriter';
import { exportDocumentToSvg } from '../src/cad2d/svgExporter';

const pt = (x:number,y:number) => ({ x,y });
const hatch: HatchEntity = { id:'h', type:'HATCH', layer:'0', hexColor:'#FF0000', solid:true, opacity:1, loops:[[pt(10,10),pt(50,10),pt(50,50),pt(10,50)]] };
const line: CadEntity = { id:'line', type:'LINE', layer:'0', hexColor:'#00FF00', x1:10,y1:65,x2:50,y2:65 };
const doc:CadDocument = {...parseDxfString('0\nSECTION\n2\nENTITIES\n0\nENDSEC\n0\nEOF\n','sample.dxf'), layouts:undefined, entities:[hatch,line]};
assert.equal(initialHideHatches(doc,undefined),false);
const manyEntities = {...doc, entities:[hatch,...Array.from({length:49_999},(_,i)=>({...line,id:'line'+i}))]};
assert.equal(initialHideHatches(manyEntities,undefined),true);
assert.equal(initialHideHatches({...manyEntities,entities:manyEntities.entities.slice(1)},undefined),false);
assert.equal(initialHideHatches({...doc,entities:Array.from({length:1000},(_,i)=>({...hatch,id:String(i)}))},undefined),true);
assert.equal(initialHideHatches({...doc,entities:[{...hatch,loops:[Array.from({length:50_000},(_,i)=>pt(i,i))]}]},undefined),true);
assert.equal(initialHideHatches(manyEntities,false),false,'restoring previous explicit preference');
assert.equal(initialHideHatches(doc,true),true,'restoring previous explicit preference');
assert.equal(initialHideHatches({...doc,layouts:[{ name:'Model',isModel:true,tabOrder:0,viewports:[],entities:manyEntities.entities }]},undefined),true,'layout model complexity counted');
assert.equal(findHitEntity(doc,pt(30,30),2)?.id,'h');
assert.equal(findHitEntity(doc,pt(30,30),2,true),null);
assert.equal(findHitEntity(doc,pt(30,65),2,true)?.id,'line');
const sn = {osnap:true,gridSnap:false,gridStep:1};
assert.equal(findSnapPoint(doc,pt(10,10),2,sn)?.entityId,'h');
assert.equal(findSnapPoint(doc,pt(10,10),2,{...sn,hideHatches:true}),null);
assert.equal(findSnapPoint(doc,pt(10,65),2,{...sn,hideHatches:true})?.entityId,'line');

const w=393,h=852;
const make=()=>createCanvas(w,h);
Object.defineProperty(globalThis,'window',{value:{devicePixelRatio:1},configurable:true});
Object.defineProperty(globalThis,'document',{value:{createElement:make},configurable:true});
Object.defineProperty(globalThis,'Path2D',{value:Path2D,configurable:true});
const overlay: RenderOverlayState = {
  selectedIds:new Set<string>(),activeTool:'pan',draftPoints:[],cursorWorld:null,
  snap:null,lightTheme:false,showGrid:false,showLoupe:false,touchScreenPos:null,
  measurePoints:[],marqueeBox:null,snapLabelMap:{},canvasWidth:w,canvasHeight:h,
};
const canvas=make();
const camera={offsetX:100,offsetY:400,zoom:2};
const pixel=(x:number,y:number)=>Array.from(canvas.getContext('2d').getImageData(x,y,1,1).data);
const redraw=(drawing:CadDocument,hideHatches:boolean)=>renderCad2D(canvas as unknown as HTMLCanvasElement,drawing,camera,{...overlay,hideHatches});
const original=JSON.stringify(doc),dxf=exportDocumentToDxf(doc),svg=exportDocumentToSvg(doc);
redraw(doc,false);
const visible=pixel(160,340);
const originalLine=pixel(160,270);
assert(visible[0]>150 && visible[1]<80,'Hatch red visible');
redraw(doc,true);
assert(pixel(160,340)[0]<80,'Hatch hidden');
assert.deepEqual(pixel(160,270),originalLine,'other entities on same layer preserved');
redraw(doc,false);
assert.deepEqual(pixel(160,340),visible,'same camera/selection cache invalidates on toggle');
assert.equal(JSON.stringify(doc),original);
assert.equal(exportDocumentToDxf(doc),dxf,'DXF export unchanged');
assert.equal(exportDocumentToSvg(doc),svg,'SVG export unchanged');

const paper = {...doc, entities:[], activeLayoutName:'Layout1', layouts:[
  { name:'Model', isModel:true,tabOrder:0,viewports:[],entities:doc.entities },
  { name:'Layout1', isModel:false,tabOrder:1,entities:[],viewports:[
    { id:'vp',centerX:30,centerY:30,width:70,height:70,viewCenterX:30,viewCenterY:30,viewHeight:70,twistAngle:0,layer:'0' }
  ]}
]};
redraw(paper,false);
assert(pixel(160,340)[0]>150,'paper viewport model hatch visible');
redraw(paper,true);
assert(pixel(160,340)[0]<80,'paper viewport model hatch hidden');
console.log('PASS heavy/small/reopen default, hit/snap, same-layer canvas pixels, cache restore, viewport and exports');
