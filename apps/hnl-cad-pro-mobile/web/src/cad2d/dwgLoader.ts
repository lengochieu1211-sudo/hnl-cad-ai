import { sortDwgBlockEntities } from './dwgDrawOrder';
import { sourceModelView } from './sourceModelView';
import { withCompactOlePreview } from './compactOlePreview';
import { imageReferenceLabel } from './imageReference';
import { makePatternLine, MAX_PATTERN_DASHES, MAX_PATTERN_FAMILIES, selectHatchLoops, transformHatchPattern } from './hatchPattern';
import type { HatchPatternLine } from './types';
import { Dwg_File_Type, Dwg_Object_Type, LibreDwg } from '@mlightcad/libredwg-web';
import type { DwgDatabase, DwgEntity } from '@mlightcad/libredwg-web';
import { int24ToHex } from './aciColors';
import { evaluateBSpline } from './dxfParser';
import { CadDocument, CadEntity, CadLayer, createEntityId, Point2D, PolyVertex, UnitType } from './types';
import { decodeCadText } from './vietnameseFonts';
import { attributeBaseline } from './attributeAlignment';
import { isClosedFilledLeaderArrow, leaderArrowTriangle } from './leaderArrow';
import { readDwgLeaderDimOverride } from './leaderDimOverride';
import {
  applyMat2D as applyMat,
  applyXClipToEntities,
  buildXClipRegion,
  IDENTITY_MAT2D as IDENTITY,
  buildXClipMapsFromObjects,
  ltypePatternToScreenDash,
  Mat2D,
  mulMat2D as mulMat,
  SpatialFilterData,
} from './xclipUtils';

let libreDwgPromise: Promise<ReturnType<typeof LibreDwg.create> extends Promise<infer T> ? T : never> | null = null;

async function getLibreDwg() {
  if (!libreDwgPromise) {
    libreDwgPromise = LibreDwg.create();
  }
  return libreDwgPromise;
}

export async function prewarmLibreDwg(): Promise<void> {
  await getLibreDwg();
}

function makeInsertMat(
  tx: number,
  ty: number,
  rot: number,
  sx: number,
  sy: number,
  baseX: number,
  baseY: number
): Mat2D {
  const cos = Math.cos(rot);
  const sin = Math.sin(rot);
  const a = cos * sx;
  const b = sin * sx;
  const c = -sin * sy;
  const d = cos * sy;
  const e = tx - (a * baseX + c * baseY);
  const f = ty - (b * baseX + d * baseY);
  return [a, b, c, d, e, f];
}

function matDet(m: Mat2D): number {
  return m[0] * m[3] - m[1] * m[2];
}
function matScaleX(m: Mat2D): number {
  return Math.hypot(m[0], m[1]);
}
function matScaleY(m: Mat2D): number {
  return Math.hypot(m[2], m[3]);
}
function matRotation(m: Mat2D): number {
  return Math.atan2(m[1], m[0]);
}

function insunitsToUnit(code?: number): UnitType {
  switch (code) {
    case 1:
      return 'in';
    case 2:
      return 'ft';
    case 4:
      return 'mm';
    case 5:
      return 'cm';
    case 6:
      return 'm';
    default:
      return 'mm';
  }
}

function dwgLineWeightToPx(lw?: number): number | undefined {
  // AutoCAD lineweights are in 1/100 mm (e.g. 25 = 0.25mm, 50 = 0.50mm); negative = ByLayer/ByBlock/Default
  if (lw === undefined || lw <= 0 || lw > 211) return undefined;
  if (lw <= 18) return 1.0;
  if (lw <= 30) return 1.35;
  if (lw <= 50) return 1.85;
  if (lw <= 80) return 2.4;
  return 3.0;
}

function dwgAlphaToOpacity(alpha?: number, alphaType?: number): number | undefined {
  if (alpha === undefined || alpha === null || !Number.isFinite(alpha)) return undefined;
  // LibreDWG alpha_type: 3 = ByValue (0=transparent..255=opaque), 0/1 = ByLayer/ByBlock
  if (alphaType !== undefined && alphaType !== 3) return undefined;
  if (alpha <= 0 || alpha >= 255) return undefined;
  return Math.max(0.08, Math.min(1, alpha / 255));
}

function dwgLayerAlphaToOpacity(alpha?: number): number | undefined {
  if (alpha === undefined || alpha === null || !Number.isFinite(alpha)) return undefined;
  // Layer alpha in LibreDWG: 0 or 255 = default opaque; 1..254 = explicit transparency
  if (alpha <= 0 || alpha >= 255) return undefined;
  return Math.max(0.08, Math.min(1, alpha / 255));
}

interface ConvertContext {
  imageDefs?: ReadonlyMap<string, string>;
  linkedLeaderText?: ReadonlySet<string>;
  leaderStyles?: {
    dim: ReadonlyMap<string, { DIMASZ: number; DIMSCALE: number; DIMLDRBLK?: number; DIMTSZ: number }>;
    multi: ReadonlyMap<string, { arrowheadSize?: number; arrowheadId?: string; leaderLineType?: number }>;
    header: { DIMASZ?: number; DIMSCALE?: number; DIMLDRBLK?: string; DIMTSZ?: number };
  };
  layersMap: Map<string, CadLayer>;
  renderedAttribHandles: Set<string>;
  blockByHandle?: Map<string, { name: string; baseX: number; baseY: number; entities: DwgEntity[] }>;
  layerNameByHandle?: Map<string, string>;
  blockMap: Map<string, { baseX: number; baseY: number; entities: DwgEntity[] }>;
  styleFonts: Map<string, string>;
  styleNameByHandle?: ReadonlyMap<string, string>;
  mleaderEffectiveArrowSizes?: ReadonlyMap<string, number>;
  ltypeDashes: Map<string, number[]>;
  insertXClipMap: Map<string, SpatialFilterData>;
  dictXClipMap: Map<string, SpatialFilterData>;
  viewportsOut?: import('./types').CadViewport[];
  /** Test/reference path: bypass only the leaf LINE template cache. */
  disableLineBlockCache?: boolean;
}

type LineTemplate = Omit<import('./types').LineEntity,'id'|'x1'|'y1'|'x2'|'y2'>;
type LeafCache = { eligible: boolean; variants: Map<string, LineTemplate[]> };
// Cache is scoped to each parse context. Never persist across drawings or edits.
const leafCaches = new WeakMap<ConvertContext, WeakMap<DwgEntity[], LeafCache>>();

/** Reuse resolved styles for repeated pure-LINE leaf blocks, including nested
 * INSERTs. Coordinates and IDs are still independent; the editor receives the
 * same flattened geometry. Parent clips/selection/alpha remain in normal code. */
function emitCachedLineLeaf(
  children:DwgEntity[],ctx:ConvertContext,out:CadEntity[],depth:number,
  layer:string,color:number,mat:Mat2D,lineType:string|undefined,hex:string|undefined,
  ancestry:string[],tags:Set<string>
):boolean {
  if(ctx.disableLineBlockCache||children.length<4||children.length>10000)return false;
  let cache=leafCaches.get(ctx);
  if(!cache){cache=new WeakMap();leafCaches.set(ctx,cache);}
  let block=cache.get(children);
  if(!block){
    const eligible=children.every(raw=>{
      const e=raw as DwgEntity&{startPoint?:Point2D;endPoint?:Point2D};
      return e.type==='LINE'&&e.isVisible!==false&&!!e.startPoint&&!!e.endPoint&&
        [e.startPoint.x,e.startPoint.y,e.endPoint.x,e.endPoint.y].every(Number.isFinite);
    });
    block={eligible,variants:new Map()};cache.set(children,block);
  }
  if(!block.eligible)return false;
  const key=JSON.stringify([layer,color,lineType,hex,ancestry]);
  const templates=block.variants.get(key);
  if(templates){
    for(let i=0;i<children.length;i++){
      const e=children[i] as DwgEntity&{startPoint:Point2D;endPoint:Point2D};
      const p1=applyMat(mat,e.startPoint.x,e.startPoint.y);
      const p2=applyMat(mat,e.endPoint.x,e.endPoint.y);
      out.push({...templates[i],id:createEntityId(),x1:p1.x,y1:p1.y,x2:p2.x,y2:p2.y});
    }
    return true;
  }
  // The first occurrence is exactly the existing conversion path. Copy its
  // resolved fields before parent INSERT alpha/group stamping can mutate them.
  if(block.variants.size>=8)return false;
  const start=out.length;
  for(const child of children)convertDwgEntity(child,ctx,out,depth,layer,color,mat,lineType,hex,ancestry,tags);
  if(out.length-start===children.length){
    block.variants.set(key,out.slice(start).map(row=>{
      const {id,x1,y1,x2,y2,...style}=row as import('./types').LineEntity;
      return style;
    }));
  }
  return true;
}

function emitDwgLeaderArrow(
  points: readonly Point2D[], size: number, symbol: unknown, ctx: ConvertContext,
  out: CadEntity[], depth: number, mat: Mat2D, layer: string,
  colorIndex?: number, hexColor?: string, lineType?: string, ancestorInsertLayers?: string[],
): boolean {
  const triangle = leaderArrowTriangle(points, size);
  if (!triangle) return false;
  const ref = typeof symbol === 'number' ? symbol.toString(16).toUpperCase() : String(symbol ?? '').trim().toUpperCase();
  const saved = ref ? ctx.blockByHandle?.get(ref) ?? ctx.blockMap.get(ref) : undefined;
  const name = (saved && 'name' in saved ? String(saved.name) : ref).trim().toUpperCase();
  if (name === '_NONE' || name === 'NONE' || name === '.') return false;
  const tip = points[0], next = points[1];
  if (saved?.entities.length) {
    // Render the authored block, not a guessed triangle. This first pass
    // covers bounded primitive symbols, not recursive or editable blocks.
    const supported = new Set(['LINE','ARC','CIRCLE','ELLIPSE','LWPOLYLINE','POLYLINE_2D','POLYLINE2D','SOLID','TRACE','HATCH','SPLINE','POINT','3DFACE']);
    if (depth >= 8 || saved.entities.length > 256 || saved.entities.some(e=>!supported.has(e.type))) return false;
    const theta = Math.atan2(next.y-tip.y, next.x-tip.x)+Math.PI;
    const arrowMatrix = mulMat(mat,makeInsertMat(tip.x,tip.y,theta,size,size,saved.baseX,saved.baseY));
    const oldLength = out.length;
    for (const child of saved.entities) {
      convertDwgEntity(child,ctx,out,depth+1,layer,colorIndex,arrowMatrix,lineType,hexColor,ancestorInsertLayers);
    }
    for (let i=oldLength;i<out.length;i++) {
      const part=out[i];
      if (part.type==='SOLID') part.leaderArrowhead=true;
    }
    return out.length>oldLength;
  }
  if (name==='DOT' || name==='_DOT') {
    const radius = size/2;
    const round = Array.from({length:32},(_,i)=>{
      const angle=i*Math.PI/16;
      return applyMat(mat,tip.x+radius*Math.cos(angle),tip.y+radius*Math.sin(angle));
    });
    out.push({ id:createEntityId(),type:'SOLID',layer,colorIndex,hexColor,leaderArrowhead:true,points:round });
    return true;
  }
  if (!isClosedFilledLeaderArrow(name)) return false;
  out.push({ id:createEntityId(),type:'SOLID',layer,colorIndex,hexColor,leaderArrowhead:true,points:triangle.map(v=>applyMat(mat,v.x,v.y)) });
  return true;
}

