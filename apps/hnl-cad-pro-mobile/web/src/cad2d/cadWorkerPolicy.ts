// Retrying a failed large WASM parse on the UI thread can freeze the viewer
// and double memory pressure. Dispose the worker after a large result so its
// WASM heap is not retained for the rest of the viewing session.
const LARGE_CAD_BYTES = 8 * 1024 * 1024;
const LARGE_ENTITY_COUNT = 50000;
export function isLargeCadInput(byteLength:number):boolean {
  return byteLength >= LARGE_CAD_BYTES;
}
export function shouldReleaseCadWorker(byteLength:number,entityCount:number):boolean {
  return isLargeCadInput(byteLength) || entityCount>=LARGE_ENTITY_COUNT;
}
