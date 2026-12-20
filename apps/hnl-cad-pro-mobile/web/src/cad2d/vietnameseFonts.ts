// Complete Vietnamese CAD Font & Legacy Encoding Decoder
// Supports: Unicode/UTF-8, TCVN3 (ABC / .VnTime / .VnArial / vnsimli.shx), VNI-Windows (VNI-Times / VNI-Helve),
// AutoCAD escape sequences (%%c, %%d, %%p, \U+xxxx), and MTEXT inline font overrides ({\f.VnTime;...}).

export type FontEncodingMode = 'auto' | 'unicode' | 'tcvn3' | 'vni';

// Complete TCVN3 (ABC) -> Unicode mapping (byte 0x80..0xFF / Latin-1 codepoints)
const TCVN3_MAP: Record<number, string> = {
  0xa1: 'Ă',
  0xa2: 'Â',
  0xa3: 'Ê',
  0xa4: 'Ô',
  0xa5: 'Ơ',
  0xa6: 'Ư',
  0xa7: 'Đ',
  0xa8: 'ă',
  0xa9: 'â',
  0xaa: 'ê',
  0xab: 'ô',
  0xac: 'ơ',
  0xad: 'ư',
  0xae: 'đ',
  0xb5: 'à',
  0xb6: 'ả',
  0xb7: 'ã',
  0xb8: 'á',
  0xb9: 'ạ',
  0xbb: 'ằ',
  0xbc: 'ẳ',
  0xbd: 'ẵ',
  0xbe: 'ắ',
  0xc6: 'ặ',
  0xc7: 'ầ',
  0xc8: 'ẩ',
  0xc9: 'ẫ',
  0xca: 'ấ',
  0xcb: 'ậ',
  0xcc: 'è',
  0xce: 'ẻ',
  0xcf: 'ẽ',
  0xd0: 'é',
  0xd1: 'ẹ',
  0xd2: 'ề',
  0xd3: 'ể',
  0xd4: 'ễ',
  0xd5: 'ế',
  0xd6: 'ệ',
  0xd7: 'ì',
  0xd8: 'ỉ',
  0xdc: 'ĩ',
  0xdd: 'í',
  0xde: 'ị',
  0xdf: 'ò',
  0xe1: 'ỏ',
  0xe2: 'õ',
  0xe3: 'ó',
  0xe4: 'ọ',
  0xe5: 'ồ',
  0xe6: 'ổ',
  0xe7: 'ỗ',
  0xe8: 'ố',
  0xe9: 'ộ',
  0xea: 'ờ',
  0xeb: 'ở',
  0xec: 'ỡ',
  0xed: 'ớ',
  0xee: 'ợ',
  0xef: 'ù',
  0xf1: 'ủ',
  0xf2: 'ũ',
  0xf3: 'ú',
  0xf4: 'ụ',
  0xf5: 'ừ',
  0xf6: 'ử',
  0xf7: 'ữ',
  0xf8: 'ứ',
  0xf9: 'ự',
  0xfa: 'ỳ',
  0xfb: 'ỷ',
  0xfc: 'ỹ',
  0xfd: 'ý',
  0xfe: 'ỵ',
};

