import assert from 'node:assert/strict';
import { chromium } from 'playwright';
const origin=process.env.HNL_CAD_TEST_URL||'http://127.0.0.1:4173';
function fixturePdf(count=32){
 const objects=[null,'<< /Type /Catalog /Pages 2 0 R /OCProperties << /OCGs [4 0 R] /D << /Order [4 0 R] /ON [4 0 R] >> >> >>','', '<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>','<< /Type /OCG /Name (Grid synthetic) >>'];
 const kids=[];
 for(let p=1;p<=count;p++){
  const pageId=objects.length,streamId=pageId+1; kids.push(pageId+' 0 R');
  const w=p===1?842:p===2?1191:p%2===0?842:595,h=p===1?1191:p===2?842:p%2===0?595:842;
  objects.push('<< /Type /Page /Parent 2 0 R /MediaBox [0 0 '+w+' '+h+'] /Rotate '+(p===1?270:0)+' /Resources << /Font << /F1 3 0 R >> /Properties << /Grid 4 0 R >> >> /Contents '+streamId+' 0 R >>');
  let raw='BT /F1 24 Tf 50 150 Td (PDF PAGE '+p+') Tj ET';
  // Distinct broad color tiles allow the test to compare crop registration
  // without making text antialiasing/font-dependent pixel claims.
  raw+='\n/OC /Grid BDC';
  for(let x=0;x<w;x+=60)for(let y=0;y<h;y+=60)raw+='\n'+((x+y)%120?'0.8 0.1 0.1':'0.1 0.2 0.8')+' rg '+x+' '+y+' 38 38 re f';
  raw+='\nEMC';
  objects.push('<< /Length '+Buffer.byteLength(raw)+' >>\nstream\n'+raw+'\nendstream');
 }
 objects[2]='<< /Type /Pages /Kids ['+kids.join(' ')+'] /Count '+count+' >>';
 let result='%PDF-1.4\n',offsets=[0];
 for(let i=1;i<objects.length;i++){offsets.push(Buffer.byteLength(result));result+=i+' 0 obj\n'+objects[i]+'\nendobj\n';}
 const loc=Buffer.byteLength(result);result+='xref\n0 '+objects.length+'\n0000000000 65535 f \n';
 for(let i=1;i<objects.length;i++)result+=String(offsets[i]).padStart(10,'0')+' 00000 n \n';
 result+='trailer\n<< /Size '+objects.length+' /Root 1 0 R >>\nstartxref\n'+loc+'\n%%EOF\n';
 return Buffer.from(result);
}
const browser=await chromium.launch({executablePath:process.env.HNL_TEST_CHROMIUM||undefined,args:['--no-sandbox','--disable-dev-shm-usage']});
try{
 const page=await browser.newPage({viewport:{width:393,height:852},isMobile:true,hasTouch:true,deviceScaleFactor:1});
 const errors=[];page.on('pageerror',e=>errors.push(e.message));
 await page.goto(origin);
 await page.locator('input[type=file]').setInputFiles({name:'32-pages.pdf',mimeType:'application/pdf',buffer:fixturePdf()});
 await page.waitForFunction(()=>{const c=document.querySelector('[data-testid=pdf-base-canvas]');return c?.width>c?.height&&c?.width>300;});
 assert.equal(await page.getByTitle('Lưu ảnh trang',{exact:true}).isEnabled(),true,'authored rotation permits image export');
 await page.locator('[data-testid=pdf-text-layer] .hnl-pdf-text span').first().waitFor({state:'attached'});
 await page.getByTitle('Xoay 90°',{exact:true}).click();
 await page.waitForFunction(()=>{const c=document.querySelector('[data-testid=pdf-base-canvas]');return c?.height>c?.width&&c?.height>300;});
 await page.getByTitle('Khôi phục hướng trang gốc').click();
 await page.waitForFunction(()=>{const c=document.querySelector('[data-testid=pdf-base-canvas]');return c?.width>c?.height&&c?.width>300;});
 console.log('PASS A3 rotated MediaBox respects authored landscape in single mode; original orientation reset and export');
 await page.getByRole('button',{name:'Nhiều trang',exact:true}).click({timeout:30000});
 const scroll=page.locator('[data-hnl-pdf-continuous]');
 const plus=page.getByTestId('pdf-continuous-zoom-in');
 const preset=page.getByTestId('pdf-continuous-zoom-preset');
 await scroll.waitFor();
 await scroll.locator('canvas[role=img]').first().waitFor({state:'visible',timeout:30000});
 const size=()=>scroll.evaluate(el=>({width:el.clientWidth,content:el.scrollWidth,top:el.scrollTop,canvases:el.querySelectorAll('canvas[role=img]').length}));
 const before=await size();assert(before.content<=before.width+2);
 const pageBox=await scroll.locator('[data-pdf-page="1"]').boundingBox();assert(pageBox.width>pageBox.height,'authored PDF rotation preserved');
 await scroll.locator('[data-pdf-page="2"] canvas[role=img]').waitFor({state:'visible',timeout:30000});
 const box2=await scroll.locator('[data-pdf-page="2"]').boundingBox();assert(box2.width>box2.height,'A3 landscape MediaBox stays landscape');
 await page.getByRole('button',{name:'Toàn màn hình PDF'}).click();
 await plus.waitFor({state:'visible'});
 await plus.click();
 await page.waitForFunction(()=>document.querySelector('[data-hnl-pdf-continuous]').scrollWidth>document.querySelector('[data-hnl-pdf-continuous]').clientWidth*1.25);
 await page.getByRole('button',{name:'Thoát toàn màn hình PDF'}).click();
 await page.getByTitle('Vừa màn hình (100%)',{exact:true}).click();
 await page.waitForFunction(()=>document.querySelector('[data-hnl-pdf-continuous]').scrollWidth<=document.querySelector('[data-hnl-pdf-continuous]').clientWidth+2);
 console.log('PASS A3 landscape in both storage forms and fullscreen zoom controls');
 await plus.click();
 await page.waitForFunction(()=>document.querySelector('[data-hnl-pdf-continuous]').scrollWidth>document.querySelector('[data-hnl-pdf-continuous]').clientWidth*1.25);
 assert.match(await preset.innerText(),/150%/);
 assert((await size()).canvases<=3);
 await page.getByTitle('Vừa màn hình (100%)',{exact:true}).click();
 await page.waitForFunction(()=>document.querySelector('[data-hnl-pdf-continuous]').scrollWidth<=document.querySelector('[data-hnl-pdf-continuous]').clientWidth+2);
 // Scroll to a later page, then perform a native two-finger pinch, preserving
 // the page underneath the focal point rather than resetting to page 1.
 await scroll.evaluate(el=>{el.scrollTop=2600;});
 await page.waitForTimeout(700);
 const box=await scroll.boundingBox(),cx=box.x+box.width/2,cy=box.y+box.height*.4;
 const focal=()=>page.evaluate(({x,y})=>{const e=document.elementFromPoint(x,y)?.closest('[data-pdf-page]');return e?.getAttribute('data-pdf-page')??null;},{x:cx,y:cy});
 const pageBefore=await focal();assert(pageBefore&&Number(pageBefore)>1);
 const cdp=await page.context().newCDPSession(page);
 const tp=(x,id)=>({x,y:cy,id,radiusX:4,radiusY:4,force:1});
 // Real fingers rarely land simultaneously; first finger can already have moved.
 await cdp.send('Input.dispatchTouchEvent',{type:'touchStart',touchPoints:[tp(cx-35,0)]});
 await page.waitForTimeout(70);
 await cdp.send('Input.dispatchTouchEvent',{type:'touchMove',touchPoints:[tp(cx-45,0)]});
 await cdp.send('Input.dispatchTouchEvent',{type:'touchStart',touchPoints:[tp(cx-45,0),tp(cx+35,1)]});
 await cdp.send('Input.dispatchTouchEvent',{type:'touchMove',touchPoints:[tp(cx-75,0),tp(cx+75,1)]});
 await cdp.send('Input.dispatchTouchEvent',{type:'touchEnd',touchPoints:[]});
 await page.waitForFunction(()=>document.querySelector('[data-hnl-pdf-continuous]').scrollWidth>document.querySelector('[data-hnl-pdf-continuous]').clientWidth*1.6);
 await page.waitForTimeout(800);
 assert.equal(await focal(),pageBefore,'pinch retains selected page under the touch midpoint');
 assert((await size()).canvases<=3);
 assert.equal(errors.length,0,errors.join('; '));
 console.log('PASS 32-page actual PDF: width zoom, reset, sequential native pinch and focal page anchor, max three rendered pages at 393px');
 const oldTop=(await size()).top;
 const dp=(y)=>({x:cx,y,id:2,radiusX:4,radiusY:4,force:1});
 await cdp.send('Input.dispatchTouchEvent',{type:'touchStart',touchPoints:[dp(cy)]});
 await cdp.send('Input.dispatchTouchEvent',{type:'touchMove',touchPoints:[dp(cy-85)]});
 await page.waitForTimeout(130);
 await cdp.send('Input.dispatchTouchEvent',{type:'touchEnd',touchPoints:[]});
 assert((await size()).top>oldTop+45,'one finger still scrolls PDF pages');
 console.log('PASS one-finger swipe after pinch');
 // Persist exact document-relative reading position when WebView is reloaded.
 await scroll.evaluate(el=>{el.scrollLeft=Math.max(0,el.scrollWidth-el.clientWidth)*.37;el.scrollTop+=90;});
 await page.waitForTimeout(900);
 await page.waitForFunction(async()=>{
   const session=JSON.parse(localStorage.getItem('hnl_active_session_v1')||'null');
   const checkpoint=JSON.parse(localStorage.getItem('hnl_viewer_checkpoint_v1')||'null');
   if(!session||checkpoint?.state?.pdfViewMode!=='continuous'||!checkpoint?.state?.continuousAnchor)return false;
   const db=await new Promise((ok,no)=>{const q=indexedDB.open('cadfast_recent_db',1);q.onsuccess=()=>ok(q.result);q.onerror=()=>no(q.error);});
   return await new Promise(ok=>{if(!db.objectStoreNames.contains('files')){db.close();return ok(false);}
     const q=db.transaction('files').objectStore('files').getKey(session.id);q.onsuccess=()=>{db.close();ok(q.result===session.id);};q.onerror=()=>{db.close();ok(false);};});
 });
 const state=()=>page.evaluate(()=>JSON.parse(localStorage.getItem('hnl_viewer_checkpoint_v1')).state);
 const stored=await state();assert(stored.continuousAnchor.page>0);assert(stored.continuousAnchor.fractionX>.2);
 await page.reload();
 await page.getByRole('button',{name:'Nhiều trang',exact:true}).waitFor();
 await scroll.waitFor();
 await scroll.locator('canvas[role=img]').first().waitFor({state:'visible',timeout:30000});
 await page.waitForTimeout(1200);
 const recovered=await state();
 assert.equal(await page.getByRole('button',{name:'Nhiều trang',exact:true}).getAttribute('aria-pressed'),'true');
 assert.equal(recovered.continuousZoom,stored.continuousZoom);
 assert.equal(recovered.continuousAnchor.page,stored.continuousAnchor.page);
 assert(Math.abs(recovered.continuousAnchor.fractionX-stored.continuousAnchor.fractionX)<.025);
 assert(Math.abs(recovered.continuousAnchor.fractionY-stored.continuousAnchor.fractionY)<.025);
 assert.equal(errors.length,0,errors.join('; '));
 console.log('PASS continuous PDF cold reload: reading mode, zoom, page and horizontal/vertical anchor');
 // At high zoom, one detail canvas covers only the visible page viewport.
 for(let i=0;i<8&&!/800%/.test(await preset.innerText());i++)await preset.click();
 assert.match(await preset.innerText(),/800%/);
 const detail=scroll.locator('[data-hnl-pdf-detail]');
 await detail.waitFor({state:'visible',timeout:30000});
 const detailInfo=()=>detail.evaluate(el=>({w:el.width,h:el.height,l:el.style.left,t:el.style.top,parent:el.closest('[data-pdf-page]').getAttribute('data-pdf-page'),cssW:el.getBoundingClientRect().width,cssH:el.getBoundingClientRect().height,pointer:getComputedStyle(el).pointerEvents,base:el.closest('[data-pdf-page]').querySelector('canvas[role=img]').width,content:el.closest('[data-pdf-page]').getBoundingClientRect().width}));
 const first=await detailInfo();
 assert(first.w*first.h<=1600000&&first.w<=4096&&first.h<=4096);
 assert(first.cssW<=(await scroll.boundingBox()).width+1 && first.cssH<=(await scroll.boundingBox()).height+1);
 assert(first.w/first.cssW>first.base/first.content*1.25,'detail pixel density exceeds the capped full-page bitmap');
 assert.equal(first.pointer,'none','native text interaction remains above tile');
 const pixelRegistration=()=>detail.evaluate(tile=>{
   const base=tile.closest('[data-pdf-page]').querySelector('canvas[role=img]');
   const b=base.getContext('2d').getImageData(0,0,base.width,base.height),d=tile.getContext('2d').getImageData(0,0,tile.width,tile.height);
   const br=base.getBoundingClientRect(),tr=tile.getBoundingClientRect();
   const key=(pixels,x,y)=>{const i=(y*pixels.width+x)*4;return [pixels.data[i],pixels.data[i+1],pixels.data[i+2]];};
   let compared=0,matching=0;
   for(let y=5;y<tile.height-5;y+=8)for(let x=5;x<tile.width-5;x+=8){
     const bx=Math.floor((tr.left-br.left+(x+.5)*tr.width/tile.width)*base.width/br.width);
     const by=Math.floor((tr.top-br.top+(y+.5)*tr.height/tile.height)*base.height/br.height);
     if(bx<2||by<2||bx>=base.width-2||by>=base.height-2)continue;
     const ref=key(b,bx,by);
     if(Math.max(...ref)-Math.min(...ref)<60)continue;
     const distance=(p,q)=>p.reduce((acc,n,i)=>acc+Math.abs(n-q[i]),0);
     if([[-2,-2],[-2,2],[2,-2],[2,2]].some(([dx,dy])=>distance(ref,key(b,bx+dx,by+dy))>8))continue;
     compared++;if(distance(ref,key(d,x,y))<24)matching++;
   }
   return {compared,matching};
 });
 const pixels=await pixelRegistration();
 assert(pixels.compared>30&&pixels.matching/pixels.compared>.85,'crop aligns with the underlying rotated page '+JSON.stringify(pixels));
 assert.equal(await detail.count(),1); assert((await size()).canvases<=3);
 await scroll.evaluate(el=>{el.scrollLeft=el.scrollLeft<100?180:el.scrollLeft-150;});
 await page.waitForFunction(previous=>document.querySelector('[data-hnl-pdf-detail]')?.style.left!==previous&&!!document.querySelector('[data-hnl-pdf-detail]'),first.l);
 await detail.waitFor({state:'visible',timeout:30000});
 const moved=await detailInfo();assert.notEqual(moved.l,first.l);
 const movedPixels=await pixelRegistration();assert(movedPixels.compared>30&&movedPixels.matching/movedPixels.compared>.85);
 await page.getByTitle('Xoay 90°',{exact:true}).click();
 await detail.waitFor({state:'visible',timeout:30000});
 const rotatedPixels=await pixelRegistration();assert(rotatedPixels.compared>30&&rotatedPixels.matching/rotatedPixels.compared>.85,'rotated crop stays registered '+JSON.stringify(rotatedPixels));
 console.log('PASS cropped pixel alignment: '+JSON.stringify({pixels,movedPixels,rotatedPixels}));
 const coloredCount=()=>detail.evaluate(tile=>{
   const d=tile.getContext('2d').getImageData(0,0,tile.width,tile.height).data;let n=0;
   for(let i=0;i<d.length;i+=64)if(Math.max(d[i],d[i+1],d[i+2])-Math.min(d[i],d[i+1],d[i+2])>60)n++;
   return n;
 });
 const colorsOn=await coloredCount();assert(colorsOn>30);
 await page.locator('header button').filter({has:page.locator('svg.lucide-layers')}).click();
 await page.getByRole('button',{name:'Grid synthetic',exact:true}).click();
 await page.getByText('Layer PDF (CAD OCG)',{exact:true}).locator('..').locator('button').click();
 await page.waitForFunction(()=>{
   const tile=document.querySelector('[data-hnl-pdf-detail]');
   if(!tile)return false;
   const d=tile.getContext('2d').getImageData(0,0,tile.width,tile.height).data;
   for(let i=0;i<d.length;i+=64)if(Math.max(d[i],d[i+1],d[i+2])-Math.min(d[i],d[i+1],d[i+2])>60)return false;
   return true;
 },{}, {timeout:30000});
 assert.equal(await coloredCount(),0);
 console.log('PASS OCG revision invalidates old tile and respects hidden layer');

 await page.getByTitle('Vừa màn hình (100%)',{exact:true}).click();
 await detail.waitFor({state:'detached',timeout:30000});
 assert.equal(errors.length,0,errors.join('; '));
 console.log('PASS bounded idle detail at 800%, scroll relocation, fit reset and retained max three base canvases');
 await page.close();
 const small=await browser.newPage({viewport:{width:320,height:680},isMobile:true,hasTouch:true,deviceScaleFactor:2});
 await small.goto(origin);
 await small.locator('input[type=file]').setInputFiles({name:'A3-landscape.pdf',mimeType:'application/pdf',buffer:fixturePdf(4)});
 const base=small.getByTestId('pdf-base-canvas');
 await small.waitForFunction(()=>{const c=document.querySelector('[data-testid=pdf-base-canvas]');return c?.width>c?.height&&c?.width>300;});
 const portrait=await base.boundingBox();assert(portrait.width<=320&&portrait.width>portrait.height);
 await small.setViewportSize({width:680,height:320});
 await small.waitForFunction(previous=>{const c=document.querySelector('[data-testid=pdf-base-canvas]');const r=c?.getBoundingClientRect();const box=c?.parentElement?.parentElement;return !!r&&!!box&&Math.abs(r.width-previous)>5&&r.height<=box.clientHeight-14&&r.width<=box.clientWidth-14;},portrait.width);
 const landscape=await base.boundingBox();assert(landscape.width>landscape.height&&landscape.width<=680);
 await small.setViewportSize({width:320,height:680});
 await small.waitForFunction(()=>document.querySelector('[data-testid=pdf-base-canvas]')?.getBoundingClientRect().width<=320);
 await small.getByRole('button',{name:'Nhiều trang',exact:true}).click();
 const sc=small.locator('[data-hnl-pdf-continuous]');
 await sc.locator('canvas[role=img]').first().waitFor({state:'visible'});
 await small.getByTestId('pdf-continuous-zoom-in').click();
 await small.waitForFunction(()=>document.querySelector('[data-hnl-pdf-continuous]').scrollWidth>document.querySelector('[data-hnl-pdf-continuous]').clientWidth*1.25);
 const p1=await sc.locator('[data-pdf-page="1"]').boundingBox();assert(p1.width>p1.height);
 console.log('PASS 320px / DPR2 and physical landscape resize preserve A3 aspect ratio, zoom remains available');
 await small.close();
}finally{await browser.close();}
