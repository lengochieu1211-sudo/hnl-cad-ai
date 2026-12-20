import assert from 'node:assert/strict';
import { chromium } from 'playwright';
import JSZip from 'jszip';
import XLSX from 'xlsx';

const origin=process.env.HNL_CAD_TEST_URL || 'http://127.0.0.1:4183';
const browser=await chromium.launch({executablePath:process.env.HNL_TEST_CHROMIUM || undefined, args:['--use-gl=angle','--use-angle=swiftshader','--enable-unsafe-swiftshader']});
const makePage=async()=> (await browser.newContext({viewport:{width:393,height:820}})).newPage();
const checkpoint=(p)=>p.evaluate(()=>JSON.parse(localStorage.getItem('hnl_viewer_checkpoint_v1')||'null'));
const load=(p,name,buffer)=>p.locator('input[type=file]').setInputFiles({name,mimeType:'application/octet-stream',buffer:Buffer.from(buffer)});
const waitState=(p,kind)=>p.waitForFunction(k=>JSON.parse(localStorage.getItem('hnl_viewer_checkpoint_v1')||'null')?.kind===k,kind);
const cacheReady=async(p)=>{
  await p.waitForFunction(async()=>{
    const session=JSON.parse(localStorage.getItem('hnl_active_session_v1')||'null');
    if(!session)return false;
    const db=await new Promise((ok,no)=>{const q=indexedDB.open('cadfast_recent_db',1); q.onsuccess=()=>ok(q.result);q.onerror=()=>no(q.error);});
    return await new Promise(ok=>{
      if(!db.objectStoreNames.contains('files')){db.close();return ok(false);}
      const q=db.transaction('files').objectStore('files').getKey(session.id);
      q.onsuccess=()=>{db.close();ok(q.result===session.id);};
      q.onerror=()=>{db.close();ok(false);};
    });
  });
};
const warm=async(p)=>{
  const before=await p.evaluate(()=>{window.keepLiveSentinel=142;return performance.timeOrigin;});
  const other=await p.context().newPage();
  await other.goto('about:blank');
  await p.evaluate(()=>window.dispatchEvent(new Event('hnl-native-background')));
  await p.bringToFront();
  assert.equal(await p.evaluate(()=>window.keepLiveSentinel),142);
  assert.equal(await p.evaluate(()=>performance.timeOrigin),before);
  await other.close();
};
const pdf=()=>{
 let s='%PDF-1.4\n';
 const body=['<< /Type /Catalog /Pages 2 0 R >>','<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>',
  '<< /Type /Page /Parent 2 0 R /MediaBox [0 0 550 740] /Resources << >> /Contents 5 0 R >>',
  '<< /Type /Page /Parent 2 0 R /MediaBox [0 0 550 740] /Resources << >> /Contents 5 0 R >>',
  '<< /Length 0 >>\nstream\n\nendstream'];
 const offsets=[0];body.forEach((row,i)=>{offsets.push(s.length);s+=`${i+1} 0 obj\n${row}\nendobj\n`;});
 const x=s.length;s+='xref\n0 6\n0000000000 65535 f \n';
 for(const pos of offsets.slice(1))s+=String(pos).padStart(10,'0')+' 00000 n \n';
 return s+'trailer\n<< /Root 1 0 R /Size 6 >>\nstartxref\n'+x+'\n%%EOF\n';
};
try {
  const cad=await makePage(); await cad.goto(origin);
  const fixture=[0,'SECTION',2,'ENTITIES',0,'LINE',8,'0',10,0,20,0,11,300,21,300,0,'ENDSEC',0,'EOF'].join('\n')+'\n';
  await load(cad,'resume.dxf',fixture);
  const canvas=cad.locator('canvas').first();
  await canvas.waitFor(); await waitState(cad,'2d'); await cacheReady(cad);
  const initial=(await checkpoint(cad)).state;
  await canvas.hover(); await cad.mouse.wheel(0,-350);
  await cad.waitForFunction(z=>JSON.parse(localStorage.getItem('hnl_viewer_checkpoint_v1'))?.state.zoom!==z,initial.zoom);
  await warm(cad);
  const savedCad=(await checkpoint(cad)).state;
  await cad.reload(); await canvas.waitFor(); await cad.waitForTimeout(750);
  const resumedCad=(await checkpoint(cad)).state;
  assert.equal(resumedCad.zoom,savedCad.zoom);
  assert(Math.abs(resumedCad.worldX-savedCad.worldX)<1e-6);
  assert(Math.abs(resumedCad.worldY-savedCad.worldY)<1e-6);
  console.log('PASS CAD warm state retained; DXF reload restores zoom and world centre.');
  await cad.close();

  const p=await makePage(); await p.goto(origin); await load(p,'resume.pdf',pdf());
  await p.getByText(/PDF · Trang 1\/2/).waitFor();
  await p.getByTitle('Nhấn để nhập số trang nhanh').locator('..').getByRole('button').last().click();
  await p.getByTestId('pdf-zoom-in-btn').click();
  await p.getByText(/PDF · Trang 2\/2 · 150%/).waitFor();
  await waitState(p,'pdf'); await cacheReady(p); await warm(p);
  await p.reload(); await p.getByText(/PDF · Trang 2\/2 · 150%/).waitFor();
  await p.waitForFunction(()=>[...document.querySelectorAll('canvas')].some(c=>c.width>100));
  console.log('PASS PDF warm state retained; reload restores page 2 and 150% zoom.');
  await p.close();

  const office=await makePage(); await office.goto(origin);
  const docx=new JSZip();
  docx.file('[Content_Types].xml','<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/></Types>');
  docx.file('_rels/.rels','<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/></Relationships>');
  docx.file('word/document.xml','<w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body>'+
    Array.from({length:70},(_,i)=>`<w:p><w:r><w:t>Word resume paragraph ${i}</w:t></w:r></w:p>`).join('')+'</w:body></w:document>');
  await load(office,'resume.docx',await docx.generateAsync({type:'nodebuffer'}));
  await office.getByText('Word resume paragraph 60',{exact:true}).waitFor();
  const scroll=office.getByTestId('office-view-scroll');
  await scroll.evaluate(el=>{el.scrollTop=420;});
  await office.waitForFunction(()=>JSON.parse(localStorage.getItem('hnl_viewer_checkpoint_v1')||'{}').state?.scrollY>=400);
  await cacheReady(office);await warm(office);await office.reload();
  await office.waitForFunction(()=>document.querySelector('[data-testid=office-view-scroll]')?.scrollTop>=400);
  console.log('PASS Word DOCX restores scroll after content is rebuilt.');
  await office.close();

  const x=await makePage();await x.goto(origin);
  const wb=XLSX.utils.book_new();
  XLSX.utils.book_append_sheet(wb,XLSX.utils.aoa_to_sheet([['Alpha']]),'Sheet_A');
  XLSX.utils.book_append_sheet(wb,XLSX.utils.aoa_to_sheet([['Beta']]),'Sheet_B');
  await load(x,'resume.xlsx',XLSX.write(wb,{type:'buffer',bookType:'xlsx'}));
  await x.getByRole('button',{name:'Sheet_B',exact:true}).click();
  await x.waitForFunction(()=>JSON.parse(localStorage.getItem('hnl_viewer_checkpoint_v1')||'{}').state?.sheet===1);
  await cacheReady(x);await x.reload();
  await x.getByText('Beta',{exact:true}).first().waitFor();
  console.log('PASS Excel restores active sheet.');
  await x.close();

  const a=await makePage();await a.goto(origin);
  const zip=new JSZip();zip.file('details/a.txt','hello from archive');
  await load(a,'resume.zip',await zip.generateAsync({type:'nodebuffer'}));
  await a.getByText('details',{exact:true}).click();
  await a.getByText('a.txt',{exact:true}).waitFor();
  await a.waitForFunction(()=>JSON.parse(localStorage.getItem('hnl_viewer_checkpoint_v1')||'{}').state?.directory==='details');
  await cacheReady(a);await a.reload();await a.getByText('a.txt',{exact:true}).waitFor();
  console.log('PASS ZIP restores the last browsed folder.');
  await a.close();

  const model=await makePage();await model.goto(origin);
  const obj='o Cube\nv 0 0 0\nv 1 0 0\nv 0 1 0\nv 0 0 1\nf 1 2 3\nf 1 3 4\nf 1 4 2\nf 2 4 3\n';
  await load(model,'resume.obj',obj);
  await waitState(model,'3d'); await cacheReady(model);
  const firstModel=(await checkpoint(model)).state;
  const area=await model.locator('canvas').first().boundingBox();
  await model.mouse.move(area.x+area.width/2,area.y+area.height/2);
  await model.mouse.down();
  await model.mouse.move(area.x+area.width/2+45,area.y+area.height/2+35,{steps:5});
  await model.mouse.up();
  await model.waitForFunction(old=>JSON.stringify(JSON.parse(localStorage.getItem('hnl_viewer_checkpoint_v1')||'{}').state?.position)!==JSON.stringify(old),firstModel.position);
  await model.waitForTimeout(900);
  await warm(model);
  const oldModel=(await checkpoint(model)).state;
  await model.reload(); await model.locator('canvas').first().waitFor();
  await model.waitForTimeout(750);
  const newModel=(await checkpoint(model)).state;
  for(const field of ['position','target']) oldModel[field].forEach((v,i)=>assert(Math.abs(v-newModel[field][i])<1e-5));
  console.log('PASS 3D OBJ camera/orbit target persist.');
  await model.close();

  const external=await makePage();await external.goto(origin);
  await load(external,'old.txt','Previous session');
  await cacheReady(external);
  const oldId=await external.evaluate(()=>JSON.parse(localStorage.getItem('hnl_active_session_v1')).id);
  let didFlashOld=false;
  await external.exposeFunction('markOldMounted',()=>{didFlashOld=true;});
  await external.addInitScript(()=>{
    const obs=new MutationObserver(()=>{
      if(document.body?.innerText?.includes('Previous session'))void window.markOldMounted();
    });
    obs.observe(document,{subtree:true,childList:true,characterData:true});
    window.AndroidBridge={checkPendingIntentFile:()=>{
      setTimeout(()=>{
        window.__onAndroidFileSelected?.('new.txt',btoa('New incoming session'));
      },500);
      return true;
    }};
  });
  await external.reload();
  await external.getByText('New incoming session',{exact:true}).waitFor();
  assert(!didFlashOld);
  const newId=await external.evaluate(()=>JSON.parse(localStorage.getItem('hnl_active_session_v1')).id);
  assert.notEqual(oldId,newId);
  console.log('PASS pending Android open takes precedence over automatic recovery.');
  await external.close();
} finally { await browser.close(); }