// Complete VNI-Windows -> Unicode mapping (ordered longest-first for 2-char sequences!)
const VNI_PAIRS: [string, string][] = [
  // Uppercase 2-char
  ['AÙ', 'Á'], ['AØ', 'À'], ['AÛ', 'Ả'], ['AÕ', 'Ã'], ['AÏ', 'Ạ'],
  ['AÊ', 'Ă'], ['AÉ', 'Ắ'], ['AÈ', 'Ằ'], ['AÚ', 'Ẳ'], ['AÜ', 'Ẵ'], ['AË', 'Ặ'],
  ['AÂ', 'Â'], ['AÁ', 'Ấ'], ['AÀ', 'Ầ'], ['AÅ', 'Ẩ'], ['AÃ', 'Ẫ'], ['AÄ', 'Ậ'],
  ['EÙ', 'É'], ['EØ', 'È'], ['EÛ', 'Ẻ'], ['EÕ', 'Ẽ'], ['EÏ', 'Ẹ'],
  ['EÂ', 'Ê'], ['EÁ', 'Ế'], ['EÀ', 'Ề'], ['EÅ', 'Ể'], ['EÃ', 'Ễ'], ['EÄ', 'Ệ'],
  ['OÙ', 'Ó'], ['OØ', 'Ò'], ['OÛ', 'Ỏ'], ['OÕ', 'Õ'], ['OÏ', 'Ọ'],
  ['OÂ', 'Ô'], ['OÁ', 'Ố'], ['OÀ', 'Ồ'], ['OÅ', 'Ổ'], ['OÃ', 'Ỗ'], ['OÄ', 'Ộ'],
  ['ÔÙ', 'Ớ'], ['ÔØ', 'Ờ'], ['ÔÛ', 'Ở'], ['ÔÕ', 'Ỡ'], ['ÔÏ', 'Ợ'],
  ['UÙ', 'Ú'], ['UØ', 'Ù'], ['UÛ', 'Ủ'], ['UÕ', 'Ũ'], ['UÏ', 'Ụ'],
  ['ÖÙ', 'Ứ'], ['ÖØ', 'Ừ'], ['ÖÛ', 'Ử'], ['ÖÕ', 'Ữ'], ['ÖÏ', 'Ự'],
  ['YÙ', 'Ý'], ['YØ', 'Ỳ'], ['YÛ', 'Ỷ'], ['YÕ', 'Ỹ'], ['YÏ', 'Ỵ'],
  // Lowercase 2-char
  ['aù', 'á'], ['aø', 'à'], ['aû', 'ả'], ['aõ', 'ã'], ['aï', 'ạ'],
  ['aê', 'ă'], ['aé', 'ắ'], ['aè', 'ằ'], ['aú', 'ẳ'], ['aü', 'ẵ'], ['aë', 'ặ'],
  ['aâ', 'â'], ['aá', 'ấ'], ['aà', 'ầ'], ['aå', 'ẩ'], ['aã', 'ẫ'], ['aä', 'ậ'],
  ['eù', 'é'], ['eø', 'è'], ['eû', 'ẻ'], ['eõ', 'ẽ'], ['eï', 'ẹ'],
  ['eâ', 'ê'], ['eá', 'ế'], ['eà', 'ề'], ['eå', 'ể'], ['eã', 'ễ'], ['eä', 'ệ'],
  ['où', 'ó'], ['oø', 'ò'], ['oû', 'ỏ'], ['oõ', 'õ'], ['oï', 'ọ'],
  ['oâ', 'ô'], ['oá', 'ố'], ['oà', 'ồ'], ['oå', 'ổ'], ['oã', 'ỗ'], ['oä', 'ộ'],
  ['ôù', 'ớ'], ['ôø', 'ờ'], ['ôû', 'ở'], ['ôõ', 'ỡ'], ['ôï', 'ợ'],
  ['uù', 'ú'], ['uø', 'ù'], ['uû', 'ủ'], ['uõ', 'ũ'], ['uï', 'ụ'],
  ['öù', 'ứ'], ['öø', 'ừ'], ['öû', 'ử'], ['öõ', 'ữ'], ['öï', 'ự'],
  ['yù', 'ý'], ['yø', 'ỳ'], ['yû', 'ỷ'], ['yõ', 'ỹ'], ['yï', 'ỵ'],
  // Single-char VNI
  ['Í', 'Í'], ['Ì', 'Ì'], ['Æ', 'Ỉ'], ['Ó', 'Ĩ'], ['Ò', 'Ị'],
  ['í', 'í'], ['ì', 'ì'], ['æ', 'ỉ'], ['ó', 'ĩ'], ['ò', 'ị'],
  ['Ñ', 'Đ'], ['ñ', 'đ'], ['Ô', 'Ơ'], ['ô', 'ơ'], ['Ö', 'Ư'], ['ö', 'ư'],
];

export function convertTcvn3ToUnicode(input: string, isAllCapsFont = false): string {
  let out = '';
  for (let i = 0; i < input.length; i++) {
    const code = input.charCodeAt(i);
    const mapped = TCVN3_MAP[code];
    if (mapped) {
      out += isAllCapsFont ? mapped.toUpperCase() : mapped;
    } else {
      out += isAllCapsFont ? input[i].toUpperCase() : input[i];
    }
  }
  return out;
}

