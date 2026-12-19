// Exact official AutoCAD Color Index (ACI 1..255) RGB palette
// Matches AutoCAD / ezdxf / LibreCAD 1-to-1 with smart dark/light background adaptation for ACI 7 & extreme contrast.

const ACI_256: readonly string[] = [
  '#000000', // 0 (ByBlock)
  '#FF0000', '#FFFF00', '#00FF00', '#00FFFF', '#0000FF', '#FF00FF', '#FFFFFF', '#808080', '#C0C0C0',
  '#FF0000', '#FF7F7F', '#CC0000', '#CC6666', '#990000', '#994C4C', '#7F0000', '#7F3F3F', '#4C0000', '#4C2626',
  '#FF3F00', '#FF9F7F', '#CC3300', '#CC7F66', '#992600', '#995F4C', '#7F1F00', '#7F4F3F', '#4C1300', '#4C2F26',
  '#FF7F00', '#FFBF7F', '#CC6600', '#CC9966', '#994C00', '#99724C', '#7F3F00', '#7F5F3F', '#4C2600', '#4C3926',
  '#FFBF00', '#FFDF7F', '#CC9900', '#CCB266', '#997200', '#99854C', '#7F5F00', '#7F6F3F', '#4C3900', '#4C4226',
  '#FFFF00', '#FFFF7F', '#CCCC00', '#CCCC66', '#999900', '#99994C', '#7F7F00', '#7F7F3F', '#4C4C00', '#4C4C26',
  '#BFFF00', '#DFFF7F', '#99CC00', '#B2CC66', '#729900', '#85994C', '#5F7F00', '#6F7F3F', '#394C00', '#424C26',
  '#7FFF00', '#BFFF7F', '#66CC00', '#99CC66', '#4C9900', '#72994C', '#3F7F00', '#5F7F3F', '#264C00', '#394C26',
  '#3FFF00', '#9FFF7F', '#33CC00', '#7FCC66', '#269900', '#5F994C', '#1F7F00', '#4F7F3F', '#134C00', '#2F4C26',
  '#00FF00', '#7FFF7F', '#00CC00', '#66CC66', '#009900', '#4C994C', '#007F00', '#3F7F3F', '#004C00', '#264C26',
  '#00FF3F', '#7FFF9F', '#00CC33', '#66CC7F', '#009926', '#4C995F', '#007F1F', '#3F7F4F', '#004C13', '#264C2F',
  '#00FF7F', '#7FFFBF', '#00CC66', '#66CC99', '#00994C', '#4C9972', '#007F3F', '#3F7F5F', '#004C26', '#264C39',
  '#00FFBF', '#7FFFDF', '#00CC99', '#66CCB2', '#009972', '#4C9985', '#007F5F', '#3F7F6F', '#004C39', '#264C42',
  '#00FFFF', '#7FFFFF', '#00CCCC', '#66CCCC', '#009999', '#4C9999', '#007F7F', '#3F7F7F', '#004C4C', '#264C4C',
  '#00BFFF', '#7FDFFF', '#0099CC', '#66B2CC', '#007299', '#4C8599', '#005F7F', '#3F6F7F', '#00394C', '#26424C',
  '#007FFF', '#7FBFFF', '#0066CC', '#6699CC', '#004C99', '#4C7299', '#003F7F', '#3F5F7F', '#00264C', '#26394C',
  '#003FFF', '#7F9FFF', '#0033CC', '#667FCC', '#002699', '#4C5F99', '#001F7F', '#3F4F7F', '#00134C', '#262F4C',
  '#0000FF', '#7F7FFF', '#0000CC', '#6666CC', '#000099', '#4C4C99', '#00007F', '#3F3F7F', '#00004C', '#26264C',
  '#3F00FF', '#9F7FFF', '#3300CC', '#7F66CC', '#260099', '#5F4C99', '#1F007F', '#4F3F7F', '#13004C', '#2F264C',
  '#7F00FF', '#BF7FFF', '#6600CC', '#9966CC', '#4C0099', '#724C99', '#3F007F', '#5F3F7F', '#26004C', '#39264C',
  '#BF00FF', '#DF7FFF', '#9900CC', '#B266CC', '#720099', '#854C99', '#5F007F', '#6F3F7F', '#39004C', '#42264C',
  '#FF00FF', '#FF7FFF', '#CC00CC', '#CC66CC', '#990099', '#994C99', '#7F007F', '#7F3F7F', '#4C004C', '#4C264C',
  '#FF00BF', '#FF7FDF', '#CC0099', '#CC66B2', '#990072', '#994C85', '#7F005F', '#7F3F6F', '#4C0039', '#4C2642',
  '#FF007F', '#FF7FBF', '#CC0066', '#CC6699', '#99004C', '#994C72', '#7F003F', '#7F3F5F', '#4C0026', '#4C2639',
  '#FF003F', '#FF7F9F', '#CC0033', '#CC667F', '#990026', '#994C5F', '#7F001F', '#7F3F4F', '#4C0013', '#4C262F',
  '#333333', '#5B5B5B', '#848484', '#ADADAD', '#D6D6D6', '#FFFFFF',
];

