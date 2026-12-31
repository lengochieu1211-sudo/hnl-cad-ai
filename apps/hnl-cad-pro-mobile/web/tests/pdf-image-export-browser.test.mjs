import assert from 'node:assert/strict';
import fs from 'node:fs/promises';
import {chromium} from 'playwright';
import JSZip from 'jszip';
const origin=process.env.HNL_CAD_TEST_URL||'http://127.0.0.1:4173';
function fixture(){
 const a=[null,'<< /Type /Catalog /Pages 2 0 R >>','<< /Type /Pages /Kids [3 0 R 5 0 R 7 0 R] /Count 3 >>'];
 for(const [w,h,r] of [[842,595,0],[595,842,90],[595,842,0]]){const stream=a.length+1,raw='0.1 0.4 0.9 rg 25 25 200 160 re f';a.push(`<< /Type /Page /Parent 2 0 R /MediaBox [0 0 ${w} ${h}] /Rotate ${r} /Resources << >> /Contents ${stream} 0 R >>`);a.push(`<< /Length ${raw.length} >>\nstream\n${raw}\nendstream`);}
 let out='%PDF-1.4\n',idx=[0];for(let i=1;i<a.length;i++){idx.push(Buffer.byteLength(out));out+=i+' 0 obj\n'+a[i]+'\nendobj\n';}
 const x=Buffer.byteLength(out);out+='xref\n0 '+a.length+'\n0000000000 65535 f \n';for(let i=1;i<a.length;i++)out+=String(idx[i]).padStart(10,'0')+' 00000 n \n';
 return Buffer.from(out+'trailer\n<< /Size '+a.length+' /Root 1 0 R >>\nstartxref\n'+x+'\n%%EOF\n');
}
const browser=await chromium.launch({executablePath:process.env.HNL_TEST_CHROMIUM||undefined,args:['--no-sandbox','--disable-dev-shm-usage']});
const errors=[];
try{
 const page=await browser.newPage({viewport:{width:393,height:852},isMobile:true,hasTouch:true,acceptDownloads:true});
 page.on('pageerror',e=>errors.push(e.message));
 await page.goto(origin);await page.locator('input[type=file]').setInputFiles({name:'export-test.pdf',mimeType:'application/pdf',buffer:fixture()});
 await page.getByRole('button',{name:'Xuất PDF ra hình ảnh',exact:true}).click({timeout:30000});
 const dialog=page.getByRole('dialog',{name:'Xuất PDF ra hình ảnh'});
 await dialog.getByRole('combobox',{name:'DPI'}).selectOption('300');
 await page.screenshot({path:(process.env.RUNNER_TEMP||'/tmp')+'/cad-pdf-image-export-mobile.png'});
 let pending=page.waitForEvent('download',{timeout:45000});await dialog.getByRole('button',{name:'Xuất ảnh',exact:true}).click();
 let d=await pending;assert.equal(d.suggestedFilename(),'export-test_trang_001.png');const png=await fs.readFile(await d.path());assert.equal(png.readUInt32BE(16),Math.round(842*300/72));assert.equal(png.readUInt32BE(20),Math.round(595*300/72));const i=png.indexOf('pHYs');assert(i>0);assert.equal(png.readUInt32BE(i+4),11811);
 await dialog.getByRole('button',{name:'Đóng',exact:true}).click();
 await page.getByRole('button',{name:'Nhiều trang',exact:true}).click();await page.getByRole('button',{name:'Xuất PDF ra hình ảnh',exact:true}).click();
 await dialog.getByText('Phạm vi trang',{exact:true}).click();await dialog.getByRole('textbox',{name:'Phạm vi trang'}).fill('1-4');
 await dialog.getByRole('button',{name:'Xuất ảnh',exact:true}).click();await dialog.getByRole('alert').waitFor();assert.match(await dialog.getByRole('alert').innerText(),/1–3/);
 await dialog.getByRole('textbox',{name:'Phạm vi trang'}).fill('1-2');await dialog.getByRole('combobox',{name:'Định dạng ảnh'}).selectOption('jpeg');await dialog.getByRole('combobox',{name:'DPI'}).selectOption('150');
 pending=page.waitForEvent('download',{timeout:45000});await dialog.getByRole('button',{name:'Xuất ảnh',exact:true}).click();
 d=await pending;assert.equal(d.suggestedFilename(),'export-test_anh.zip');const zip=await JSZip.loadAsync(await fs.readFile(await d.path()));assert.deepEqual(Object.keys(zip.files),['export-test_trang_001.jpg','export-test_trang_002.jpg']);
 for(const k of Object.keys(zip.files)){const b=Buffer.from(await zip.file(k).async('uint8array'));assert.equal(b[13],1);assert.equal(b.readUInt16BE(14),150);}
 await dialog.getByRole('button',{name:'Đóng',exact:true}).click();
 await page.getByRole('button',{name:'Xuất PDF ra hình ảnh',exact:true}).click();
 await dialog.getByText('Tất cả (3 trang)',{exact:true}).click();await dialog.getByRole('combobox',{name:'DPI'}).selectOption('72');await dialog.getByRole('checkbox',{name:'Kèm đánh dấu trên PDF'}).uncheck();
 pending=page.waitForEvent('download',{timeout:45000});await dialog.getByRole('button',{name:'Xuất ảnh',exact:true}).click();d=await pending;
 const all=await JSZip.loadAsync(await fs.readFile(await d.path()));assert.deepEqual(Object.keys(all.files),['export-test_trang_001.png','export-test_trang_002.png','export-test_trang_003.png']);
 for(const [i,k] of Object.keys(all.files).entries()){const b=Buffer.from(await all.file(k).async('uint8array'));assert.equal(b.readUInt32BE(16),i<2?842:595);assert.equal(b.readUInt32BE(20),i<2?595:842);}
 await dialog.getByRole('button',{name:'Đóng',exact:true}).click();assert.deepEqual(errors,[]);
 console.log('PDF image export browser PASS: PNG 300 dpi actual size/density, JPEG range ZIP 150 dpi, all PNG 72 dpi authored rotation, invalid range, continuous mode');
}finally{await browser.close();}
