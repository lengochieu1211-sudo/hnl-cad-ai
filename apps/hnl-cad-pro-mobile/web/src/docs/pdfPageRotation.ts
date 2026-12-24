// PDF.js viewport.rotation replaces, rather than adds to, the page's embedded
// /Rotate. Treat UI rotation as a user offset so authored orientation remains.
export function pdfPageRotation(intrinsic:number, userOffset:number):number {
  const normalize=(x:number)=>Number.isFinite(x)?((Math.round(x/90)*90%360)+360)%360:0;
  return (normalize(intrinsic)+normalize(userOffset))%360;
}