export function convertDwgEntity(
  raw: DwgEntity,
  ctx: ConvertContext,
  out: CadEntity[],
  depth = 0,
  overrideLayer?: string,
  overrideColor?: number,
  mat: Mat2D = IDENTITY,
  overrideLineType?: string,
  overrideHexColor?: string,
  ancestorInsertLayers?: string[],
  suppliedAttribTags?: Set<string>
) {
  if (!raw || raw.isVisible === false) return;
  const layer = raw.layer === '0' && overrideLayer ? overrideLayer : raw.layer || '0';
  const isByBlockColor = raw.colorIndex === 0;
  const rawTrueHex = int24ToHex(raw.color);
  const colorIndex = isByBlockColor ? overrideColor : raw.colorIndex;
  const hexColor = rawTrueHex || (isByBlockColor ? overrideHexColor : undefined);
  const rawLt = raw.lineType;
  const lineType =
    rawLt && rawLt.toUpperCase() === 'BYBLOCK'
      ? overrideLineType
      : rawLt && rawLt.toUpperCase() !== 'BYLAYER'
        ? rawLt
        : undefined;
  const dashPattern = lineType ? ctx.ltypeDashes.get(lineType.toUpperCase()) : undefined;

  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  const e = raw as any;
  const lineWidth = dwgLineWeightToPx(e.lineweight);
  const alpha = dwgAlphaToOpacity(e.transparency, e.transparencyType);

  // LINE is the most frequent primitive in large DWGs, including repeated
  // INSERTs. Its coordinates are WCS and require no OCS, text, scale, rotation
  // or determinant calculation. Keep the exact same affine transform and
  // entity shape (including inherited style), while skipping that work.
  if (e.type === 'LINE') {
    if (!e.startPoint || !e.endPoint) return;
    const p1 = applyMat(mat, e.startPoint.x, e.startPoint.y);
    const p2 = applyMat(mat, e.endPoint.x, e.endPoint.y);
    const line: CadEntity = {
      id: createEntityId(), type: 'LINE', layer, colorIndex, hexColor, lineType,
      dashPattern, lineWidth, x1: p1.x, y1: p1.y, x2: p2.x, y2: p2.y,
    };
    if (alpha !== undefined) line.alpha = alpha;
    if (ancestorInsertLayers?.length) line.insertLayers = ancestorInsertLayers;
    out.push(line);
    return;
  }

  // AutoCAD OCS extrusion (0, 0, -1) flips local X axis (created by 2D MIRROR on arcs/circles/plines)
  const extDir = e.extrusionDirection || (e.text && typeof e.text === 'object' ? e.text.extrusionDirection : undefined);
  const ocsFlipX = !!(extDir && extDir.z < -0.5);
  const effectiveMat: Mat2D = ocsFlipX ? mulMat(mat, [-1, 0, 0, 1, 0, 0]) : mat;

  const tp = (x: number, y: number): Point2D => applyMat(effectiveMat, x, y);
  const sx = matScaleX(effectiveMat);
  const sy = matScaleY(effectiveMat);
  const avgScale = (sx + sy) / 2 || 1;
  const rot = matRotation(effectiveMat);
  const mirrored = matDet(effectiveMat) < 0;

  const pushDecodedText = (
    rawStr: string,
    x: number,
    y: number,
    height: number,
    rotation: number,
    align: 'left' | 'center' | 'right',
    styleName?: string,
    attrBaseline?: ReturnType<typeof attributeBaseline>,
    annotationLayout?: { attachment: number; width?: number; spacing?: number }
  ) => {
    if (!rawStr) return;
    const fontName = styleName ? ctx.styleFonts.get(styleName.toUpperCase()) : undefined;
    const decoded = decodeCadText(rawStr, { fontName, styleName, mode: 'auto' });
    if (!decoded.text) return;
    out.push({
      id: createEntityId(),
      type: 'TEXT',
      layer,
      colorIndex,
      hexColor,
      x,
      y,
      text: decoded.text,
      rawText: rawStr,
      fontName,
      styleName,
      fontFamily: decoded.fontFamily,
      bold: decoded.bold,
      italic: decoded.italic,
      height: Math.max(0.5, height),
      rotation,
      align,
      ...(attrBaseline ? { attrBaseline } : {}),
      annotationLayout,
    });
  };

  const __alphaStart = out.length;
  switch (e.type) {
    case 'RAY':
    case 'XLINE': {
      const base = e.firstPoint || e.basePoint || e.startPoint;
      const dir = e.unitDirection || e.direction || e.secondPoint;
      if (!base || !dir) return;
      const len = 50000;
      const dx = (dir.x || 0) * len;
      const dy = (dir.y || 0) * len;
      const p1 = e.type === 'XLINE' ? applyMat(mat, base.x - dx, base.y - dy) : applyMat(mat, base.x, base.y);
      const p2 = applyMat(mat, base.x + dx, base.y + dy);
      out.push({
        id: createEntityId(),
        type: 'LINE',
        layer,
        colorIndex,
        hexColor,
        lineType: lineType || 'DASHED',
        dashPattern,
        lineWidth,
        isConstructionLine: true,
        x1: p1.x,
        y1: p1.y,
        x2: p2.x,
        y2: p2.y,
      });
      break;
    }

    case 'LWPOLYLINE': {
      if (!Array.isArray(e.vertices) || e.vertices.length < 2) return;
      let maxSegW = Number(e.constantWidth) || 0;
      const pts: PolyVertex[] = e.vertices.map((v: { x: number; y: number; bulge?: number; startWidth?: number; endWidth?: number }) => {
        const p = tp(v.x, v.y);
        if (v.startWidth && v.startWidth > maxSegW) maxSegW = v.startWidth;
        if (v.endWidth && v.endWidth > maxSegW) maxSegW = v.endWidth;
        return { x: p.x, y: p.y, bulge: v.bulge ? (mirrored ? -v.bulge : v.bulge) : undefined };
      });
      out.push({
        id: createEntityId(),
        type: 'LWPOLYLINE',
        layer,
        colorIndex,
        hexColor,
        lineType,
        dashPattern,
        lineWidth,
        constantWidth: maxSegW > 0 ? maxSegW * avgScale : undefined,
        points: pts,
        closed: ((e.flag || 0) & 512) !== 0 || ((e.flag || 0) & 1) !== 0,
      });
      break;
    }

    case 'POLYLINE2D':
    case 'POLYLINE3D': {
      if (!Array.isArray(e.vertices) || e.vertices.length < 2) return;
      const flag = e.flag || 0;
      // Polyface Mesh (flag bit 64): vertices array holds point records followed by face index records
      if ((flag & 64) === 64) {
        const meshPts: Point2D[] = [];
        for (const v of e.vertices) {
          if (((v.flag || 0) & 64) === 64) {
            meshPts.push(applyMat(mat, v.x || 0, v.y || 0));
          } else if (v.polyfaceIndex0 !== undefined) {
            const idxs = [v.polyfaceIndex0, v.polyfaceIndex1, v.polyfaceIndex2, v.polyfaceIndex3]
              .map((idx: number) => Math.abs(idx || 0))
              .filter((idx: number) => idx >= 1 && idx <= meshPts.length);
            if (idxs.length >= 2) {
              out.push({
                id: createEntityId(),
                type: 'LWPOLYLINE',
                layer,
                colorIndex,
                hexColor,
                lineType,
                dashPattern,
                lineWidth,
                points: idxs.map((idx: number) => meshPts[idx - 1]),
                closed: idxs.length >= 3,
              });
            }
          }
        }
        break;
      }
      const is3d = e.type === 'POLYLINE3D';
      const w = Math.max(Number(e.startWidth) || 0, Number(e.endWidth) || 0);
      const pts: PolyVertex[] = e.vertices.map((v: { x: number; y: number; bulge?: number }) => {
        const p = is3d ? applyMat(mat, v.x, v.y) : tp(v.x, v.y);
        return { x: p.x, y: p.y, bulge: v.bulge ? (mirrored ? -v.bulge : v.bulge) : undefined };
      });
      out.push({
        id: createEntityId(),
        type: 'LWPOLYLINE',
        layer,
        colorIndex,
        hexColor,
        lineType,
        dashPattern,
        lineWidth,
        constantWidth: w > 0 ? w * avgScale : undefined,
        points: pts,
        closed: (flag & 1) === 1,
      });
      break;
    }

    case 'MESH': {
      const verts = e.vertices;
      const faces = e.faces;
      if (verts && verts.length >= 9 && faces && faces.length > 0) {
        const pts2d: Point2D[] = [];
        for (let k = 0; k + 2 < verts.length; k += 3) {
          pts2d.push(applyMat(mat, verts[k], verts[k + 1]));
        }
        let fIdx = 0;
        let emitted = 0;
        while (fIdx < faces.length && emitted < 4000) {
          const nVerts = faces[fIdx++];
          if (nVerts < 2 || fIdx + nVerts > faces.length) break;
          const poly: PolyVertex[] = [];
          for (let j = 0; j < nVerts; j++) {
            const vi = faces[fIdx++];
            if (vi >= 0 && vi < pts2d.length) poly.push(pts2d[vi]);
          }
          if (poly.length >= 2) {
            out.push({
              id: createEntityId(),
              type: 'LWPOLYLINE',
              layer,
              colorIndex,
              hexColor,
              lineType,
              dashPattern,
              lineWidth,
              points: poly,
              closed: poly.length >= 3,
            });
            emitted++;
          }
        }
      }
      break;
    }

    case 'MLINE': {
      const verts = Array.isArray(e.vertices) ? e.vertices : [];
      if (verts.length >= 2) {
        const pts: PolyVertex[] = verts.map((v: { x?: number; y?: number; vertex?: Point2D }) => {
          const vx = v.vertex ? v.vertex.x : v.x || 0;
          const vy = v.vertex ? v.vertex.y : v.y || 0;
          return applyMat(mat, vx, vy);
        });
        out.push({
          id: createEntityId(),
          type: 'LWPOLYLINE',
          layer,
          colorIndex,
          hexColor,
          lineType,
          dashPattern,
          lineWidth,
          points: pts,
          closed: ((e.flags || 0) & 2) === 2,
        });
      }
      break;
    }

    case 'CIRCLE': {
      if (!e.center || !e.radius) return;
      const c = tp(e.center.x, e.center.y);
      if (Math.abs(sx - sy) > 1e-3 * Math.max(sx, sy, 1)) {
        out.push({
          id: createEntityId(),
          type: 'ELLIPSE',
          layer,
          colorIndex,
          hexColor,
          lineType,
          dashPattern,
          lineWidth,
          cx: c.x,
          cy: c.y,
          rx: Math.abs(e.radius) * sx,
          ry: Math.abs(e.radius) * sy,
          rotation: rot,
          startAngle: 0,
          endAngle: Math.PI * 2,
        });
      } else {
        out.push({
          id: createEntityId(),
          type: 'CIRCLE',
          layer,
          colorIndex,
          hexColor,
          lineType,
          dashPattern,
          lineWidth,
          cx: c.x,
          cy: c.y,
          r: Math.abs(e.radius) * avgScale,
        });
      }
      break;
    }

    case 'ARC': {
      if (!e.center || !e.radius) return;
      const c = tp(e.center.x, e.center.y);
      const pStart = tp(
        e.center.x + Math.cos(e.startAngle || 0) * e.radius,
        e.center.y + Math.sin(e.startAngle || 0) * e.radius
      );
      const pEnd = tp(
        e.center.x + Math.cos(e.endAngle || 0) * e.radius,
        e.center.y + Math.sin(e.endAngle || 0) * e.radius
      );
      const sa = Math.atan2(pStart.y - c.y, pStart.x - c.x);
      const ea = Math.atan2(pEnd.y - c.y, pEnd.x - c.x);
      out.push({
        id: createEntityId(),
        type: 'ARC',
        layer,
        colorIndex,
        hexColor,
        lineType,
        dashPattern,
        lineWidth,
        cx: c.x,
        cy: c.y,
        r: Math.abs(e.radius) * avgScale,
        startAngle: mirrored ? ea : sa,
        endAngle: mirrored ? sa : ea,
      });
      break;
    }

    case 'ELLIPSE': {
      if (!e.center || !e.majorAxisEndPoint) return;
      const c = tp(e.center.x, e.center.y);
      const majTip = tp(e.center.x + e.majorAxisEndPoint.x, e.center.y + e.majorAxisEndPoint.y);
      const rx = Math.hypot(majTip.x - c.x, majTip.y - c.y);
      const ry = rx * (e.axisRatio || 1);
      const erot = Math.atan2(majTip.y - c.y, majTip.x - c.x);
      out.push({
        id: createEntityId(),
        type: 'ELLIPSE',
        layer,
        colorIndex,
        hexColor,
        lineType,
        dashPattern,
        lineWidth,
        cx: c.x,
        cy: c.y,
        rx,
        ry,
        rotation: erot,
        startAngle: e.startAngle ?? 0,
        endAngle: e.endAngle ?? Math.PI * 2,
      });
      break;
    }

    case 'SPLINE': {
      const ctrl = Array.isArray(e.controlPoints) ? e.controlPoints : [];
      const fit = Array.isArray(e.fitPoints) ? e.fitPoints : [];
      const rawPts: Point2D[] =
        ctrl.length >= 2
          ? evaluateBSpline(ctrl.map((p: Point2D) => ({ x: p.x, y: p.y })), e.degree || 3, 24)
          : fit.map((p: Point2D) => ({ x: p.x, y: p.y }));
      if (rawPts.length >= 2) {
        out.push({
          id: createEntityId(),
          type: 'SPLINE',
          layer,
          colorIndex,
          hexColor,
          lineType,
          points: rawPts.map((p) => tp(p.x, p.y)),
          closed: ((e.flag || 0) & 1) === 1,
        });
      }
      break;
    }

    case 'LEADER': {
      const verts = Array.isArray(e.vertices) ? e.vertices : [];
      if (verts.length >= 2) {
        out.push({
          id: createEntityId(),
          type: 'LWPOLYLINE',
          layer,
          colorIndex,
          hexColor,
          lineType,
          points: verts.map((v: Point2D) => tp(v.x, v.y)),
          closed: false,
        });
        if (e.isArrowheadEnabled === true || e.isArrowheadEnabled === 1) {
          const stamp = ctx.leaderStyles;
          const style = stamp?.dim.get(String(e.styleName || '').trim().toUpperCase());
          const own = readDwgLeaderDimOverride(e.xdata);
          const scale = own.scale ?? style?.DIMSCALE ?? stamp?.header.DIMSCALE;
          const size = (own.size ?? style?.DIMASZ ?? stamp?.header.DIMASZ ?? 2.5) * (scale && scale > 0 ? scale : 1);
          // The style converter already resolves DIMLDRBLK to an absolute handle;
          // the raw header can hold an unresolved pointer, not a block handle.
          const symbol = own.ref ?? (style ? style.DIMLDRBLK : stamp?.header.DIMLDRBLK);
          if (!((own.tick ?? style?.DIMTSZ ?? stamp?.header.DIMTSZ ?? 0) > 0)) {
            emitDwgLeaderArrow(verts,size,symbol,ctx,out,depth,effectiveMat,layer,colorIndex,hexColor,lineType,ancestorInsertLayers);
          }
        }
      }
      break;
    }

    case 'TABLE': {
      // Render AutoCAD TABLE borders & Vietnamese cell texts
      if (e.startPoint && Array.isArray(e.rowHeightArr) && Array.isArray(e.columnWidthArr)) {
        const totalW = e.columnWidthArr.reduce((a: number, b: number) => a + (b || 0), 0);
        const totalH = e.rowHeightArr.reduce((a: number, b: number) => a + (b || 0), 0);
        const ox = e.startPoint.x || 0;
        const oy = e.startPoint.y || 0;
        let cy = oy;
        for (let r = 0; r <= e.rowHeightArr.length; r++) {
          const p1 = tp(ox, cy);
          const p2 = tp(ox + totalW, cy);
          out.push({ id: createEntityId(), type: 'LINE', layer, colorIndex, hexColor, x1: p1.x, y1: p1.y, x2: p2.x, y2: p2.y });
          if (r < e.rowHeightArr.length) cy -= e.rowHeightArr[r] || 0;
        }
        let cx = ox;
        for (let c = 0; c <= e.columnWidthArr.length; c++) {
          const p1 = tp(cx, oy);
          const p2 = tp(cx, oy - totalH);
          out.push({ id: createEntityId(), type: 'LINE', layer, colorIndex, hexColor, x1: p1.x, y1: p1.y, x2: p2.x, y2: p2.y });
          if (c < e.columnWidthArr.length) cx += e.columnWidthArr[c] || 0;
        }
        if (Array.isArray(e.cells)) {
          const cols = e.columnWidthArr.length || 1;
          let rowY = oy;
          for (let r = 0; r < e.rowHeightArr.length; r++) {
            const rh = e.rowHeightArr[r] || 10;
            let colX = ox;
            for (let c = 0; c < cols; c++) {
              const cw = e.columnWidthArr[c] || 20;
              const cell = e.cells[r * cols + c];
              if (cell?.text) {
                const p = tp(colX + cw * 0.5, rowY - rh * 0.65);
                pushDecodedText(String(cell.text), p.x, p.y, Math.min(rh * 0.45, (cell.textHeight || rh * 0.4) * avgScale), rot, 'center');
              }
              colX += cw;
            }
            rowY -= rh;
          }
        }
      }
      break;
    }

    case 'HATCH': {
      const paths = Array.isArray(e.boundaryPaths) ? e.boundaryPaths : [];
      const isSolid = e.solidFill === 1 || (e.patternName || '').toUpperCase() === 'SOLID';
      const hatchLoops: Point2D[][] = [];
      const hatchFlags: number[] = [];

      // LibreDWG exposes the stored HATCH angles, measured in the edge's
      // traversal direction, not ordinary CCW OCS angles for clockwise edges.
      // Normalize both start and sweep before sampling. Merely selecting a
      // negative sweep with unreflected angles makes near-straight CW edges
      // with huge radii wrap almost a full circle, corrupting drawing extents.
      const hatchArc = (edge: { startAngle?: number; endAngle?: number; isCCW?: boolean | number; isCounterClockwise?: boolean | number }) => {
        const turn = Math.PI * 2;
        const sign = (edge.isCCW ?? edge.isCounterClockwise ?? true) ? 1 : -1;
        const start = edge.startAngle ?? 0;
        const end = edge.endAngle ?? turn;
        if (!Number.isFinite(start) || !Number.isFinite(end)) return undefined;
        const delta = (end - start) % turn;
        return { start: sign * start, sweep: sign * (delta > 0 ? delta : delta + turn) };
      };

      for (const path of paths) {
        if (Array.isArray(path.vertices)) {
          const loopPts: Point2D[] = [];
          const verts = path.vertices;
          if (path.isClosed === false || path.isClosed === 0 ||
            (path.numberOfVertices !== undefined && path.numberOfVertices !== verts.length) ||
            verts.length < 2 || verts.some((v: Point2D & { bulge?: number }) =>
              !Number.isFinite(v.x) || !Number.isFinite(v.y) ||
              (v.bulge !== undefined && !Number.isFinite(v.bulge)))) return;
          for (let vi = 0; vi < verts.length; vi++) {
            const p = verts[vi], pn = verts[(vi + 1) % verts.length];
            loopPts.push(tp(p.x, p.y));
            const b = p.bulge || 0;
            if (Math.abs(b) < 1e-8) continue;
            const dx = pn.x - p.x, dy = pn.y - p.y;
            if (Math.hypot(dx, dy) < 1e-9) continue;
            // Sample in local CAD coordinates before any nonuniform INSERT scaling.
            const sweep = 4 * Math.atan(b), offset = (1 / b - b) / 4;
            const cx = p.x + dx / 2 - dy * offset, cy = p.y + dy / 2 + dx * offset;
            const radius = Math.hypot(p.x - cx, p.y - cy);
            if (!Number.isFinite(radius)) return;
            const start = Math.atan2(p.y - cy, p.x - cx);
            const steps = Math.max(4, Math.ceil(Math.abs(sweep) / (Math.PI / 24)));
            for (let k = 1; k < steps; k++) {
              const t = start + sweep * k / steps;
              loopPts.push(tp(cx + Math.cos(t) * radius, cy + Math.sin(t) * radius));
            }
          }
          // Reject a bad inner loop as well as a bad exterior; don't fill over a hole.
          if (new Set(loopPts.map(p => p.x + ',' + p.y)).size < 3 ||
            loopPts.some(p => !Number.isFinite(p.x) || !Number.isFinite(p.y))) return;
          hatchLoops.push(loopPts);
          hatchFlags.push(path.boundaryPathTypeFlag);
        } else if (Array.isArray(path.edges) && path.edges.length > 0) {
          const edgeLoop: Point2D[] = [];
          for (const edge of path.edges) {
            if (edge.start && edge.end) {
              const a = tp(edge.start.x, edge.start.y);
              const b = tp(edge.end.x, edge.end.y);
              if (edgeLoop.length === 0) edgeLoop.push(a);
              edgeLoop.push(b);
            } else if (edge.center && edge.radius) {
              const arc = hatchArc(edge);
              if (!arc || !Number.isFinite(edge.radius) || edge.radius <= 0) return;
              const {start:sa,sweep} = arc;
              const steps = Math.max(1, Math.min(48, Math.ceil(Math.abs(sweep) / (Math.PI / 24))));
              for (let s = 0; s <= steps; s++) {
                const ang = sa + (sweep * s) / steps;
                const pt = tp(edge.center.x + Math.cos(ang) * edge.radius, edge.center.y + Math.sin(ang) * edge.radius);
                if (s > 0 || edgeLoop.length === 0) edgeLoop.push(pt);
              }
            } else if (edge.center && (edge.endPointOfMajorAxis || edge.end)) {
              const major = edge.endPointOfMajorAxis || edge.end;
              const mx = major.x;
              const my = major.y;
              const ratio = edge.lengthOfMinorAxis || 1;
              const arc = hatchArc(edge);
              if (!arc || !Number.isFinite(mx) || !Number.isFinite(my) || !Number.isFinite(ratio) || ratio <= 0) return;
              const {start:sa,sweep} = arc;
              const steps = Math.max(1, Math.ceil(Math.abs(sweep) / (Math.PI / 24)));
              for (let s = 0; s <= steps; s++) {
                const t = sa + (sweep * s) / steps;
                const lx = edge.center.x + mx * Math.cos(t) - my * ratio * Math.sin(t);
                const ly = edge.center.y + my * Math.cos(t) + mx * ratio * Math.sin(t);
                edgeLoop.push(tp(lx, ly));
              }
            } else if (Array.isArray(edge.controlPoints) && edge.controlPoints.length >= 2) {
              const sampled = evaluateBSpline(
                edge.controlPoints.map((p: Point2D) => ({ x: p.x, y: p.y })),
                edge.degree || 3,
                16
              );
              for (const sp of sampled) edgeLoop.push(tp(sp.x, sp.y));
            }
          }
          if (edgeLoop.length >= 3) {
            hatchLoops.push(edgeLoop);
            hatchFlags.push(path.boundaryPathTypeFlag);
          } else if (edgeLoop.length === 2) {
            out.push({
              id: createEntityId(),
              type: 'LINE',
              layer,
              colorIndex,
              hexColor,
              lineType,
              dashPattern,
              x1: edgeLoop[0].x,
              y1: edgeLoop[0].y,
              x2: edgeLoop[1].x,
              y2: edgeLoop[1].y,
            });
          }
        }
      }

      if (hatchLoops.length > 0) {
        const lines: HatchPatternLine[] = [];
        const rawLines = e.definitionLines;
        if (!isSolid && Array.isArray(rawLines) && rawLines.length <= MAX_PATTERN_FAMILIES) {
          for (const d of rawLines) {
            if (!Array.isArray(d?.dashLengths) || d.dashLengths.length > MAX_PATTERN_DASHES) break;
            const line = makePatternLine(d.angle, d.base, d.offset, d.dashLengths);
            if (!line) break;
            lines.push(line);
          }
          if (lines.length !== rawLines.length) lines.length = 0;
        }
        out.push({
          id: createEntityId(),
          type: 'HATCH',
          layer,
          colorIndex,
          hexColor,
          loops: selectHatchLoops(hatchLoops, hatchFlags, e.hatchStyle),
          solid: isSolid,
          patternName: e.patternName || (isSolid ? 'SOLID' : undefined),
          patternLines: transformHatchPattern(lines, tp, (x, y) => ({
            x: effectiveMat[0] * x + effectiveMat[2] * y,
            y: effectiveMat[1] * x + effectiveMat[3] * y,
          })),
          opacity: isSolid ? 0.45 : 0.16,
        });
      }
      break;
    }

    case 'TEXT':
    case 'ATTRIB':
    case 'ATTDEF': {
      const flags = e.flags || 0;
      if ((e.type === 'ATTRIB' || e.type === 'ATTDEF') && (flags & 1) === 1) return; // Invisible attribute
      if (e.type === 'ATTRIB' && e.handle) {
        ctx.renderedAttribHandles.add(String(e.handle).toUpperCase());
      }
      if (e.type === 'ATTDEF') {
        const isConstant = (flags & 2) !== 0;
        if (!isConstant) {
          // If parent INSERT already supplied an ATTRIB for this tag (or any attribs when tag missing), skip template ATTDEF
          const tagKey = String(e.tag || '').trim().toUpperCase();
          if (depth === 0) return; // Model-space loose non-constant ATTDEF is just a block-editor template
          if (suppliedAttribTags && suppliedAttribTags.size > 0 && (!tagKey || suppliedAttribTags.has(tagKey))) {
            return;
          }
        }
      }
      // LibreDWG nests ATTRIB/ATTDEF text props in `e.text` object (convertTextBase) and multiline text in `e.mtext`
      const tb = e.text && typeof e.text === 'object' ? e.text : e;
      const mtextStr = e.mtext && typeof e.mtext.text === 'string' ? e.mtext.text : '';
      const baseStr = typeof tb.text === 'string' ? tb.text : '';
      const rawTxt = baseStr.trim() ? baseStr : mtextStr.trim() ? mtextStr : (e.type === 'ATTDEF' && typeof e.tag === 'string' ? e.tag : '');
      if (!rawTxt) return;
      const halign = tb.halign || 0;
      const valign = tb.valign || 0;
      const useAlign = halign > 0 || valign > 0;
      const valid = (q: { x?: number; y?: number } | undefined) =>
        !!q && Number.isFinite(q.x) && Number.isFinite(q.y) && (Math.abs(q.x || 0) > 1e-6 || Math.abs(q.y || 0) > 1e-6);
      const singleAttr = e.type !== 'TEXT' && !e.mtextFlag && !mtextStr;
      const attrBaseline = singleAttr ? attributeBaseline(halign, valign) : undefined;
      const validAlignment = singleAttr && halign !== 3 && halign !== 5
        ? (q: { x?: number; y?: number } | undefined) => !!q && Number.isFinite(q.x) && Number.isFinite(q.y)
        : valid;
      const mtextPt = e.mtextFlag && e.mtext?.insertionPoint && valid(e.mtext.insertionPoint) ? e.mtext.insertionPoint : undefined;
      const pt =
        mtextPt ||
        (useAlign && validAlignment(tb.endPoint)
          ? tb.endPoint
          : useAlign && validAlignment(e.alignmentPoint)
            ? e.alignmentPoint
            : valid(tb.startPoint)
              ? tb.startPoint
              : valid(tb.endPoint)
                ? tb.endPoint
                : tb.startPoint || e.mtext?.insertionPoint || e.alignmentPoint);
      if (!pt || !Number.isFinite(pt.x) || !Number.isFinite(pt.y)) return;
      const p = tp(pt.x, pt.y);
      const align = halign === 1 || halign === 4 ? 'center' : halign === 2 ? 'right' : 'left';
      const th = (tb.textHeight || e.mtext?.textHeight || 2.5) * avgScale;
      pushDecodedText(rawTxt, p.x, p.y, th, (tb.rotation || e.mtext?.rotation || 0) + rot, align, tb.styleName, attrBaseline);
      break;
    }

    case 'ARCALIGNEDTEXT': {
      const rawTxt = e.text || '';
      if (!rawTxt || !e.center) return;
      const midA = ((e.startAngle || 0) + (e.endAngle || 0)) / 2;
      const r = e.radius || 0;
      const p = tp(e.center.x + Math.cos(midA) * r, e.center.y + Math.sin(midA) * r);
      pushDecodedText(rawTxt, p.x, p.y, (e.textSize || 2.5) * avgScale, midA - Math.PI / 2 + rot, 'center', e.textStyleName);
      break;
    }

    case 'TOLERANCE': {
      const rawTxt = e.text || '';
      if (!rawTxt || !e.insertionPoint) return;
      const p = tp(e.insertionPoint.x, e.insertionPoint.y);
      const ang = e.xAxisDirection ? Math.atan2(e.xAxisDirection.y || 0, e.xAxisDirection.x || 1) : 0;
      pushDecodedText(rawTxt.replace(/%%v/gi, ' | '), p.x, p.y, 2.5 * avgScale, ang + rot, 'left', e.styleName);
      break;
    }

    case 'MTEXT': {
      const rawTxt = e.text || '';
      if (!rawTxt || !e.insertionPoint) return;
      const p = applyMat(mat, e.insertionPoint.x, e.insertionPoint.y);
      let mrot = e.rotation || 0;
      if (!mrot && e.direction && (e.direction.x || e.direction.y)) {
        mrot = Math.atan2(e.direction.y, e.direction.x);
      }
      const ap = e.attachmentPoint || 1;
      const align = ap === 2 || ap === 5 || ap === 8 ? 'center' : ap === 3 || ap === 6 || ap === 9 ? 'right' : 'left';
      const leaderLayout = ctx.linkedLeaderText?.has(String(e.handle || '').toUpperCase())
        ? { attachment: ap, width: (e.rectWidth ?? e.rectangleWidth ?? e.referenceWidth ?? 0) * avgScale, spacing: e.lineSpacingFactor }
        : undefined;
      pushDecodedText(rawTxt, p.x, p.y, (e.textHeight || 2.5) * avgScale, mrot + matRotation(mat), align, e.styleName, undefined, leaderLayout);
      break;
    }

    case 'SOLID':
    case 'TRACE':
    case '3DFACE': {
      const pts: Point2D[] = [];
      const toW = e.type === '3DFACE' ? (x: number, y: number) => applyMat(mat, x, y) : tp;
      if (e.corner1) pts.push(toW(e.corner1.x, e.corner1.y));
      if (e.corner2) pts.push(toW(e.corner2.x, e.corner2.y));
      if (e.corner4) pts.push(toW(e.corner4.x, e.corner4.y));
      if (e.corner3) pts.push(toW(e.corner3.x, e.corner3.y));
      if (pts.length >= 3) {
        out.push({
          id: createEntityId(),
          type: 'SOLID',
          layer,
          colorIndex,
          hexColor,
          points: pts,
        });
      }
      break;
    }

    case 'IMAGE': {
      if (e.position && e.uPixel && e.vPixel && e.imageSize) {
        const w = e.imageSize.x || 0;
        const h = e.imageSize.y || 0;
        if (w > 0 && h > 0) {
          const p0 = applyMat(mat, e.position.x, e.position.y);
          const p1 = applyMat(mat, e.position.x + e.uPixel.x * w, e.position.y + e.uPixel.y * w);
          const p2 = applyMat(mat, e.position.x + e.uPixel.x * w + e.vPixel.x * h, e.position.y + e.uPixel.y * w + e.vPixel.y * h);
          const p3 = applyMat(mat, e.position.x + e.vPixel.x * h, e.position.y + e.vPixel.y * h);
          const definitionHandle = String(e.imageDefHandle || '').trim().toUpperCase() || undefined;
          out.push({
            id: createEntityId(),
            type: 'LWPOLYLINE',
            layer,
            colorIndex,
            hexColor,
            lineType: lineType || 'DASHED',
            points: [p0, p1, p2, p3],
            closed: true,
            imageRef: { definitionHandle, fileName: definitionHandle ? ctx.imageDefs?.get(definitionHandle) : undefined },
          });
        }
      }
      break;
    }

    case 'WIPEOUT': {
      const rawBoundary: Point2D[] = Array.isArray(e.clippingBoundaryPath)
        ? e.clippingBoundaryPath
        : Array.isArray(e.boundaryPoints)
          ? e.boundaryPoints
          : [];
      let worldPts: Point2D[] = [];
      if (e.position && e.uPixel && e.vPixel && rawBoundary.length >= 2) {
        const bVerts =
          rawBoundary.length === 2
            ? [
                { x: rawBoundary[0].x, y: rawBoundary[0].y },
                { x: rawBoundary[1].x, y: rawBoundary[0].y },
                { x: rawBoundary[1].x, y: rawBoundary[1].y },
                { x: rawBoundary[0].x, y: rawBoundary[1].y },
              ]
            : rawBoundary;
        const iw = e.imageSize?.x || 1;
        const ih = e.imageSize?.y || 1;
        let maxAbs = 0;
        for (const v of bVerts) {
          maxAbs = Math.max(maxAbs, Math.abs(v.x || 0), Math.abs(v.y || 0));
        }
        // AutoCAD canonical WIPEOUT vertices are in [-0.5, 0.5] when normalized, or [0..iw] in pixel coordinates
        const isNormalized = maxAbs <= 1.01;
        for (const v of bVerts) {
          const ux = isNormalized ? (v.x + 0.5) * iw : v.x + 0.5;
          const vy = isNormalized ? (0.5 - v.y) * ih : ih - 0.5 - v.y;
          const wx = e.position.x + ux * e.uPixel.x + vy * e.vPixel.x;
          const wy = e.position.y + ux * e.uPixel.y + vy * e.vPixel.y;
          worldPts.push(applyMat(mat, wx, wy));
        }
      } else if (rawBoundary.length >= 3) {
        worldPts = rawBoundary.map((v: Point2D) => tp(v.x, v.y));
      }
      if (worldPts.length >= 3) {
        out.push({
          id: createEntityId(),
          type: 'WIPEOUT',
          layer,
          colorIndex,
          hexColor,
          points: worldPts,
        });
      }
      break;
    }

    case 'POINT': {
      if (!e.position) return;
      const p = applyMat(mat, e.position.x, e.position.y);
      out.push({ id: createEntityId(), type: 'POINT', layer, colorIndex, hexColor, x: p.x, y: p.y });
      break;
    }

    case 'MULTILEADER': {
      const mlStart = out.length;
      const mlStyle = ctx.leaderStyles?.multi.get(String(e.leaderStyleId || '').trim().toUpperCase());
      const underContext = ctx.mleaderEffectiveArrowSizes?.get(String(e.handle || '').trim().toUpperCase());
      const arrowSize = underContext ?? e.arrowheadSize ?? mlStyle?.arrowheadSize ?? 0;
      const arrowOverrides = Array.isArray(e.arrowheadOverrides) ? new Map<number,string>(e.arrowheadOverrides.map(
        (r: {index:number;handle:string}) => [r.index,r.handle]
      )) : undefined;
      const sections = Array.isArray(e.leaderSections)
        ? e.leaderSections
        : Array.isArray(e.contextData?.leaders)
          ? e.contextData.leaders
          : [];
      for (const sec of sections) {
        const lastPt = e.landingEnabled !== false && sec.lastLeaderLinePointSet !== false ? sec.lastLeaderLinePoint : undefined;
        if (Array.isArray(sec.leaderLines)) {
          for (const ln of sec.leaderLines) {
            const verts = Array.isArray(ln.vertices) ? ln.vertices : [];
            const pts: PolyVertex[] = verts.map((v: Point2D) => applyMat(mat, v.x || 0, v.y || 0));
            if (lastPt && pts.length > 0) {
              pts.push(applyMat(mat, lastPt.x || 0, lastPt.y || 0));
            }
            if (pts.length >= 2) {
              out.push({
                id: createEntityId(),
                type: 'LWPOLYLINE',
                layer,
                colorIndex,
                hexColor,
                lineType,
                dashPattern,
                lineWidth,
                points: pts,
                closed: false,
              });
              const override = arrowOverrides?.get(ln.leaderLineIndex);
              const hasFlags = Number.isInteger(e.propertyOverrideFlag);
              const ownArrowSymbol = hasFlags && (e.propertyOverrideFlag & (1 << 8)) !== 0;
              const ref = override ?? (ownArrowSymbol ? e.arrowheadId ?? '0' :
                (hasFlags || isClosedFilledLeaderArrow(e.arrowheadId)) && mlStyle?.arrowheadId !== undefined
                  ? mlStyle.arrowheadId : e.arrowheadId ?? mlStyle?.arrowheadId);
              if ((e.leaderLineType ?? mlStyle?.leaderLineType) !== 0
                  && !(ln.leaderLineIndex === undefined && arrowOverrides?.size)) {
                const arrowPoints = verts.length === 1 && lastPt ? [verts[0],lastPt] : verts;
                emitDwgLeaderArrow(arrowPoints,arrowSize,ref,ctx,out,depth,mat,layer,colorIndex,hexColor,lineType,ancestorInsertLayers);
              }
            }
          }
        }
        if (lastPt && e.doglegEnabled !== false && sec.doglegVectorSet !== false && sec.doglegVector && sec.doglegLength) {
          const pA = applyMat(mat, lastPt.x || 0, lastPt.y || 0);
          const pB = applyMat(
            mat,
            (lastPt.x || 0) + (sec.doglegVector.x || 0) * sec.doglegLength,
            (lastPt.y || 0) + (sec.doglegVector.y || 0) * sec.doglegLength
          );
          out.push({
            id: createEntityId(),
            type: 'LINE',
            layer,
            colorIndex,
            hexColor,
            lineType,
            dashPattern,
            lineWidth,
            x1: pA.x,
            y1: pA.y,
            x2: pB.x,
            y2: pB.y,
          });
        }
      }
      const mlText = (e.hasMText && e.textContent) || e.contextData?.textLabel || e.text;
      if (mlText) {
        const points = [e.textAnchor, e.contextData?.textLocation, e.contextData?.mtext?.insert];
        const anchor = points.find(p => Number.isFinite(p?.x) && Number.isFinite(p?.y));
        const d = e.textDirection || e.contextData?.textDirection;
        const angle = Number.isFinite(d?.x) && Number.isFinite(d?.y) && Math.hypot(d.x, d.y) > 1e-8
          ? Math.atan2(d.y, d.x) : (e.textRotation ?? e.contextData?.textRotation ?? 0);
        const attachment = e.textAttachment ?? e.contextData?.textAttachment ?? 1;
        const storedScale = Number(e.contentScale ?? e.contextData?.contentScale);
        const contextScale = Number.isFinite(storedScale) && storedScale > 0 ? storedScale : 1;
        const textBoxWidth = (e.textWidth ?? e.contextData?.textWidth ?? 0) * contextScale * avgScale;
        const align = [2, 5, 8].includes(attachment) ? 'center' : [3, 6, 9].includes(attachment) ? 'right' : 'left';
        if (anchor) {
          const p = applyMat(mat, anchor.x || 0, anchor.y || 0);
          pushDecodedText(
            String(mlText),
            p.x,
            p.y,
            (e.textHeight || e.contextData?.textHeight || 2.5) * avgScale,
            angle + rot,
            align,
            ctx.styleNameByHandle?.get(String(e.textStyleId || '').trim().toUpperCase()) ?? e.textStyleName,
            undefined, { attachment, width: Number.isFinite(textBoxWidth) && textBoxWidth > 0 ? textBoxWidth : 0,
              spacing: e.textLineSpacingFactor ?? e.contextData?.textLineSpacingFactor }
          );
        }
      } else if (e.hasBlock && e.blockContent) {
        const blkId = String(e.blockContent.blockContentId || e.blockContentId || '').toUpperCase();
        const blkRec = blkId ? ctx.blockByHandle?.get(blkId) : undefined;
        const pos = e.blockContent.position || e.contentBasePosition;
        if (blkRec && pos && depth < 12) {
          const bScale = e.blockContent.scale || { x: 1, y: 1 };
          const localMat = makeInsertMat(
            pos.x || 0,
            pos.y || 0,
            e.blockContent.rotation || 0,
            bScale.x || 1,
            bScale.y || 1,
            blkRec.baseX,
            blkRec.baseY
          );
          const nextMat = mulMat(effectiveMat, localMat);
          const childInsertLayers = ancestorInsertLayers ? [...ancestorInsertLayers, layer] : [layer];
          for (const child of blkRec.entities) {
            convertDwgEntity(child, ctx, out, depth + 1, layer, colorIndex, nextMat, lineType, hexColor, childInsertLayers);
          }
        }
        if (Array.isArray(e.blockAttributes) && pos) {
          const p = applyMat(mat, pos.x || 0, pos.y || 0);
          e.blockAttributes.forEach((ba: { text?: string }, idx: number) => {
            if (ba?.text) {
              pushDecodedText(String(ba.text), p.x, p.y - idx * (e.textHeight || 2.5) * 1.4, (e.textHeight || 2.5) * avgScale, 0, 'center');
            }
          });
        }
      }
      if (depth === 0 && out.length > mlStart) {
        const gid = createEntityId();
        for (let k = mlStart; k < out.length; k++) {
          out[k].blockGroupId = gid;
          out[k].blockName = 'MULTILEADER';
        }
      }
      break;
    }

    case 'DIMENSION': {
      const dimBlk = e.name ? ctx.blockMap.get(e.name) || ctx.blockMap.get(e.name.toUpperCase()) : undefined;
      if (dimBlk && dimBlk.entities.length > 0 && depth < 12) {
        const dimStart = out.length;
        const dimInsertLayers = ancestorInsertLayers ? [...ancestorInsertLayers, layer] : [layer];
        const dimLayerObj = ctx.layersMap.get(layer);
        const effDimColor =
          colorIndex !== undefined && colorIndex !== 256 && colorIndex !== 0
            ? colorIndex
            : dimLayerObj?.colorIndex ?? 7;
        const effDimHex = hexColor || (colorIndex === undefined || colorIndex === 256 ? dimLayerObj?.hexColor : undefined);
        for (const child of dimBlk.entities) {
          convertDwgEntity(child, ctx, out, depth + 1, layer, effDimColor, mat, lineType, effDimHex, dimInsertLayers);
        }
        // Group all expanded *D dimension lines/arrows/text into ONE unified DIMENSION object!
        if (depth === 0 && out.length > dimStart) {
          const gid = createEntityId();
          const rawOverride = e.text && e.text !== '<>' ? String(e.text) : undefined;
          const decodedText = rawOverride ? decodeCadText(rawOverride, { mode: 'auto' }).text : undefined;
          const dimMeta = {
            value: (e.measurement ?? 0) * avgScale,
            text: decodedText,
            dimType: 'DIMENSION',
          };
          for (let k = dimStart; k < out.length; k++) {
            out[k].blockGroupId = gid;
            out[k].blockName = 'DIMENSION';
            out[k].dimGroupMeta = dimMeta;
          }
        }
        return;
      }
      if (e.subDefinitionPoint1 && e.subDefinitionPoint2) {
        const p1 = applyMat(mat, e.subDefinitionPoint1.x, e.subDefinitionPoint1.y);
        const p2 = applyMat(mat, e.subDefinitionPoint2.x, e.subDefinitionPoint2.y);
        const tpPos = e.textPoint
          ? applyMat(mat, e.textPoint.x, e.textPoint.y)
          : { x: (p1.x + p2.x) / 2, y: (p1.y + p2.y) / 2 };
        const rawOverride = e.text && e.text !== '<>' ? String(e.text) : undefined;
        const override = rawOverride ? decodeCadText(rawOverride, { mode: 'auto' }).text : undefined;
        out.push({
          id: createEntityId(),
          type: 'DIMENSION',
          layer,
          colorIndex: colorIndex ?? 2,
          hexColor,
          dimType: 'aligned',
          orientation: 'aligned',
          p1,
          p2,
          textPos: tpPos,
          value: (e.measurement ?? Math.hypot(p2.x - p1.x, p2.y - p1.y)) * avgScale,
          overrideText: override,
          rawOverrideText: rawOverride,
        });
      }
      break;
    }

    case 'VIEWPORT': {
      // Viewport ID 1 is the paper-space overall canvas; ID >= 2 are model-space viewports on layouts
      const vpId = e.viewportId ?? 0;
      const status = e.status ?? 1;
      const offFlag = ((e.statusBitFlags || 0) & 131072) !== 0;
      if (vpId >= 2 && status > 0 && !offFlag && e.viewportCenter && e.width > 0 && e.height > 0 && e.viewHeight > 0) {
        const c = applyMat(mat, e.viewportCenter.x, e.viewportCenter.y);
        const vcx = (e.targetPoint?.x || 0) + (e.displayCenter?.x || 0);
        const vcy = (e.targetPoint?.y || 0) + (e.displayCenter?.y || 0);
        const vpFrozen: string[] = [];
        if (Array.isArray(e.frozenLayerIds) && ctx.layerNameByHandle) {
          for (const lid of e.frozenLayerIds) {
            const lname = ctx.layerNameByHandle.get(String(lid).toUpperCase());
            if (lname) vpFrozen.push(lname);
          }
        }
        ctx.viewportsOut?.push({
          id: createEntityId(),
          centerX: c.x,
          centerY: c.y,
          width: Math.abs(e.width) * sx,
          height: Math.abs(e.height) * sy,
          viewCenterX: vcx,
          viewCenterY: vcy,
          viewHeight: Math.abs(e.viewHeight),
          twistAngle: e.viewTwistAngle || 0,
          layer,
          frozenLayers: vpFrozen.length > 0 ? vpFrozen : undefined,
        });
      }
      break;
    }

    case 'ACAD_TABLE': {
      const tblBlkName = e.blockName || e.name;
      if (tblBlkName && depth < 16) {
        const tblBlk = ctx.blockMap.get(tblBlkName) || ctx.blockMap.get(tblBlkName.toUpperCase());
        if (tblBlk && tblBlk.entities.length > 0) {
          const startIdx = out.length;
          const localMat = makeInsertMat(e.insertionPoint?.x || 0, e.insertionPoint?.y || 0, 0, 1, 1, tblBlk.baseX, tblBlk.baseY);
          const nextMat = mulMat(effectiveMat, localMat);
          const childInsertLayers = ancestorInsertLayers ? [...ancestorInsertLayers, layer] : [layer];
          for (const child of tblBlk.entities) {
            convertDwgEntity(child, ctx, out, depth + 1, layer, colorIndex, nextMat, lineType, hexColor, childInsertLayers);
          }
          if (depth === 0 && out.length > startIdx) {
            const gid = createEntityId();
            for (let k = startIdx; k < out.length; k++) {
              out[k].blockGroupId = gid;
              out[k].blockName = tblBlkName;
            }
          }
        }
      }
      break;
    }

    case 'INSERT': {
      if (depth >= 16 || !e.name || !e.insertionPoint) return;
      const rawName = String(e.name);
      const blk =
        ctx.blockMap.get(rawName) ||
        ctx.blockMap.get(rawName.toUpperCase()) ||
        ctx.blockMap.get(rawName.trim()) ||
        ctx.blockMap.get(rawName.trim().toUpperCase());
      const startOutIdx = out.length;

      // Resolve effective INSERT color so ByBlock (colorIndex=0) children inherit INSERT's color OR INSERT's layer color!
      const insLayerObj = ctx.layersMap.get(layer);
      const effectiveInsertColor =
        colorIndex !== undefined && colorIndex !== 256 && colorIndex !== 0
          ? colorIndex
          : insLayerObj?.colorIndex ?? 7;
      const effectiveInsertHex =
        hexColor || (colorIndex === undefined || colorIndex === 256 ? insLayerObj?.hexColor : undefined);

      // Accumulate ancestor INSERT layers so Freeze / VP-Freeze / Off on any INSERT layer hides the whole Block & ATTs!
      const childInsertLayers =
        ancestorInsertLayers && ancestorInsertLayers.length > 0
          ? ancestorInsertLayers.includes(layer)
            ? ancestorInsertLayers
            : [...ancestorInsertLayers, layer]
          : [layer];

      // Collect ATTRIB tags supplied by this INSERT so non-overridden ATTDEFs can fall back cleanly
      const suppliedTags = new Set<string>();
      if (Array.isArray(e.attribs) && e.attribs.length > 0) {
        for (const attr of e.attribs) {
          const t = String(attr?.tag || '').trim().toUpperCase();
          if (t) suppliedTags.add(t);
        }
      }

      // Resolve any XCLIP (SPATIAL_FILTER) attached to this INSERT via extension dictionary or handle
      const xdictKey = e.ownerDictionaryHardId ? String(e.ownerDictionaryHardId).toUpperCase() : '';
      const handleKey = e.handle ? String(e.handle).toUpperCase() : '';
      const xclipFilter =
        (xdictKey && ctx.dictXClipMap.get(xdictKey)) ||
        (handleKey && ctx.insertXClipMap.get(handleKey)) ||
        undefined;

      if (blk) {
        const cols = Math.max(1, Math.min(e.columnCount || 1, 50));
        const rows = Math.max(1, Math.min(e.rowCount || 1, 50));
        const colSp = e.columnSpacing || 0;
        const rowSp = e.rowSpacing || 0;
        const baseRot = e.rotation || 0;
        const cosR = Math.cos(baseRot);
        const sinR = Math.sin(baseRot);

        for (let r = 0; r < rows; r++) {
          for (let c = 0; c < cols; c++) {
            const dx = c * colSp;
            const dy = r * rowSp;
            const tx = (e.insertionPoint.x || 0) + dx * cosR - dy * sinR;
            const ty = (e.insertionPoint.y || 0) + dx * sinR + dy * cosR;
            const localMat = makeInsertMat(tx, ty, baseRot, e.xScale || 1, e.yScale || 1, blk.baseX, blk.baseY);
            const nextMat = mulMat(effectiveMat, localMat);
            const clipReg = xclipFilter ? buildXClipRegion(xclipFilter, localMat, effectiveMat) : null;

            if (clipReg) {
              const blockOut: CadEntity[] = [];
              for (const child of blk.entities) {
                convertDwgEntity(
                  child,
                  ctx,
                  blockOut,
                  depth + 1,
                  layer,
                  effectiveInsertColor,
                  nextMat,
                  lineType,
                  effectiveInsertHex,
                  childInsertLayers,
                  suppliedTags
                );
              }
              const clipped = applyXClipToEntities(blockOut, clipReg);
              for (const ce of clipped) out.push(ce);
            } else if (!emitCachedLineLeaf(blk.entities,ctx,out,depth+1,layer,effectiveInsertColor,nextMat,lineType,effectiveInsertHex,childInsertLayers,suppliedTags)) {
              for (const child of blk.entities) {
                convertDwgEntity(
                  child,
                  ctx,
                  out,
                  depth + 1,
                  layer,
                  effectiveInsertColor,
                  nextMat,
                  lineType,
                  effectiveInsertHex,
                  childInsertLayers,
                  suppliedTags
                );
              }
            }
          }
        }
      }
      if (Array.isArray(e.attribs) && e.attribs.length > 0) {
        for (const attr of e.attribs) {
          convertDwgEntity(
            attr,
            ctx,
            out,
            depth + 1,
            layer,
            effectiveInsertColor,
            mat,
            lineType,
            effectiveInsertHex,
            childInsertLayers
          );
        }
      }
      // Stamp top-level INSERT + its ATTRIBs with shared blockGroupId so tapping selects the entire Block!
      if (depth === 0 && out.length > startOutIdx) {
        const gid = createEntityId();
        const bName = String(e.name);
        for (let k = startOutIdx; k < out.length; k++) {
          out[k].blockGroupId = gid;
          out[k].blockName = bName;
        }
      }
      break;
    }
  }
  for (let k = __alphaStart; k < out.length; k++) {
    if (alpha !== undefined && out[k].alpha === undefined) out[k].alpha = alpha;
    if (ancestorInsertLayers && ancestorInsertLayers.length > 0 && !out[k].insertLayers) {
      out[k].insertLayers = ancestorInsertLayers;
    }
  }
}

