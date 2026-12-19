import assert from 'node:assert/strict';
import { writeFileSync } from 'node:fs';
import * as XLSX from 'xlsx';

assert.equal(XLSX.version, '0.20.3');
const workbook = XLSX.utils.book_new();
const tall = XLSX.utils.aoa_to_sheet([['Name', 'Value'], ['Fixture', 2]]);
tall.A1505 = { t:'s', v:'Dòng cuối 1505' };
tall.B1505 = { t:'n', v:42, f:'40+2' };
tall['!ref'] = 'A1:B1505';
tall['!cols'] = [{wch:25}, {wch:12}];
const wide = XLSX.utils.aoa_to_sheet([['Fixture']]);
wide.EA2 = { t:'s', v:'Cột 131' };
wide['!ref'] = 'A1:EA2';
wide['!cols'] = Array.from({length:131},(_,i)=>({wch:i===130?100:12}));
XLSX.utils.book_append_sheet(workbook,tall,'Tall');
XLSX.utils.book_append_sheet(workbook,wide,'Wide');
const bytes = XLSX.write(workbook,{bookType:'xlsx',type:'buffer'});
const parsed = XLSX.read(bytes,{type:'buffer',cellStyles:true});
assert.deepEqual(parsed.SheetNames,['Tall','Wide']);
assert.equal(parsed.Sheets.Tall.A1505.v,'Dòng cuối 1505');
assert.equal(parsed.Sheets.Tall.B1505.f,'40+2');
assert.equal(parsed.Sheets.Tall.B1505.v,42);
assert.equal(parsed.Sheets.Wide.EA2.v,'Cột 131');
assert.equal(parsed.Sheets.Wide['!cols'][130].wch,100);
if(process.argv[2])writeFileSync(process.argv[2],bytes);
console.log('PASS SheetJS 0.20.3: 1505 rows and EA, retained formula/cache, column width round trip (synthetic).');

