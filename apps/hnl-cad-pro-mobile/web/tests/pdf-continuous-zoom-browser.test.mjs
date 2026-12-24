import assert from 'node:assert/strict';
import { chromium } from 'playwright';
const origin=process.env.HNL_CAD_TEST_URL||'http://127.0.0.1:4173';
function fixturePdf(count=32){
 const objects=[null,'<< /Type /Catalog /Pages 2 0 R >>','', '<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>'];
 const kids=[];
 for(let p=1;p<=count;p++){
  const pageId=objects.length,streamId=pageId+1; kids.push(pageId+' 0 R');
  const w=p%2===0?842:595,h=p%2===0?595:842;
  objects.push('<< /Type /Page /Parent 2 0 R /MediaBox [0 0 '+w+' '+h+'] /Rotate '+(p===1?90:0)+' /Resources << /Font << /F1 3 0 R >> >> /Contents '+streamId+' 0 R >>');
  const raw='BT /F1 24 Tf 50 150 Td (PDF PAGE '+p+') Tj ET';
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
 await page.getByRole('button',{name:'Nhiều trang',exact:true}).click({timeout:30000});
 const scroll=page.locator('[data-hnl-pdf-continuous]');
 const plus=page.getByTestId('pdf-continuous-zoom-in');
 const preset=page.getByTestId('pdf-continuous-zoom-preset');
 await scroll.waitFor();
 await scroll.locator('canvas[role=img]').first().waitFor({state:'visible',timeout:30000});
 const size=()=>scroll.evaluate(el=>({width:el.clientWidth,content:el.scrollWidth,top:el.scrollTop,canvases:el.querySelectorAll('canvas').length}));
 const before=await size();assert(before.content<=before.width+2);
 const pageBox=await scroll.locator('[data-pdf-page="1"]').boundingBox();assert(pageBox.width>pageBox.height,'authored PDF rotation preserved');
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
 await cdp.send('Input.dispatchTouchEvent',{type:'touchStart',touchPoints:[tp(cx-35,0),tp(cx+35,1)]});
 await cdp.send('Input.dispatchTouchEvent',{type:'touchMove',touchPoints:[tp(cx-75,0),tp(cx+75,1)]});
 await cdp.send('Input.dispatchTouchEvent',{type:'touchEnd',touchPoints:[]});
 await page.waitForFunction(()=>document.querySelector('[data-hnl-pdf-continuous]').scrollWidth>document.querySelector('[data-hnl-pdf-continuous]').clientWidth*1.6);
 await page.waitForTimeout(800);
 assert.equal(await focal(),pageBefore,'pinch retains selected page under the touch midpoint');
 assert((await size()).canvases<=3);
 assert.equal(errors.length,0,errors.join('; '));
 console.log('PASS 32-page actual PDF: width zoom, reset, native pinch and focal page anchor, max three rendered pages at 393px');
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
 await page.close();
}finally{await browser.close();}
