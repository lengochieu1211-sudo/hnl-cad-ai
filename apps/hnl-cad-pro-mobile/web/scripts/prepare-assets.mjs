import { copyFile, mkdir } from 'node:fs/promises';
const target = new URL('../public/wasm/', import.meta.url);
await mkdir(target, { recursive: true });
await copyFile(new URL('../node_modules/web-ifc/web-ifc.wasm', import.meta.url), new URL('web-ifc.wasm', target));