export function convertVniToUnicode(input: string): string {
  let s = input;
  // Pass 1: 2-character VNI pairs
  for (let i = 0; i < VNI_PAIRS.length; i++) {
    const [from, to] = VNI_PAIRS[i];
    if (from.length === 2 && s.includes(from)) {
      s = s.split(from).join(to);
    }
  }
  // Pass 2: 1-character VNI replacements (skip already-converted Unicode chars by handling specific VNI chars)
  const singleMap: Record<string, string> = {
    'Ñ': 'Đ',
    'ñ': 'đ',
    'Ô': 'Ơ',
    'ô': 'ơ',
    'Ö': 'Ư',
    'ö': 'ư',
    'Æ': 'Ỉ',
    'æ': 'ỉ',
    'Î': 'Ị',
    'î': 'ị',
  };
  let out = '';
  for (let i = 0; i < s.length; i++) {
    out += singleMap[s[i]] || s[i];
  }
  return out;
}

export function detectEncodingFromFontName(fontOrStyle?: string): {
  encoding: 'tcvn3' | 'vni' | 'unicode' | null;
  allCaps: boolean;
  family: 'sans' | 'serif' | 'mono';
} {
  if (!fontOrStyle) return { encoding: null, allCaps: false, family: 'sans' };
  const f = fontOrStyle.toLowerCase().trim();

  const isSerif = f.includes('time') || f.includes('roman') || f.includes('serif') || f.includes('bodoni');
  const isMono = f.includes('mono') || f.includes('courier') || f.includes('txt.shx') || f.includes('simplex');
  const family: 'sans' | 'serif' | 'mono' = isSerif ? 'serif' : isMono ? 'mono' : 'sans';

  // TCVN3 / ABC fonts widely used in Vietnam AutoCAD
  if (
    f.startsWith('.vn') ||
    f.includes('tcvn') ||
    f.includes('vnsimli') ||
    f.includes('vnsimple') ||
    f.includes('vnromans') ||
    f.includes('vn_abc') ||
    f.includes('abc.shx') ||
    f.includes('vnarial') ||
    f.includes('vntime') ||
    f.includes('vnavant') ||
    f.includes('vnhelvet') ||
    f.includes('vncomp')
  ) {
    // .VnArialH, .VnTimeH, .VnAvantH are uppercase-only TCVN3 fonts!
    const allCaps = /h(\.ttf|\.shx)?$/i.test(f) && (f.startsWith('.vn') || f.includes('vn'));
    return { encoding: 'tcvn3', allCaps, family };
  }

  // VNI-Windows fonts
  if (
    f.startsWith('vni') ||
    f.includes('vni-') ||
    f.includes('vni_') ||
    f.includes('vnigoth') ||
    f.includes('vnitimes') ||
    f.includes('vnihelve')
  ) {
    return { encoding: 'vni', allCaps: false, family };
  }

  // Known Unicode fonts
  if (
    f.includes('arial') ||
    f.includes('tahoma') ||
    f.includes('times') ||
    f.includes('calibri') ||
    f.includes('segoe') ||
    f.includes('roboto') ||
    f.includes('noto') ||
    f.includes('unicode') ||
    f.includes('isocp') ||
    f.includes('utf')
  ) {
    return { encoding: 'unicode', allCaps: false, family };
  }

  return { encoding: null, allCaps: false, family };
}

function hasVietnameseUnicode(s: string): boolean {
  // Latin Extended Additional (Vietnamese stacked diacritics) + Ă ă Đ đ Ơ ơ Ư ư
  return /[\u1E00-\u1EFF\u0102\u0103\u0110\u0111\u01A0\u01A1\u01AF\u01B0]/.test(s);
}

function looksLikeVni(s: string): boolean {
  return /(?:[aAeEoOuUyY][ùøûõïÙØÛÕÏ]|[aA][êéèúüëâáàåãäÊÉÈÚÜËÂÁÀÅÃÄ]|[eEoO][âáàåãäÂÁÀÅÃÄ]|[ôöÔÖ][ùøûõïÙØÛÕÏ]|ñ[aAeEiIoOuUyYôö]|Ñ[A-ZÔÖ])/.test(
    s
  );
}

function looksLikeTcvn3(s: string): boolean {
  // TCVN3 heavily uses characters in 0xA8..0xAE, 0xB5..0xB9, 0xBB..0xFE paired with ASCII letters
  let tcvnHits = 0;
  let asciiLetters = 0;
  for (let i = 0; i < s.length; i++) {
    const c = s.charCodeAt(i);
    if ((c >= 65 && c <= 90) || (c >= 97 && c <= 122)) asciiLetters++;
    else if (TCVN3_MAP[c] !== undefined) tcvnHits++;
  }
  return tcvnHits > 0 && (asciiLetters > 0 || tcvnHits >= 2);
}

