import assert from 'node:assert/strict';
import { createCanvas } from '@napi-rs/canvas';
import { parseDxfString } from '../src/cad2d/dxfParser';
import { renderCad2D } from '../src/cad2d/renderer';

const w=393,h=852,anchorY=350;
const make=()=>createCanvas(w,h);
Object.defineProperty(globalThis,'window',{value:{devicePixelRatio:1},configurable:true});
Object.defineProperty(globalThis,'document',{value:{createElement:make},configurable:true});
const overlay = {
  selectedIds:new Set<string>(),activeTool:'pan' as const,draftPoints:[],cursorWorld:null,
  snap:null,lightTheme:false,showGrid:false,showLoupe:false,touchScreenPos:null,
  measurePoints:[],marqueeBox:null,snapLabelMap:{},canvasWidth:w,canvasHeight:h,
};
const dxf=[0,'SECTION',2,'ENTITIES',
           0,'ATTRIB',8,'0',420,16711680,2,'A',1,'H',10,100,20,50,11,0,21,0,40,40,74,3,
           0,'TEXT',8,'0',420,65280,1,'H',10,70,20,0,40,40,
           0,'ENDSEC',0,'EOF'].join('\n')+'\n';
const doc=parseDxfString(dxf,'canvas.dxf');
const canvas=make();
renderCad2D(canvas as unknown as HTMLCanvasElement,doc,{offsetX:140,offsetY:anchorY,zoom:1},overlay);
const pix=canvas.getContext('2d').getImageData(0,0,w,h).data;
const collect=(color:'red'|'green')=>{
 const coords:{x:number;y:number}[]=[];
 for(let y=280;y<430;y++)for(let x=105;x<250;x++){
  const i=(y*w+x)*4;
  const isRed=pix[i]>165&&pix[i+1]<90&&pix[i+2]<90;
  const isGreen=pix[i+1]>165&&pix[i]<90&&pix[i+2]<90;
  if(color==='red'?isRed:isGreen)coords.push({x,y});
 }
 return coords;
};
const red=collect('red'), green=collect('green');
assert(red.length>25,'red attribute glyph painted');
assert(green.length>25,'green control TEXT painted');
assert(red.every(p=>p.y>=anchorY-1 && p.x>=140 && p.x<175),'top-justified ATT draws below its preserved origin');
assert(green.every(p=>p.y<=anchorY+1 && p.x>=210),'plain TEXT keeps alphabetic baseline');
console.log(JSON.stringify({result:'PASS actual CAD canvas pixels at 393×852',attributeY:[Math.min(...red.map(x=>x.y)),Math.max(...red.map(x=>x.y))],plainTextY:[Math.min(...green.map(x=>x.y)),Math.max(...green.map(x=>x.y))],anchorY}));
