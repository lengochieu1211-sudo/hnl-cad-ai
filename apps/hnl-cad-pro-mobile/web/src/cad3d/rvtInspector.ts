export interface RvtMetadata {
  fileName: string;
  fileSize: number;
  isValidOle2: boolean;
  revitVersion?: string;
  build?: string;
  format?: string;
  locale?: string;
  username?: string;
  centralPath?: string;
  worksharing?: string;
  rawLines: string[];
  thumbnailDataUrl?: string;
}

/**
 * Lightweight zero-dependency OLE2 / BasicFileInfo & embedded PNG preview extractor for Autodesk Revit (.rvt / .rfa).
 */
export function inspectRvtBytes(bytes: Uint8Array, fileName: string): RvtMetadata {
  const isValidOle2 =
    bytes.length >= 8 &&
    bytes[0] === 0xd0 &&
    bytes[1] === 0xcf &&
    bytes[2] === 0x11 &&
    bytes[3] === 0xe0 &&
    bytes[4] === 0xa1 &&
    bytes[5] === 0xb1 &&
    bytes[6] === 0x1a &&
    bytes[7] === 0xe1;

  const meta: RvtMetadata = {
    fileName,
    fileSize: bytes.length,
    isValidOle2,
    rawLines: [],
  };

  // Scan for UTF-16LE BasicFileInfo keys ("Revit Build:", "Format:", "Worksharing:", etc.)
  const scanLimit = Math.min(bytes.length, 4 * 1024 * 1024);
  const decoder = new TextDecoder('utf-16le', { fatal: false });
  // Look for ASCII/UTF-16LE signature "B\0u\0i\0l\0d\0" or "F\0o\0r\0m\0a\0t\0"
  const needle = [0x46, 0x00, 0x6f, 0x00, 0x72, 0x00, 0x6d, 0x00, 0x61, 0x00, 0x74, 0x00, 0x3a, 0x00]; // "Format:"
  let foundOffset = -1;
  for (let i = 0; i < scanLimit - needle.length; i++) {
    let ok = true;
    for (let j = 0; j < needle.length; j++) {
      if (bytes[i + j] !== needle[j]) {
        ok = false;
        break;
      }
    }
    if (ok) {
      foundOffset = Math.max(0, i - 1024);
      break;
    }
  }

  if (foundOffset >= 0) {
    const slice = bytes.subarray(foundOffset, Math.min(bytes.length, foundOffset + 8192));
    const decoded = decoder.decode(slice);
    const lines = decoded
      .split(/\r?\n/)
      .map((l) => l.replace(/[^\x20-\x7E\u00A0-\uFFFF]/g, '').trim())
      .filter((l) => l.includes(':') && l.length > 3 && l.length < 240);

    meta.rawLines = lines.slice(0, 20);
    for (const line of lines) {
      const idx = line.indexOf(':');
      const key = line.slice(0, idx).trim().toLowerCase();
      const val = line.slice(idx + 1).trim();
      if (!val) continue;
      if (key.includes('build')) meta.build = val;
      else if (key === 'format') meta.format = val;
      else if (key.includes('locale')) meta.locale = val;
      else if (key.includes('username')) meta.username = val;
      else if (key.includes('central')) meta.centralPath = val;
      else if (key.includes('worksharing')) meta.worksharing = val;
      else if (key.includes('product') || key.includes('revit')) meta.revitVersion = val;
    }
  }

  // Scan for embedded PNG preview image inside the .rvt container (RevitPreview4.0 stream)
  const pngLimit = Math.min(bytes.length, 8 * 1024 * 1024);
  const pngSig = [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a];
  const iendSig = [0x49, 0x45, 0x4e, 0x44, 0xae, 0x42, 0x60, 0x82];
  for (let i = 0; i < pngLimit - 32; i++) {
    let match = true;
    for (let j = 0; j < 8; j++) {
      if (bytes[i + j] !== pngSig[j]) {
        match = false;
        break;
      }
    }
    if (match) {
      // Find IEND
      for (let k = i + 8; k < Math.min(bytes.length - 8, i + 512 * 1024); k++) {
        let endOk = true;
        for (let j = 0; j < 8; j++) {
          if (bytes[k + j] !== iendSig[j]) {
            endOk = false;
            break;
          }
        }
        if (endOk) {
          const pngBytes = bytes.subarray(i, k + 8);
          let bin = '';
          for (let b = 0; b < pngBytes.length; b++) bin += String.fromCharCode(pngBytes[b]);
          meta.thumbnailDataUrl = `data:image/png;base64,${btoa(bin)}`;
          break;
        }
      }
      if (meta.thumbnailDataUrl) break;
    }
  }

  return meta;
}
