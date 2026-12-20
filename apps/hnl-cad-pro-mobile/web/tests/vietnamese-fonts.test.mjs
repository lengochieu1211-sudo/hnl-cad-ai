import assert from 'node:assert/strict';
import { decodeCadText } from '../src/cad2d/vietnameseFonts.ts';

const cases = [
  ['Résumé 中文','Arial','auto','Résumé 中文'],
  ['½ façade 中文','Noto Sans','auto','½ façade 中文'],
  ['Tiếng Việt 中文','Arial','auto','Tiếng Việt 中文'],
  ['TiÕng ViÖt','.VnTime','auto','Tiếng Việt'],
  ['Tieáng Vieät','VNI-Times','auto','Tiếng Việt'],
  ['TiÕng ViÖt','simplex.shx','auto','Tiếng Việt'],
  ['TiÕng ViÖt','Arial','tcvn3','Tiếng Việt'],
  ['Tieáng Vieät','Arial','vni','Tiếng Việt'],
  ['TiÕng ViÖt','Arial','unicode','TiÕng ViÖt'],
];
for (const [raw, fontName, mode, expected] of cases) {
  assert.equal(decodeCadText(raw,{fontName, mode}).text, expected,`font=${fontName}, encoding=${mode}`);
}
console.log(`PASS ${cases.length}/${cases.length} Unicode, VNI and TCVN3 text decoding cases`);