export function decodeCadText(
  raw: string,
  options?: {
    fontName?: string;
    styleName?: string;
    mode?: FontEncodingMode;
  }
): { text: string; fontFamily: 'sans' | 'serif' | 'mono'; bold: boolean; italic: boolean } {
  if (!raw) return { text: '', fontFamily: 'sans', bold: false, italic: false };

  // Extract inline MTEXT font name, bold, italic before stripping formatting codes
  let inlineFont: string | undefined;
  let bold = false;
  let italic = false;

  const fontMatch = raw.match(/\\[fF]([^;|]+)(?:\|b([01]))?(?:\|i([01]))?[^;]*;/);
  if (fontMatch) {
    inlineFont = fontMatch[1]?.trim();
    if (fontMatch[2] === '1') bold = true;
    if (fontMatch[3] === '1') italic = true;
  }

  // Strip AutoCAD MTEXT / control codes
  let s = raw
    .replace(/\\P/g, '\n')
    .replace(/\\~/g, ' ')
    .replace(/%%c/gi, 'Ø')
    .replace(/%%d/gi, '°')
    .replace(/%%p/gi, '±')
    .replace(/%%[uUoOkK]/g, '')
    .replace(/\\U\+([0-9A-Fa-f]{4})/g, (_, hex) => String.fromCharCode(parseInt(hex, 16)))
    .replace(/\\M\+1([0-9A-Fa-f]{4})/g, (_, hex) => String.fromCharCode(parseInt(hex, 16)));

  s = s.replace(/\\[fFHCTWQAqp][^;]*;/g, '');
  s = s.replace(/\\S([^;^#]*)[/#^]([^;]*);/g, '$1/$2');
  s = s.replace(/\\[LlOoKk]/g, '');
  s = s.replace(/[{}]/g, '');
  s = s.trim();

  const fontInfo = detectEncodingFromFontName(inlineFont || options?.fontName || options?.styleName);
  const mode = options?.mode || 'auto';

  if (mode === 'tcvn3') {
    return { text: convertTcvn3ToUnicode(s, fontInfo.allCaps), fontFamily: fontInfo.family, bold, italic };
  }
  if (mode === 'vni') {
    return { text: convertVniToUnicode(s), fontFamily: fontInfo.family, bold, italic };
  }
  if (mode === 'unicode') {
    return { text: s, fontFamily: fontInfo.family, bold, italic };
  }

  // Auto mode:
  // 1. If already valid Unicode Vietnamese, keep as-is!
  if (hasVietnameseUnicode(s)) {
    return { text: s, fontFamily: fontInfo.family, bold, italic };
  }
  // 2. If font/style explicitly indicates TCVN3 or VNI, decode accordingly!
  if (fontInfo.encoding === 'tcvn3') {
    return { text: convertTcvn3ToUnicode(s, fontInfo.allCaps), fontFamily: fontInfo.family, bold, italic };
  }
  if (fontInfo.encoding === 'vni') {
    return { text: convertVniToUnicode(s), fontFamily: fontInfo.family, bold, italic };
  }
  // Named Unicode styles must not enter legacy auto-detection.
  if (fontInfo.encoding === 'unicode') {
    return { text: s, fontFamily: fontInfo.family, bold, italic };
  }

  // 3. Heuristic detection for legacy drawings whose STYLE table says "STANDARD" or "simplex.shx"
  if (looksLikeVni(s)) {
    return { text: convertVniToUnicode(s), fontFamily: fontInfo.family, bold, italic };
  }
  if (looksLikeTcvn3(s)) {
    return { text: convertTcvn3ToUnicode(s, false), fontFamily: fontInfo.family, bold, italic };
  }

  return { text: s, fontFamily: fontInfo.family, bold, italic };
}

export function resolveCanvasFontFamily(family?: 'sans' | 'serif' | 'mono'): string {
  if (family === 'serif') {
    return '"CADSerif", "Noto Serif", Georgia, "Times New Roman", serif';
  }
  if (family === 'mono') {
    return '"CADSans", ui-monospace, SFMono-Regular, Menlo, Roboto, sans-serif';
  }
  return '"CADSans", "Noto Sans", Roboto, "Segoe UI", Arial, sans-serif';
}
