import assert from 'node:assert/strict';
import { createCanvas } from '@napi-rs/canvas';
import { parseDxfString } from '../src/cad2d/dxfParser';
import { renderCad2D } from '../src/cad2d/renderer';
const w=393,h=852;
const make=()=>createCanvas(w,h);
Object.defineProperty(globalThis,'window',{value:{devicePixelRatio:1},configurable:true});
Object.defineProperty(globalThis,'document',{value:{createElement:make},configurable:true});
const overlay = {selectedIds:new Set<string>(),activeTool:'pan' as const,draftPoints:[],cursorWorld:null,
  snap:null,lightTheme:false,showGrid:false,showLoupe:false,touchScreenPos:null,
  measurePoints:[],marqueeBox:null,snapLabelMap:{},canvasWidth:w,canvasHeight:h};
const dxf=[0,'SECTION',2,'ENTITIES',0,'MULTILEADER',8,'0',420,16711680,
  300,'CONTEXT_DATA{',10,40,20,-90,290,1,304,'H',12,45,22,1,44,6,171,7,140,7,
  302,'LEADER{',290,1,10,38,20,0,
  304,'LEADER_LINE{',10,0,20,0,10,25,20,0,305,'}',303,'}',301,'}',170,1,342,'0',
  0,'ENDSEC',0,'EOF'].join('\n')+'\n';
const doc=parseDxfString(dxf,'leader-canvas.dxf');
const canvas=make();
renderCad2D(canvas as unknown as HTMLCanvasElement,doc,{offsetX:80,offsetY:350,zoom:4},overlay);
const pix=canvas.getContext('2d').getImageData(0,0,w,h).data;
const red=(x:number,y:number)=>{const i=(y*w+x)*4;return pix[i]>165&&pix[i+1]<90&&pix[i+2]<90;};
const count=(x0:number,x1:number,y0:number,y1:number)=>{
 let n=0;for(let y=y0;y<=y1;y++)for(let x=x0;x<=x1;x++)if(red(x,y))n++;return n;
};
const head=count(97,106,347,348)+count(97,106,352,353);
const glyph=count(260,300,315,345);
assert(head>8,'filled terminal triangle extends past thin leader stroke');
assert(glyph>15,'text draws beside leader and above the stored bottom anchor');
assert.equal(count(235,310,665,753),0,'no glyph at distant content base');
console.log(JSON.stringify({result:'PASS real CAD Canvas 393×852: rendered filled tip and text near leader',headPixels:head,nearAnchorTextPixels:glyph,remoteBaseTextPixels:0}));