function buildDwgXClipMaps(db: DwgDatabase) {
  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  return buildXClipMapsFromObjects((db.objects || {}) as any);
}

export async function parseDwgBytes(
  bytes: Uint8Array,
  fileName: string,
  isDxf = false,
  onProgress?: (percent: number, label: string) => void
): Promise<CadDocument> {
  onProgress?.(16, 'Đang mở bản vẽ...');
  const libredwg = await getLibreDwg();
  onProgress?.(32, 'Đang đọc dữ liệu...');
  // The normal worker input already owns an exact-length ArrayBuffer. LibreDWG
  // copies it into its private WASM filesystem; don't allocate a second JS copy.
  const ab = bytes.buffer instanceof ArrayBuffer && bytes.byteOffset === 0 && bytes.byteLength === bytes.buffer.byteLength
    ? bytes.buffer
    : Uint8Array.from(bytes).buffer;
  const dwgPtr = libredwg.dwg_read_data(ab, isDxf ? Dwg_File_Type.DXF : Dwg_File_Type.DWG);
  if (!dwgPtr) {
    throw new Error('Không thể giải mã tệp DWG này (định dạng không hợp lệ hoặc tệp bị lỗi).');
  }

  onProgress?.(54, 'Đang dựng hình...');
  let db: DwgDatabase;
  const linkedLeaderText = new Set<string>();
  const blockDrawOrder = new Map<string, Map<string, string>>();
  const validDrawHandle = (value: string | undefined) => {
    const h = value?.trim().toUpperCase();
    return h && /^[0-9A-F]{1,16}$/.test(h) ? h.replace(/^0+(?=[0-9A-F])/, '') : undefined;
  };
  const mleaderEffectiveArrowSizes = new Map<string, number>();
  try {
    db = withCompactOlePreview(libredwg,()=>libredwg.convert(dwgPtr));
    // LibreDWG JSON preserves block ownership order but not ACAD_SORTENTS.
    // Resolve authored sort keys while native objects are still available.
    const blocksWithMasks = new Set((db.tables?.BLOCK_RECORD?.entries ?? [])
      .filter(b => !b.name?.startsWith('*Model_Space') && !b.name?.startsWith('*Paper_Space') &&
        (b.entities ?? []).some(e=>e.type==='WIPEOUT'))
      .map(b => validDrawHandle(b.handle)));
    if (blocksWithMasks.size) {
      try {
        for (const table of libredwg.dwg_getall_object_by_type(dwgPtr,Dwg_Object_Type.DWG_TYPE_SORTENTSTABLE)) {
          const owner = validDrawHandle(libredwg.dwg_ref_get_id(libredwg.dwg_dynapi_entity_data<number>(table,'block_owner')));
          if (!owner || !blocksWithMasks.has(owner) || blockDrawOrder.has(owner)) continue;
          const count = libredwg.dwg_dynapi_entity_data<number>(table,'num_ents');
          if (!Number.isSafeInteger(count) || count <= 0 || count > 100000) continue;
          const ePtr=libredwg.dwg_dynapi_entity_data<number>(table,'ents');
          const sPtr=libredwg.dwg_dynapi_entity_data<number>(table,'sort_ents');
          if (!ePtr || !sPtr) continue;
          const ents=libredwg.dwg_ptr_to_object_ref_ptr_array(ePtr,count);
          const sort=libredwg.dwg_ptr_to_object_ref_ptr_array(sPtr,count);
          if (ents.length!==count || sort.length!==count) continue;
          const keys=new Map<string,string>();
          for(let i=0;i<count;i++){
            const e=validDrawHandle(libredwg.dwg_ref_get_id(ents[i]));
            const k=validDrawHandle(libredwg.dwg_ref_get_id(sort[i]));
            if(e && k)keys.set(e,k);
          }
          if(keys.size===count)blockDrawOrder.set(owner,keys);
        }
      } catch { /* Keep JSON ownership order for unavailable native tables. */ }
    }
    // The pinned converter does not carry LEADER group 340 into its JSON.
    // Read only verified LEADER objects while the WASM drawing is still alive.
    const seen = new Set<string>();
    const collectLeaderText = (raw: DwgEntity[]) => {
      for (const row of raw) {
        if (row.type !== 'LEADER' && row.type !== 'MULTILEADER') continue;
        const leader = row as DwgEntity & { leaderCreationFlag?: number; associatedAnnotation?: string };
        if (row.type === 'LEADER' && leader.leaderCreationFlag !== 0) continue;
        const handle = String(leader.handle || '').trim().toUpperCase();
        if (!/^[0-9A-F]{1,16}$/.test(handle) || seen.has(handle)) continue;
        seen.add(handle);
        try {
          const obj = libredwg.dwg_resolve_handle_silent(dwgPtr, BigInt(`0x${handle}`));
          if (!obj) continue;
          const fixedType = libredwg.dwg_object_get_fixedtype(obj);
          const foundType = row.type === 'LEADER' ? Dwg_Object_Type.DWG_TYPE_LEADER : Dwg_Object_Type.DWG_TYPE_MULTILEADER;
          if (fixedType !== foundType) continue;
          const leaderTio = libredwg.dwg_object_to_entity_tio(obj);
          if (!leaderTio) continue;
          if (row.type === 'MULTILEADER') {
            // Match the pinned LibreDWG converter's context lookup; its JSON
            // conflates entity-level and effective context arrow sizes.
            const offset = libredwg.dwg_dynapi_entity_field_offset(leaderTio, 'ctx');
            if (Number.isSafeInteger(offset) && offset > 0) {
              const size = libredwg.dwg_dynapi_subclass_data<number>(leaderTio+offset,'MLEADER_AnnotContext','arrow_size');
              if (typeof size === 'number' && Number.isFinite(size) && size >= 0) mleaderEffectiveArrowSizes.set(handle, size);
            }
            continue;
          }
          const annotationRef = libredwg.dwg_dynapi_entity_data<number>(leaderTio, 'associated_annotation');
          if (!annotationRef) continue;
          const target = libredwg.dwg_ref_get_id(annotationRef);
          if (target) linkedLeaderText.add(target.trim().toUpperCase());
        } catch {
          // An inaccessible association must never keep the rest of a drawing from opening.
        }
      }
    };
    for (const b of db.tables?.BLOCK_RECORD?.entries ?? []) collectLeaderText(b.entities ?? []);
    collectLeaderText(db.entities);
  } finally {
    libredwg.dwg_free(dwgPtr);
  }
  onProgress?.(74, 'Đang dựng hình...');

  // Parse LTYPE table dash arrays so custom / ISO / Vietnamese linetypes render accurately
  const ltypeDashes = new Map<string, number[]>();
  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  const ltypeEntries = (db.tables as any)?.LTYPE?.entries;
  if (Array.isArray(ltypeEntries)) {
    for (const lt of ltypeEntries) {
      if (!lt?.name) continue;
      const rawPat: number[] = Array.isArray(lt.pattern)
        ? lt.pattern.map((p: { element?: number } | number) => (typeof p === 'number' ? p : Number(p?.element) || 0))
        : [];
      const screenDash = ltypePatternToScreenDash(rawPat);
      if (screenDash) ltypeDashes.set(String(lt.name).toUpperCase(), screenDash);
    }
  }

  const layersMap = new Map<string, CadLayer>();
  const layerNameByHandle = new Map<string, string>();
  layersMap.set('0', { name: '0', colorIndex: 7, visible: true, off: false, frozen: false, locked: false });

  if (db.tables?.LAYER?.entries) {
    for (const l of db.tables.LAYER.entries) {
      if (!l?.name) continue;
      const ltName = l.lineType || 'CONTINUOUS';
      // eslint-disable-next-line @typescript-eslint/no-explicit-any
      const lAny = l as any;
      const lwVal = lAny.lineweight ?? lAny.lineWeight;
      const lHandle = lAny.handle ? String(lAny.handle).toUpperCase() : undefined;
      if (lHandle) layerNameByHandle.set(lHandle, l.name);
      const isOff = !!l.off;
      const isFrozen = !!l.frozen;
      const rawAci = typeof l.colorIndex === 'number' ? Math.abs(l.colorIndex) : 0;
      const hasExplicitAci = rawAci >= 1 && rawAci <= 255;
      // LibreDWG convertLayer always initializes l.color = 16777215 (#FFFFFF) even for ACI layers!
      // Only treat l.color as a TrueColor override when colorIndex is 256/0 (TrueColor method 194) and not dummy white.
      const layerHex =
        !hasExplicitAci && typeof l.color === 'number' && l.color >= 0 && l.color !== 16777215
          ? int24ToHex(l.color)
          : undefined;
      layersMap.set(l.name, {
        name: l.name,
        handle: lHandle,
        colorIndex: hasExplicitAci ? rawAci : 7,
        hexColor: layerHex,
        visible: !isOff && !isFrozen,
        off: isOff,
        frozen: isFrozen,
        locked: !!l.locked,
        lineType: ltName,
        dashPattern: ltypeDashes.get(ltName.toUpperCase()),
        lineWidth: dwgLineWeightToPx(lwVal),
        alpha: dwgLayerAlphaToOpacity(lAny.transparency),
      });
    }
  }

  const styleFonts = new Map<string, string>();
  const styleNameByHandle = new Map<string, string>();
  if (db.tables?.STYLE?.entries) {
    for (const st of db.tables.STYLE.entries) {
      if (!st?.name) continue;
      // eslint-disable-next-line @typescript-eslint/no-explicit-any
      const stAny = st as any;
      const font = stAny.font || stAny.fontFile || stAny.bigFont || '';
      if (font) styleFonts.set(st.name.toUpperCase(), String(font));
      if (st.handle) styleNameByHandle.set(String(st.handle).trim().toUpperCase(), st.name);
    }
  }

  const blockMap = new Map<string, { baseX: number; baseY: number; entities: DwgEntity[]; handle?: string }>();
  const blockByHandle = new Map<string, { name: string; baseX: number; baseY: number; entities: DwgEntity[] }>();
  if (db.tables?.BLOCK_RECORD?.entries) {
    for (const b of db.tables.BLOCK_RECORD.entries) {
      if (!b?.name) continue;
      // eslint-disable-next-line @typescript-eslint/no-explicit-any
      const handle = String((b as any).handle || '');
      const rec = {
        name: b.name,
        baseX: b.basePoint?.x || 0,
        baseY: b.basePoint?.y || 0,
        entities: sortDwgBlockEntities(b.entities || [],blockDrawOrder.get(validDrawHandle(handle) ?? '')),
        handle,
      };
      const existing = blockMap.get(b.name);
      if (!existing || (existing.entities.length === 0 && rec.entities.length > 0)) {
        blockMap.set(b.name, rec);
        blockMap.set(b.name.toUpperCase(), rec);
        const trimmed = b.name.trim();
        if (trimmed && trimmed !== b.name) {
          blockMap.set(trimmed, rec);
          blockMap.set(trimmed.toUpperCase(), rec);
        }
      }
      if (handle) blockByHandle.set(handle.toUpperCase(), rec);
    }
  }

  const { dictXClipMap, insertXClipMap } = buildDwgXClipMaps(db);

  const modelEntities: CadEntity[] = [];
  const defaultPaperEntities: CadEntity[] = [];
  const defaultPaperViewports: import('./types').CadViewport[] = [];
  const renderedAttribHandles = new Set<string>();

  const imageDefs = new Map<string, string>();
  for (const def of db.objects?.IMAGEDEF || []) {
    const handle = String(def.handle || '').trim().toUpperCase();
    const label = imageReferenceLabel(def.fileName);
    if (handle && label && !imageDefs.has(handle)) imageDefs.set(handle, label);
  }

  const leaderStyles = {
    dim: new Map((db.tables?.DIMSTYLE?.entries ?? []).map(s=>[s.name.trim().toUpperCase(),s])),
    multi: new Map((db.objects?.MLEADERSTYLE ?? []).map(s=>[String(s.handle || '').trim().toUpperCase(),s])),
    header: db.header ?? {},
  };
  const modelCtx: ConvertContext = {
    leaderStyles,
    linkedLeaderText,
    imageDefs,
    layersMap,
    renderedAttribHandles,
    blockMap,
    blockByHandle,
    layerNameByHandle,
    styleFonts,
    styleNameByHandle,
    mleaderEffectiveArrowSizes,
    ltypeDashes,
    insertXClipMap,
    dictXClipMap,
  };
  const paperCtx: ConvertContext = {
    leaderStyles,
    linkedLeaderText,
    imageDefs,
    layersMap,
    renderedAttribHandles,
    blockMap,
    blockByHandle,
    layerNameByHandle,
    styleFonts,
    styleNameByHandle,
    mleaderEffectiveArrowSizes,
    ltypeDashes,
    insertXClipMap,
    dictXClipMap,
    viewportsOut: defaultPaperViewports,
  };

  // Pass 1: convert all non-ATTRIB entities (INSERTs also render their attached attribs and record their handles)
  const deferredTopAttribs: DwgEntity[] = [];
  for (const raw of db.entities || []) {
    if (raw.type === 'ATTRIB') {
      deferredTopAttribs.push(raw);
      continue;
    }
    if (raw.isInPaperSpace) {
      convertDwgEntity(raw, paperCtx, defaultPaperEntities, 0);
    } else {
      convertDwgEntity(raw, modelCtx, modelEntities, 0);
    }
  }
  // Pass 2: render any top-level ATTRIB whose parent INSERT failed to populate e.attribs (zero duplicates, zero lost ATTs!)
  for (const raw of deferredTopAttribs) {
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    const h = String((raw as any).handle || '').toUpperCase();
    if (h && renderedAttribHandles.has(h)) continue;
    if (raw.isInPaperSpace) {
      convertDwgEntity(raw, paperCtx, defaultPaperEntities, 0);
    } else {
      convertDwgEntity(raw, modelCtx, modelEntities, 0);
    }
  }

  // Build full Named Layouts list from db.objects.LAYOUT + *Paper_Space* block records!
  const layouts: import('./types').CadLayout[] = [
    { name: 'Model', isModel: true, tabOrder: 0, entities: modelEntities, viewports: [] },
  ];

  const addedPaperBlockNames = new Set<string>();
  const dwgLayouts = [...(db.objects?.LAYOUT || [])].sort((a, b) => (a.tabOrder || 0) - (b.tabOrder || 0));

  for (const lo of dwgLayouts) {
    const lname = (lo.layoutName || '').trim();
    if (!lname || lname.toUpperCase() === 'MODEL') continue;
    const handleKey = String(lo.paperSpaceTableId || '').toUpperCase();
    const blk = handleKey ? blockByHandle.get(handleKey) : undefined;
    const layoutEnts: CadEntity[] = [];
    const layoutVps: import('./types').CadViewport[] = [];
    const loCtx: ConvertContext = {
      leaderStyles,
      linkedLeaderText,
      imageDefs,
      layersMap,
      renderedAttribHandles: new Set<string>(),
      blockMap,
      blockByHandle,
      layerNameByHandle,
      styleFonts,
      styleNameByHandle,
      mleaderEffectiveArrowSizes,
      ltypeDashes,
      insertXClipMap,
      dictXClipMap,
      viewportsOut: layoutVps,
    };

    if (blk) {
      addedPaperBlockNames.add(blk.name.toUpperCase());
      for (const raw of blk.entities) {
        convertDwgEntity(raw, loCtx, layoutEnts, 0);
      }
      if (layoutEnts.length === 0 && layoutVps.length === 0 && blk.name.toUpperCase() === '*PAPER_SPACE') {
        layoutEnts.push(...defaultPaperEntities);
        layoutVps.push(...defaultPaperViewports);
      }
    }
    if (layoutEnts.length > 0 || layoutVps.length > 0) {
      layouts.push({
        name: lname,
        isModel: false,
        tabOrder: lo.tabOrder || layouts.length,
        entities: layoutEnts,
        viewports: layoutVps,
      });
    }
  }

  // Fallback: catch any *Paper_Space* blocks not listed in db.objects.LAYOUT
  if (db.tables?.BLOCK_RECORD?.entries) {
    let idxPs = 1;
    for (const b of db.tables.BLOCK_RECORD.entries) {
      const up = (b?.name || '').toUpperCase();
      if (!up.startsWith('*PAPER_SPACE') || addedPaperBlockNames.has(up)) continue;
      const layoutEnts: CadEntity[] = [];
      const layoutVps: import('./types').CadViewport[] = [];
      const loCtx: ConvertContext = {
        leaderStyles,
        linkedLeaderText,
        imageDefs,
        layersMap,
        renderedAttribHandles: new Set<string>(),
        blockMap,
        blockByHandle,
        layerNameByHandle,
        styleFonts,
        styleNameByHandle,
        mleaderEffectiveArrowSizes,
        ltypeDashes,
        insertXClipMap,
        dictXClipMap,
        viewportsOut: layoutVps,
      };
      for (const raw of b.entities || []) {
        convertDwgEntity(raw, loCtx, layoutEnts, 0);
      }
      if (up === '*PAPER_SPACE' && layoutEnts.length === 0 && layoutVps.length === 0) {
        layoutEnts.push(...defaultPaperEntities);
        layoutVps.push(...defaultPaperViewports);
      }
      if (layoutEnts.length > 0 || layoutVps.length > 0) {
        layouts.push({
          name: `Layout${idxPs++}`,
          isModel: false,
          tabOrder: layouts.length,
          entities: layoutEnts,
          viewports: layoutVps,
        });
      }
    }
  }

  if (layouts.length === 1 && (defaultPaperEntities.length > 0 || defaultPaperViewports.length > 0)) {
    layouts.push({
      name: 'Layout1',
      isModel: false,
      tabOrder: 1,
      entities: defaultPaperEntities,
      viewports: defaultPaperViewports,
    });
  }

  const defaultLayout =
    modelEntities.length > 0
      ? layouts[0]
      : layouts.find((l) => l.entities.length > 0 || l.viewports.length > 0) || layouts[0];

  if (defaultLayout.entities.length === 0 && defaultLayout.viewports.length === 0 && (db.entities?.length || 0) === 0 && !isDxf) {
    throw new Error('Tệp DWG không chứa đối tượng hình học hợp lệ hoặc phiên bản tệp bị hỏng.');
  }

  for (const lo of layouts) {
    for (const ent of lo.entities) {
      if (!layersMap.has(ent.layer)) {
        layersMap.set(ent.layer, { name: ent.layer, colorIndex: 7, visible: true, locked: false });
      }
    }
  }

  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  const headerAny = db.header as any;
  const detectedUnit = insunitsToUnit(headerAny?.INSUNITS);
  const oleSeen=new Set<string|DwgEntity>();
  const countOle=(entries:readonly DwgEntity[])=>{for(const e of entries)if(e.type==='OLE2FRAME'||e.type==='OLEFRAME')oleSeen.add(e.handle||e);};
  countOle(db.entities||[]);
  for(const block of db.tables?.BLOCK_RECORD?.entries??[])countOle(block.entities??[]);
  const savedModelView=sourceModelView(db.tables?.VPORT?.entries??[]);

  return {
    name: fileName,
    sourceFormat: isDxf ? 'dxf' : 'dwg',
    ...(savedModelView?{sourceModelView:savedModelView}:{}),
    ...(oleSeen.size?{unsupportedOleFrames:oleSeen.size}:{}),
    version: db.header?.ACADVER || 'DWG',
    layers: Array.from(layersMap.values()),
    entities: defaultLayout.entities,
    layouts,
    activeLayoutName: defaultLayout.name,
    fontEncoding: 'auto',
    dimSettings: {
      unit: detectedUnit,
      scaleFactor: 1,
      precision: detectedUnit === 'mm' ? 0 : 2,
      textHeight: 0,
      colorIndex: 2,
      arrowStyle: 'tick',
    },
  };
}