export function aciToHex(index: number | undefined, lightTheme: boolean): string {
  const idx = index === undefined || index === 256 || index === 0 ? 7 : Math.abs(index);
  if (idx === 7) {
    return lightTheme ? '#111827' : '#F1F5F9';
  }
  if (lightTheme) {
    if (idx === 2 || idx === 50 || idx === 51) return '#B45309'; // Yellow legible on white paper
    if (idx === 4 || idx === 130 || idx === 131) return '#0284C7';
    if (idx === 3 || idx === 90 || idx === 91) return '#15803D';
    if (idx === 255) return '#334155';
  } else {
    // Pure blue (#0000FF) on dark CAD background can look dim on mobile OLED; slightly lift luminance while keeping true blue
    if (idx === 5) return '#3B82F6';
    if (idx === 250) return '#64748B';
  }
  if (idx >= 1 && idx <= 255 && ACI_256[idx]) {
    return ACI_256[idx];
  }
  return lightTheme ? '#111827' : '#F1F5F9';
}

export function int24ToHex(colorInt?: number): string | undefined {
  if (colorInt === undefined || colorInt === null || !Number.isFinite(colorInt) || colorInt < 0) return undefined;
  const r = (colorInt >> 16) & 0xff;
  const g = (colorInt >> 8) & 0xff;
  const b = colorInt & 0xff;
  return `#${r.toString(16).padStart(2, '0')}${g.toString(16).padStart(2, '0')}${b.toString(16).padStart(2, '0')}`;
}

/**
 * Ensures explicit TrueColor (#000000 on dark bg or #FFFFFF on light bg) remains visible just like AutoCAD / DWG FastView.
 */
export function adaptHexForTheme(hex: string, lightTheme: boolean): string {
  const clean = hex.replace('#', '');
  if (clean.length !== 6) return hex;
  const r = parseInt(clean.slice(0, 2), 16);
  const g = parseInt(clean.slice(2, 4), 16);
  const b = parseInt(clean.slice(4, 6), 16);
  if (!lightTheme && r + g + b < 24) return '#E2E8F0';
  if (lightTheme && r + g + b > 745) return '#1E293B';
  return hex;
}

export const QUICK_PALETTE: { index: number; name: string; hex: string }[] = [
  { index: 7, name: 'Trắng/Đen', hex: '#F1F5F9' },
  { index: 1, name: 'Đỏ', hex: '#FF0000' },
  { index: 2, name: 'Vàng', hex: '#FFFF00' },
  { index: 3, name: 'Xanh lá', hex: '#00FF00' },
  { index: 4, name: 'Cyan', hex: '#00FFFF' },
  { index: 5, name: 'Xanh dương', hex: '#3B82F6' },
  { index: 6, name: 'Tím hồng', hex: '#FF00FF' },
  { index: 30, name: 'Cam', hex: '#FF7F00' },
  { index: 8, name: 'Xám đậm', hex: '#808080' },
  { index: 9, name: 'Xám nhạt', hex: '#C0C0C0' },
];
