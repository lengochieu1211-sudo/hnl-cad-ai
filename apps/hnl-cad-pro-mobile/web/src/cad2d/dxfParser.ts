import { sourceModelView } from './sourceModelView';
import { imageReferenceLabel } from './imageReference';
import { makePatternLine, MAX_PATTERN_DASHES, MAX_PATTERN_FAMILIES, selectHatchLoops, transformHatchPattern } from './hatchPattern';
import type { HatchPatternLine } from './types';
import { int24ToHex } from './aciColors';
import {
  CadDocument,
  CadEntity,
  CadLayer,
  createEntityId,
  DimensionEntity,
  Point2D,
  PolyVertex,
  UnitType,
} from './types';
import { decodeCadText } from './vietnameseFonts';
import { attributeBaseline } from './attributeAlignment';
import { isClosedFilledLeaderArrow, standardLeaderArrow } from './leaderArrow';
import { readLeaderDimOverride } from './leaderDimOverride';
import {
  applyXClipToEntities,
  buildXClipMapsFromObjects,
  buildXClipRegion,
  IDENTITY_MAT2D,
  ltypePatternToScreenDash,
  Mat2D,
  mulMat2D,
  SpatialFilterData,
} from './xclipUtils';

interface DxfPair {
  code: number;
  value: string;
}

// Read only scoped DXF MLEADER context: identical group codes have unrelated
// meanings at the context, leader-node, and leader-line levels.
function readDxfMLeader(pairs: DxfPair[], from: number, to: number) {
  const context = new Map<number, string>();
  const branches: Point2D[][] = [];
  const branchIndices: (number | undefined)[] = [];
  const common = new Map<number, string>();
  const arrowOverrides = new Map<number, string>();
  let arrowIndex: number | undefined;
  let lineIndex: number | undefined;
  let level: 'outer' | 'context' | 'node' | 'line' = 'outer';
  let seen = false;
  let node = new Map<number, string>();
  let line: Point2D[] = [];
  let pendingX: number | undefined;
  const point = (fields: Map<number, string>, xCode: number, yCode: number) => {
    const rawX = fields.get(xCode), rawY = fields.get(yCode);
    if (!rawX?.trim() || !rawY?.trim()) return undefined;
    const x = Number(rawX), y = Number(rawY);
    return Number.isFinite(x) && Number.isFinite(y) ? { x, y } : undefined;
  };
  const append = (pts: Point2D[], p: Point2D) => {
    const last = pts.at(-1);
    if (!last || Math.hypot(p.x - last.x, p.y - last.y) > 1e-8) pts.push(p);
  };
  const finishLine = () => {
    if (line.length === 0) return;
    const landing = node.get(290) !== '0' ? point(node, 10, 20) : undefined;
    if (landing) {
      append(line, landing);
      const direction = node.get(291) === '1' ? point(node, 11, 21) : undefined;
      const length = Number(node.get(40));
      if (direction && Number.isFinite(length) && length > 0) {
        const size = Math.hypot(direction.x, direction.y);
        if (size > 1e-8) append(line, {
          x: landing.x + length * direction.x / size,
          y: landing.y + length * direction.y / size,
        });
      }
    }
    if (line.length >= 2) {
      branches.push(line);
      branchIndices.push(lineIndex);
    }
    line = [];
    lineIndex = undefined;
    pendingX = undefined;
  };
  for (let i = from; i < to; i++) {
    const { code, value } = pairs[i];
    if (level === 'outer') {
      if (code === 300 && value.trim() === 'CONTEXT_DATA{') {
        if (seen) break; // Only the first supported annotation context.
        seen = true;
        level = 'context';
      } else if (code === 94) {
        arrowIndex = Number(value);
      } else if (code === 345 && arrowIndex !== undefined) {
        arrowOverrides.set(arrowIndex, value);
        arrowIndex = undefined;
      } else if (!common.has(code)) common.set(code, value);
    } else if (level === 'context') {
      if (code === 301) { level = 'outer'; continue; }
      if (code === 302 && value.trim() === 'LEADER{') {
        node = new Map();
        level = 'node';
      } else if (!context.has(code)) context.set(code, value);
    } else if (level === 'node') {
      if (code === 303) level = 'context';
      else if (code === 304 && value.trim() === 'LEADER_LINE{') {
        line = [];
        pendingX = undefined;
        level = 'line';
      } else if (!node.has(code)) node.set(code, value);
    } else if (code === 305) {
      finishLine();
      level = 'node';
    } else if (code === 91) {
      const idx = Number(value);
      if (Number.isInteger(idx)) lineIndex = idx;
    } else if (code === 10) {
      const x = Number(value);
      pendingX = Number.isFinite(x) ? x : undefined;
    } else if (code === 20 && pendingX !== undefined) {
      const y = Number(value);
      if (Number.isFinite(y)) append(line, { x: pendingX, y });
      pendingX = undefined;
    }
  }
  if (!seen) return undefined;
  const anchor = point(context, 12, 22);
  const direction = point(context, 13, 23);
  const explicitAngle = Number(context.get(42));
  const rotation = direction && Math.hypot(direction.x, direction.y) > 1e-8
    ? Math.atan2(direction.y, direction.x)
    : Number.isFinite(explicitAngle) ? explicitAngle : 0;
  const attachment = Number(context.get(171)) || 1;
  const rawWidth = Number(context.get(43));
  const contentScale = Number(context.get(40));
  const scaledWidth = rawWidth * (Number.isFinite(contentScale) && contentScale > 0 ? contentScale : 1);
  const width = Number.isFinite(scaledWidth) && scaledWidth > 0 ? scaledWidth : 0;
  const spacing = Number(context.get(45));
  const align: 'left' | 'center' | 'right' = [2, 5, 8].includes(attachment) ? 'center' : [3, 6, 9].includes(attachment) ? 'right' : 'left';
  const charHeight = Number(context.get(41));
  const legacyHeight = Number(context.get(44));
  const height = Number.isFinite(charHeight) && charHeight > 0 ? charHeight
    : Number.isFinite(legacyHeight) && legacyHeight > 0 ? legacyHeight : 2.5;
  const raw = context.get(290) === '0' ? undefined : context.get(304);
  return { branches, branchIndices, raw, anchor, rotation, align, height, attachment, width, spacing,
    styleHandle: context.get(340), mleaderStyleHandle: common.get(340)?.toUpperCase(),
    arrowRef: common.get(342), arrowSize: context.has(140) ? Number(context.get(140)) : common.has(42) ? Number(common.get(42)) : undefined,
    arrowOverrides, hiddenLeaders: common.get(170) === '0' };
}

interface RawInsert {
  handle?: string;
  xdictHandle?: string;
  blockName: string;
  x: number;
  y: number;
  sx: number;
  sy: number;
  rotation: number; // radians
  extrusionZ?: number;
  layer: string;
  colorIndex?: number;
  hexColor?: string;
  lineType?: string;
  dashPattern?: number[];
  attribs?: CadEntity[];
  attribTags?: Set<string>;
  ancestorInsertLayers?: string[];
  dimGroupMeta?: { value: number; text?: string; dimType?: string };
}

interface ParsedAttdef {
  tag: string;
  isConstant: boolean;
  entity: CadEntity;
}

interface ParsedBlock {
  name: string;
  handle?: string;
  baseX: number;
  baseY: number;
  entities: CadEntity[];
  attdefs: ParsedAttdef[];
  inserts: RawInsert[];
  viewports: import('./types').CadViewport[];
}

interface DxfXClipLookup {
  dictXClipMap: Map<string, SpatialFilterData>;
  insertXClipMap: Map<string, SpatialFilterData>;
}

function dxfTransparencyToAlpha(raw?: number): number | undefined {
  if (raw === undefined || !Number.isFinite(raw)) return undefined;
  if ((raw & 0x02000000) !== 0) {
    const a = raw & 0xff;
    if (a > 0 && a < 255) return Math.max(0.08, Math.min(1, a / 255));
  }
  return undefined;
}

function dxfLineWeightToPx(lw?: number): number | undefined {
  if (lw === undefined || lw <= 0 || lw > 211) return undefined;
  if (lw <= 18) return 1.0;
  if (lw <= 30) return 1.35;
  if (lw <= 50) return 1.85;
  if (lw <= 80) return 2.4;
  return 3.0;
}

export function cleanMText(raw: string, fontName?: string, styleName?: string): string {
  return decodeCadText(raw, { fontName, styleName, mode: 'auto' }).text;
}

function insunitsToUnit(code: number): UnitType {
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

export function evaluateBSpline(controlPoints: Point2D[], degree = 3, samples = 24): Point2D[] {
  const n = controlPoints.length;
  if (n <= 2) return controlPoints;
  const k = Math.min(degree, n - 1);
  const out: Point2D[] = [];
  const m = n + k + 1;
  const knots: number[] = [];
  for (let i = 0; i < m; i++) {
    if (i <= k) knots.push(0);
    else if (i >= m - k - 1) knots.push(1);
    else knots.push((i - k) / (n - k));
  }

  const basis = (i: number, p: number, t: number): number => {
    if (p === 0) {
      if (t === 1 && i === n - 1) return 1;
      return t >= knots[i] && t < knots[i + 1] ? 1 : 0;
    }
    const d1 = knots[i + p] - knots[i];
    const d2 = knots[i + p + 1] - knots[i + 1];
    let val = 0;
    if (d1 > 1e-12) val += ((t - knots[i]) / d1) * basis(i, p - 1, t);
    if (d2 > 1e-12) val += ((knots[i + p + 1] - t) / d2) * basis(i + 1, p - 1, t);
    return val;
  };

  const totalSteps = Math.max(samples, Math.min(n * 5, 64));
  for (let s = 0; s <= totalSteps; s++) {
    const t = s / totalSteps;
    let x = 0;
    let y = 0;
    for (let i = 0; i < n; i++) {
      const b = basis(i, k, t);
      x += b * controlPoints[i].x;
      y += b * controlPoints[i].y;
    }
    out.push({ x, y });
  }
  return out;
}

function makeDxfInsertMat(bx: number, by: number, ins: RawInsert): Mat2D {
  const cos = Math.cos(ins.rotation);
  const sin = Math.sin(ins.rotation);
  const a = cos * ins.sx;
  const b = sin * ins.sx;
  const c = -sin * ins.sy;
  const d = cos * ins.sy;
  const tx = ins.x - (a * bx + c * by);
  const ty = ins.y - (b * bx + d * by);
  const local: Mat2D = [a, b, c, d, tx, ty];
  return ins.extrusionZ !== undefined && ins.extrusionZ < -0.5
    ? mulMat2D([-1, 0, 0, 1, 0, 0], local)
    : local;
}

function transformPoint(
  pt: Point2D,
  bx: number,
  by: number,
  tx: number,
  ty: number,
  sx: number,
  sy: number,
  rot: number,
  extrusionZ?: number
): Point2D {
  const lx = (pt.x - bx) * sx;
  const ly = (pt.y - by) * sy;
  const cos = Math.cos(rot);
  const sin = Math.sin(rot);
  const wx = lx * cos - ly * sin + tx;
  const wy = lx * sin + ly * cos + ty;
  return extrusionZ !== undefined && extrusionZ < -0.5 ? { x: -wx, y: wy } : { x: wx, y: wy };
}

function transformEntity(
  ent: CadEntity,
  bx: number,
  by: number,
  ins: RawInsert,
  effColorIndex?: number,
  effHexColor?: string,
  insertLayers?: string[]
): CadEntity {
  const tp = (x: number, y: number) =>
    transformPoint({ x, y }, bx, by, ins.x, ins.y, ins.sx, ins.sy, ins.rotation, ins.extrusionZ);
  const layer = ent.layer === '0' ? ins.layer : ent.layer;
  const isByBlockColor = ent.colorIndex === 0;
  const colorIndex = isByBlockColor ? (effColorIndex ?? ins.colorIndex) : ent.colorIndex;
  const hexColor = ent.hexColor || (isByBlockColor ? (effHexColor ?? ins.hexColor) : undefined);
  const isByBlockLt = ent.lineType && ent.lineType.toUpperCase() === 'BYBLOCK';
  const lineType = isByBlockLt ? ins.lineType : ent.lineType;
  const dashPattern = isByBlockLt ? ins.dashPattern : ent.dashPattern;
  const avgScale = (Math.abs(ins.sx) + Math.abs(ins.sy)) / 2 || 1;
  const flipZ = ins.extrusionZ !== undefined && ins.extrusionZ < -0.5;
  const mirrored = (ins.sx * ins.sy < 0) !== flipZ;

  let transformed: CadEntity;
  switch (ent.type) {
    case 'LINE': {
      const p1 = tp(ent.x1, ent.y1);
      const p2 = tp(ent.x2, ent.y2);
      transformed = { ...ent, id: createEntityId(), layer, colorIndex, hexColor, lineType, dashPattern, x1: p1.x, y1: p1.y, x2: p2.x, y2: p2.y };
      break;
    }
    case 'LWPOLYLINE': {
      const points = ent.points.map((v) => {
        const p = tp(v.x, v.y);
        return { x: p.x, y: p.y, bulge: v.bulge ? (mirrored ? -v.bulge : v.bulge) : undefined };
      });
      transformed = {
        ...ent,
        id: createEntityId(),
        layer,
        colorIndex,
        hexColor,
        lineType,
        dashPattern,
        constantWidth: ent.constantWidth ? ent.constantWidth * avgScale : undefined,
        points,
      };
      break;
    }
    case 'CIRCLE': {
      const c = tp(ent.cx, ent.cy);
      if (Math.abs(Math.abs(ins.sx) - Math.abs(ins.sy)) > 1e-4) {
        transformed = {
          id: createEntityId(),
          type: 'ELLIPSE',
          layer,
          colorIndex,
          hexColor,
          lineType,
          dashPattern,
          lineWidth: ent.lineWidth,
          cx: c.x,
          cy: c.y,
          rx: Math.abs(ent.r * ins.sx),
          ry: Math.abs(ent.r * ins.sy),
          rotation: flipZ ? Math.PI - ins.rotation : ins.rotation,
          startAngle: 0,
          endAngle: Math.PI * 2,
        };
      } else {
        transformed = { ...ent, id: createEntityId(), layer, colorIndex, hexColor, lineType, dashPattern, cx: c.x, cy: c.y, r: ent.r * avgScale };
      }
      break;
    }
    case 'ARC': {
      const c = tp(ent.cx, ent.cy);
      const pStart = tp(ent.cx + Math.cos(ent.startAngle) * ent.r, ent.cy + Math.sin(ent.startAngle) * ent.r);
      const pEnd = tp(ent.cx + Math.cos(ent.endAngle) * ent.r, ent.cy + Math.sin(ent.endAngle) * ent.r);
      const sa = Math.atan2(pStart.y - c.y, pStart.x - c.x);
      const ea = Math.atan2(pEnd.y - c.y, pEnd.x - c.x);
      transformed = {
        ...ent,
        id: createEntityId(),
        layer,
        colorIndex,
        hexColor,
        lineType,
        dashPattern,
        cx: c.x,
        cy: c.y,
        r: ent.r * avgScale,
        startAngle: mirrored ? ea : sa,
        endAngle: mirrored ? sa : ea,
      };
      break;
    }
    case 'ELLIPSE': {
      const c = tp(ent.cx, ent.cy);
      transformed = {
        ...ent,
        id: createEntityId(),
        layer,
        colorIndex,
        hexColor,
        lineType,
        dashPattern,
        cx: c.x,
        cy: c.y,
        rx: ent.rx * Math.abs(ins.sx),
        ry: ent.ry * Math.abs(ins.sy),
        rotation: ent.rotation + ins.rotation,
      };
      break;
    }
    case 'SPLINE':
    case 'SOLID':
    case 'WIPEOUT':
    case 'SKETCH':
    case 'REVCLOUD':
      transformed = { ...ent, id: createEntityId(), layer, colorIndex, hexColor, lineType, dashPattern, points: ent.points.map((p) => tp(p.x, p.y)) };
      break;
    case 'HATCH':
      transformed = {
        ...ent,
        id: createEntityId(),
        layer,
        colorIndex,
        hexColor,
        loops: ent.loops.map((loop) => loop.map((p) => tp(p.x, p.y))),
        patternLines: transformHatchPattern(ent.patternLines, tp, (x, y) =>
          transformPoint({ x, y }, 0, 0, 0, 0, ins.sx, ins.sy, ins.rotation, ins.extrusionZ)),
      };
      break;
    case 'TEXT': {
      const p = tp(ent.x, ent.y);
      transformed = {
        ...ent,
        id: createEntityId(),
        layer,
        colorIndex,
        hexColor,
        x: p.x,
        y: p.y,
        height: Math.max(0.5, ent.height * avgScale),
        rotation: ent.rotation + ins.rotation,
        annotationLayout: ent.annotationLayout && { ...ent.annotationLayout, width: ent.annotationLayout.width === undefined ? undefined : ent.annotationLayout.width * avgScale },
      };
      break;
    }
    case 'POINT': {
      const p = tp(ent.x, ent.y);
      transformed = { ...ent, id: createEntityId(), layer, colorIndex, hexColor, x: p.x, y: p.y };
      break;
    }
    case 'DIMENSION': {
      const p1 = tp(ent.p1.x, ent.p1.y);
      const p2 = tp(ent.p2.x, ent.p2.y);
      const textPos = tp(ent.textPos.x, ent.textPos.y);
      const p3 = ent.p3 ? tp(ent.p3.x, ent.p3.y) : undefined;
      transformed = {
        ...ent,
        id: createEntityId(),
        layer,
        colorIndex,
        hexColor,
        p1,
        p2,
        p3,
        textPos,
        value: ent.dimType === 'angular' ? ent.value : ent.value * avgScale,
      };
      break;
    }
  }
  if (insertLayers && insertLayers.length > 0) {
    transformed.insertLayers = insertLayers;
  }
  return transformed;
}

export function expandInserts(
  blocks: Map<string, ParsedBlock>,
  inserts: RawInsert[],
  out: CadEntity[],
  depth = 0,
  xclipLookup?: DxfXClipLookup,
  parentMat: Mat2D = IDENTITY_MAT2D,
  layersMap?: Map<string, CadLayer>
) {
  if (depth > 16) return;
  for (const ins of inserts) {
    const startOutIdx = out.length;
    const blk =
      blocks.get(ins.blockName) ||
      blocks.get(ins.blockName.toUpperCase()) ||
      blocks.get(ins.blockName.trim()) ||
      blocks.get(ins.blockName.trim().toUpperCase());

    const insLayerObj = layersMap?.get(ins.layer);
    const effColorIndex =
      ins.colorIndex !== undefined && ins.colorIndex !== 256 && ins.colorIndex !== 0
        ? ins.colorIndex
        : insLayerObj?.colorIndex ?? 7;
    const effHexColor =
      ins.hexColor || (ins.colorIndex === undefined || ins.colorIndex === 256 ? insLayerObj?.hexColor : undefined);

    const childInsertLayers =
      ins.ancestorInsertLayers && ins.ancestorInsertLayers.length > 0
        ? ins.ancestorInsertLayers.includes(ins.layer)
          ? ins.ancestorInsertLayers
          : [...ins.ancestorInsertLayers, ins.layer]
        : [ins.layer];

    if (blk) {
      const xclipFilter =
        (ins.xdictHandle && xclipLookup?.dictXClipMap.get(ins.xdictHandle)) ||
        (ins.handle && xclipLookup?.insertXClipMap.get(ins.handle)) ||
        undefined;
      const localMat = makeDxfInsertMat(blk.baseX, blk.baseY, ins);
      const clipReg = xclipFilter ? buildXClipRegion(xclipFilter, localMat, parentMat) : null;

      const targetList = clipReg ? [] : out;
      for (const ent of blk.entities) {
        targetList.push(transformEntity(ent, blk.baseX, blk.baseY, ins, effColorIndex, effHexColor, childInsertLayers));
      }
      // Render Constant ATTDEFs + non-overridden ATTDEF defaults when INSERT has no matching ATTRIB tag!
      if (blk.attdefs.length > 0) {
        const supplied = ins.attribTags;
        for (const ad of blk.attdefs) {
          if (!ad.isConstant && supplied && supplied.size > 0 && (!ad.tag || supplied.has(ad.tag))) {
            continue;
          }
          targetList.push(transformEntity(ad.entity, blk.baseX, blk.baseY, ins, effColorIndex, effHexColor, childInsertLayers));
        }
      }
      if (blk.inserts.length > 0) {
        const nextParentMat = mulMat2D(parentMat, localMat);
        const nested: RawInsert[] = blk.inserts.map((child) => {
          const pt = transformPoint(
            { x: child.x, y: child.y },
            blk.baseX,
            blk.baseY,
            ins.x,
            ins.y,
            ins.sx,
            ins.sy,
            ins.rotation,
            ins.extrusionZ
          );
          const childLayer = child.layer === '0' ? ins.layer : child.layer;
          // ATTRIB coordinates are already in the child reference's parent space.
          // Move the geometry through the outer insert, but resolve layer 0 and
          // BYBLOCK only when emitting this attribute for its owning INSERT.
          const nestedAttribs = child.attribs?.map((a) => ({
            ...transformEntity(a, blk.baseX, blk.baseY, ins),
            layer: a.layer,
            colorIndex: a.colorIndex,
            hexColor: a.hexColor,
          }));
          return {
            handle: child.handle,
            xdictHandle: child.xdictHandle,
            blockName: child.blockName,
            x: pt.x,
            y: pt.y,
            sx: child.sx * ins.sx,
            sy: child.sy * ins.sy,
            rotation: child.rotation + ins.rotation,
            extrusionZ: child.extrusionZ,
            layer: childLayer,
            colorIndex: child.colorIndex === 0 ? effColorIndex : child.colorIndex,
            hexColor: child.hexColor || (child.colorIndex === 0 ? effHexColor : undefined),
            lineType: child.lineType?.toUpperCase() === 'BYBLOCK' ? ins.lineType : child.lineType,
            dashPattern: child.lineType?.toUpperCase() === 'BYBLOCK' ? ins.dashPattern : child.dashPattern,
            attribs: nestedAttribs,
            attribTags: child.attribTags,
            ancestorInsertLayers: childInsertLayers,
          };
        });
        expandInserts(blocks, nested, targetList, depth + 1, xclipLookup, nextParentMat, layersMap);
      }

      if (clipReg) {
        const clipped = applyXClipToEntities(targetList, clipReg);
        for (const ce of clipped) out.push(ce);
      }
    }

    // Emit ATTRIB entities attached to this INSERT inside the same blockGroupId & insertLayers!
    if (ins.attribs && ins.attribs.length > 0) {
      for (const attr of ins.attribs) {
        const attrLayer = attr.layer === '0' ? ins.layer : attr.layer;
        const isByBlock = attr.colorIndex === 0;
        out.push({
          ...attr,
          id: createEntityId(),
          layer: attrLayer,
          colorIndex: isByBlock ? effColorIndex : attr.colorIndex,
          hexColor: attr.hexColor || (isByBlock ? effHexColor : undefined),
          insertLayers: childInsertLayers,
        });
      }
    }

    if (depth === 0 && out.length > startOutIdx) {
      const gid = createEntityId();
      for (let k = startOutIdx; k < out.length; k++) {
        out[k].blockGroupId = gid;
        out[k].blockName = ins.dimGroupMeta ? 'DIMENSION' : ins.blockName;
        if (ins.dimGroupMeta) out[k].dimGroupMeta = ins.dimGroupMeta;
      }
    }
  }
}

export function parseDxfString(content: string, fileName: string): CadDocument {
  const rawLines = content.replace(/\r\n/g, '\n').replace(/\r/g, '\n').split('\n');
  const pairs: DxfPair[] = [];
  for (let i = 0; i + 1 < rawLines.length; i += 2) {
    const code = parseInt(rawLines[i].trim(), 10);
    if (Number.isNaN(code)) continue;
    pairs.push({ code, value: rawLines[i + 1].trim() });
  }

  const layersMap = new Map<string, CadLayer>();
  const layerHandleToName = new Map<string, string>();
  layersMap.set('0', { name: '0', colorIndex: 7, visible: true, locked: false });

  // STYLE table -> fontName lookup for accurate Vietnamese decoding
  const styleFonts = new Map<string, string>();
  const styleHandleToName = new Map<string, string>();
  // LTYPE table -> screen dash patterns
  const ltypeDashes = new Map<string, number[]>();
  const blocks = new Map<string, ParsedBlock>();
  const modelEntities: CadEntity[] = [];
  const modelInserts: RawInsert[] = [];
  const paperEntities: CadEntity[] = [];
  const rasterDefs = new Map<string, string>();
  const paperInserts: RawInsert[] = [];

  let unsupportedOleFrames = 0;
  let insunits = 4;
  const leaderDimStyles = new Map<string, { size?: number; scale?: number; ref?: string; tick?: number }>();
  const leaderMStyles = new Map<string, { size?: number; ref?: string; hidden?: boolean }>();
  const deferredMLeaderHeads: Array<() => void> = [];
  const leaderMTextHandles = new Set<string>();
  const mtextByHandle = new Map<string, {
    entity: import('./types').TextEntity; attachment: number; width: number; spacing: number;
  }>();
  let drawingArrowSize = 2.5;
  let drawingDimScale = 1;
  let drawingArrowRef: string | undefined;
  let drawingTickSize = 0;
  let version = 'DXF';
  let idx = 0;
  const len = pairs.length;

  const parseEntityAt = (
    startIdx: number,
    targetModelEnt: CadEntity[],
    targetModelIns: RawInsert[],
    targetPaperEnt: CadEntity[] | null,
    targetPaperIns: RawInsert[] | null,
    blockMap: Map<string, ParsedBlock>
  ): number => {
    const type = pairs[startIdx].value.toUpperCase();
    if (type === 'OLEFRAME' || type === 'OLE2FRAME') {
      unsupportedOleFrames++;
      // Count the entity only. Do not decode, retain, execute, or resolve group 310 / link data.
      let end = startIdx + 1;
      while (end < len && pairs[end].code !== 0) end++;
      return end;
    }
    let i = startIdx + 1;
    let handle = '';
    let xdictHandle = '';
    let inXDictGroup = false;
    let layer = '0';
    let colorIndex: number | undefined;
    let hexColor: string | undefined;
    let lineType: string | undefined;
    let lineWeightRaw: number | undefined;
    let transparencyRaw: number | undefined;
    let paperSpace = false;
    let extrusionZ = 1;
    let invisible = false;

    const props: Record<number, string[]> = {};

    // Special handling for classic POLYLINE + VERTEX + SEQEND (including Polyface Mesh)
    if (type === 'POLYLINE') {
      let flags = 0;
      let startW = 0;
      let endW = 0;
      while (i < len && pairs[i].code !== 0) {
        const { code, value } = pairs[i];
        if (code === 8) layer = value || '0';
        else if (code === 62) colorIndex = parseInt(value, 10);
        else if (code === 420) hexColor = int24ToHex(parseInt(value, 10));
        else if (code === 6) lineType = value;
        else if (code === 370) lineWeightRaw = parseInt(value, 10);
      else if (code === 440) transparencyRaw = parseInt(value, 10);
        else if (code === 67) paperSpace = value === '1';
        else if (code === 70) flags = parseInt(value, 10);
        else if (code === 40) startW = parseFloat(value) || 0;
        else if (code === 41) endW = parseFloat(value) || 0;
        else if (code === 230) extrusionZ = parseFloat(value) || 1;
        else if (code === 60 && value.trim() === '1') invisible = true;
        i++;
      }
      const ocsFlip = extrusionZ < -0.5;
      const isPolyface = (flags & 64) === 64;
      const verts: PolyVertex[] = [];
      const meshPts: Point2D[] = [];
      const meshFaces: number[][] = [];
      let maxW = Math.max(startW, endW);

      while (i < len) {
        if (pairs[i].code === 0 && pairs[i].value.toUpperCase() === 'VERTEX') {
          i++;
          let vx = 0, vy = 0, bulge = 0, vflag = 0;
          let f1 = 0, f2 = 0, f3 = 0, f4 = 0;
          while (i < len && pairs[i].code !== 0) {
            const c = pairs[i].code;
            const v = pairs[i].value;
            if (c === 10) vx = parseFloat(v) || 0;
            else if (c === 20) vy = parseFloat(v) || 0;
            else if (c === 42) bulge = parseFloat(v) || 0;
            else if (c === 40 || c === 41) maxW = Math.max(maxW, parseFloat(v) || 0);
            else if (c === 70) vflag = parseInt(v, 10) || 0;
            else if (c === 71) f1 = parseInt(v, 10) || 0;
            else if (c === 72) f2 = parseInt(v, 10) || 0;
            else if (c === 73) f3 = parseInt(v, 10) || 0;
            else if (c === 74) f4 = parseInt(v, 10) || 0;
            i++;
          }
          if (isPolyface) {
            if ((vflag & 64) === 64) {
              meshPts.push({ x: vx, y: vy });
            } else if ((vflag & 128) === 128) {
              const face = [f1, f2, f3, f4].map((x) => Math.abs(x)).filter((x) => x > 0);
              if (face.length >= 2) meshFaces.push(face);
            }
          } else {
            verts.push({ x: ocsFlip ? -vx : vx, y: vy, bulge: bulge ? (ocsFlip ? -bulge : bulge) : undefined });
          }
        } else if (pairs[i].code === 0 && pairs[i].value.toUpperCase() === 'SEQEND') {
          i++;
          while (i < len && pairs[i].code !== 0) i++;
          break;
        } else {
          break;
        }
      }
      if (invisible) return i;
      const dest = paperSpace && targetPaperEnt ? targetPaperEnt : targetModelEnt;
      const lineWidth = dxfLineWeightToPx(lineWeightRaw);
      const dashPattern = lineType ? ltypeDashes.get(lineType.toUpperCase()) : undefined;
      if (isPolyface) {
        for (const face of meshFaces) {
          const pts = face
            .filter((idx1) => idx1 >= 1 && idx1 <= meshPts.length)
            .map((idx1) => meshPts[idx1 - 1]);
          if (pts.length >= 2) {
            dest.push({
              id: createEntityId(),
              type: 'LWPOLYLINE',
              layer,
              colorIndex,
              hexColor,
              lineType,
              dashPattern,
              lineWidth,
              points: pts,
              closed: pts.length >= 3,
            });
          }
        }
      } else if (verts.length >= 2) {
        dest.push({
          id: createEntityId(),
          type: 'LWPOLYLINE',
          layer,
          colorIndex,
          hexColor,
          lineType,
          dashPattern,
          lineWidth,
          constantWidth: maxW > 0 ? maxW : undefined,
          points: verts,
          closed: (flags & 1) === 1,
        });
      }
      return i;
    }

    const lwVerts: PolyVertex[] = [];
    let currentVert: PolyVertex | null = null;
    let lwFlags = 0;
    let lwMaxWidth = 0;

    const ctrlPts: Point2D[] = [];
    const fitPts: Point2D[] = [];
    let curCtrl: Partial<Point2D> | null = null;
    let curFit: Partial<Point2D> | null = null;

    // For HATCH (both polyline boundaries AND edge-based Line/Arc/Ellipse/Spline boundaries!)
    const hatchLoops: Point2D[][] = [];
    const hatchFlags: number[] = [];
    let hatchDefinition = -1;
    let activeHatchLoop: Point2D[] | null = null;
    let hatchPathFlags = 0;
    let hatchEdgeType = 0;
    let inHatchBoundary = false;
    let hTempX = 0, hTempY = 0, hTempX2 = 0, hTempY2 = 0, hRad = 0, hStartA = 0, hEndA = 360, hCcw = 1;
    let hHasStart = false;
    let hatchPolylineClosed = true;
    let invalidHatchPolyline = false;
    let expectedHatchVertices: number | undefined;
    let hatchVertices: PolyVertex[] | null = null;

    const flushHatchPolyline = () => {
      if (!activeHatchLoop || !hatchVertices) return;
      const vertices = hatchVertices;
      hatchVertices = null;
      if (!hatchPolylineClosed || vertices.length < 2 ||
        (expectedHatchVertices !== undefined && expectedHatchVertices !== vertices.length) ||
        vertices.some(v => !Number.isFinite(v.x) || !Number.isFinite(v.y) ||
          (v.bulge !== undefined && !Number.isFinite(v.bulge)))) {
        invalidHatchPolyline = true;
        return;
      }
      for (let j = 0; j < vertices.length; j++) {
        const a = vertices[j], b = vertices[(j + 1) % vertices.length];
        activeHatchLoop.push({ x: a.x, y: a.y });
        const bulge = a.bulge || 0;
        if (Math.abs(bulge) < 1e-8) continue;
        const dx = b.x - a.x, dy = b.y - a.y;
        if (Math.hypot(dx, dy) < 1e-9) continue;
        const sweep = 4 * Math.atan(bulge);
        const offset = (1 / bulge - bulge) / 4;
        const cx = a.x + dx / 2 - dy * offset, cy = a.y + dy / 2 + dx * offset;
        const radius = Math.hypot(a.x - cx, a.y - cy);
        if (!Number.isFinite(radius)) {
          invalidHatchPolyline = true;
          return;
        }
        const start = Math.atan2(a.y - cy, a.x - cx);
        const steps = Math.max(4, Math.ceil(Math.abs(sweep) / (Math.PI / 24)));
        for (let k = 1; k < steps; k++) {
          const angle = start + sweep * k / steps;
          activeHatchLoop.push({ x: cx + radius * Math.cos(angle), y: cy + radius * Math.sin(angle) });
        }
      }
      if (new Set(activeHatchLoop.map(p => p.x + ',' + p.y)).size < 3 ||
        activeHatchLoop.some(p => !Number.isFinite(p.x) || !Number.isFinite(p.y))) {
        invalidHatchPolyline = true;
      }
    };

    const flushHatchEdge = () => {
      if (!activeHatchLoop || hatchEdgeType === 0) return;
      if (hatchEdgeType === 1 && hHasStart) {
        if (activeHatchLoop.length === 0) activeHatchLoop.push({ x: hTempX, y: hTempY });
        activeHatchLoop.push({ x: hTempX2, y: hTempY2 });
      } else if (hatchEdgeType === 2 && hRad > 0) {
        const sa = (hStartA * Math.PI) / 180;
        const ea = (hEndA * Math.PI) / 180;
        let sweep = ea - sa;
        if (hCcw === 0) {
          if (sweep > 0) sweep -= Math.PI * 2;
        } else {
          if (sweep <= 0) sweep += Math.PI * 2;
        }
        const steps = Math.max(6, Math.min(24, Math.ceil(Math.abs(sweep) / (Math.PI / 8))));
        for (let s = 0; s <= steps; s++) {
          const ang = sa + (sweep * s) / steps;
          const pt = { x: hTempX + Math.cos(ang) * hRad, y: hTempY + Math.sin(ang) * hRad };
          if (s > 0 || activeHatchLoop.length === 0) activeHatchLoop.push(pt);
        }
      } else if (hatchEdgeType === 3 && (hTempX2 || hTempY2)) {
        const ratio = hRad || 1;
        const sa = hStartA;
        const ea = hEndA;
        let sweep = ea - sa;
        if (sweep <= 0) sweep += Math.PI * 2;
        for (let s = 0; s <= 16; s++) {
          const t = sa + (sweep * s) / 16;
          activeHatchLoop.push({
            x: hTempX + hTempX2 * Math.cos(t) - hTempY2 * ratio * Math.sin(t),
            y: hTempY + hTempY2 * Math.cos(t) + hTempX2 * ratio * Math.sin(t),
          });
        }
      }
      hatchEdgeType = 0;
      hHasStart = false;
    };

    const entityDataStart = i;
    while (i < len && pairs[i].code !== 0) {
      const { code, value } = pairs[i];
      if (code === 5 && !handle) handle = value.toUpperCase();
      else if (code === 102) {
        if (value.toUpperCase() === '{ACAD_XDICTIONARY') inXDictGroup = true;
        else if (value === '}') inXDictGroup = false;
      } else if (code === 360 && inXDictGroup && !xdictHandle) {
        xdictHandle = value.toUpperCase();
      } else if (code === 8) layer = value || '0';
      else if (code === 62) colorIndex = parseInt(value, 10);
      else if (code === 420) hexColor = int24ToHex(parseInt(value, 10));
      else if (code === 6) lineType = value;
      else if (code === 370) lineWeightRaw = parseInt(value, 10);
      else if (code === 440) transparencyRaw = parseInt(value, 10);
      else if (code === 67) paperSpace = value === '1';
      else if (code === 230) extrusionZ = parseFloat(value) || 1;
      else if (code === 60 && value.trim() === '1') invisible = true;

      if (type === 'LWPOLYLINE') {
        if (code === 70) lwFlags = parseInt(value, 10);
        else if (code === 43 || code === 40 || code === 41) {
          lwMaxWidth = Math.max(lwMaxWidth, parseFloat(value) || 0);
        } else if (code === 10) {
          currentVert = { x: parseFloat(value) || 0, y: 0 };
          lwVerts.push(currentVert);
        } else if (code === 20 && currentVert) {
          currentVert.y = parseFloat(value) || 0;
        } else if (code === 42 && currentVert) {
          currentVert.bulge = parseFloat(value) || 0;
        }
      } else if (type === 'SPLINE') {
        if (code === 10) curCtrl = { x: parseFloat(value) || 0 };
        else if (code === 20 && curCtrl) {
          ctrlPts.push({ x: curCtrl.x || 0, y: parseFloat(value) || 0 });
          curCtrl = null;
        } else if (code === 11) curFit = { x: parseFloat(value) || 0 };
        else if (code === 21 && curFit) {
          fitPts.push({ x: curFit.x || 0, y: parseFloat(value) || 0 });
          curFit = null;
        }
      } else if (type === 'HATCH') {
        if (code === 92) {
          flushHatchEdge();
          flushHatchPolyline();
          hatchPathFlags = parseInt(value, 10) || 0;
          inHatchBoundary = true;
          activeHatchLoop = [];
          hatchLoops.push(activeHatchLoop);
          hatchFlags.push(hatchPathFlags);
          hatchEdgeType = 0;
          hatchPolylineClosed = true;
          expectedHatchVertices = undefined;
          hatchVertices = (hatchPathFlags & 2) !== 0 ? [] : null;
        } else if (code === 75 || code === 97 || code === 78) {
          if (code === 78) hatchDefinition = i;
          flushHatchEdge();
          flushHatchPolyline();
          inHatchBoundary = false;
          activeHatchLoop = null;
        } else if (inHatchBoundary && activeHatchLoop) {
          const isPolyPath = (hatchPathFlags & 2) === 2;
          if (isPolyPath) {
            if (code === 73) hatchPolylineClosed = Number(value) === 1;
            else if (code === 93) expectedHatchVertices = Number(value);
            else if (code === 10 && hatchVertices) hatchVertices.push({ x: Number.parseFloat(value), y: NaN });
            else if (code === 20 && hatchVertices?.length) hatchVertices[hatchVertices.length - 1].y = Number.parseFloat(value);
            else if (code === 42 && hatchVertices?.length) hatchVertices[hatchVertices.length - 1].bulge = Number.parseFloat(value);
          } else {
            // Edge-based boundary path (Line=1, Circular Arc=2, Elliptic Arc=3, Spline=4)
            if (code === 72) {
              flushHatchEdge();
              hatchEdgeType = parseInt(value, 10) || 0;
              hTempX = 0; hTempY = 0; hTempX2 = 0; hTempY2 = 0; hRad = 0; hStartA = 0; hEndA = 360; hCcw = 1;
              hHasStart = false;
            } else if (code === 10) {
              if (hatchEdgeType === 4) {
                activeHatchLoop.push({ x: parseFloat(value) || 0, y: 0 });
              } else {
                hTempX = parseFloat(value) || 0;
                hHasStart = true;
              }
            } else if (code === 20) {
              if (hatchEdgeType === 4 && activeHatchLoop.length > 0) {
                activeHatchLoop[activeHatchLoop.length - 1].y = parseFloat(value) || 0;
              } else {
                hTempY = parseFloat(value) || 0;
              }
            } else if (code === 11) hTempX2 = parseFloat(value) || 0;
            else if (code === 21) hTempY2 = parseFloat(value) || 0;
            else if (code === 40) hRad = parseFloat(value) || 0;
            else if (code === 50) hStartA = parseFloat(value) || 0;
            else if (code === 51) hEndA = parseFloat(value) || 0;
            else if (code === 73) hCcw = parseInt(value, 10) || 0;
          }
        }
      }

      if (!props[code]) props[code] = [];
      props[code].push(value);
      i++;
    }
    if (type === 'HATCH') {
      flushHatchEdge();
      flushHatchPolyline();
    }
    // Invisible entities (DXF 60=1) = hidden Dynamic Block visibility-state members
    if (invisible) return i;

    const targetEntities = paperSpace && targetPaperEnt ? targetPaperEnt : targetModelEnt;
    const __alphaStart = targetEntities.length;
    const entAlpha = dxfTransparencyToAlpha(transparencyRaw);
    const targetInserts = paperSpace && targetPaperIns ? targetPaperIns : targetModelIns;

    const num = (c: number, def = 0) => (props[c]?.[0] !== undefined ? parseFloat(props[c][0]) || 0 : def);
    const str = (c: number, def = '') => (props[c] ? props[c].join('') : def);
    const lineWidth = dxfLineWeightToPx(lineWeightRaw);
    const cleanLt = lineType && lineType.toUpperCase() !== 'BYLAYER' ? lineType : undefined;
    const dashPattern = cleanLt ? ltypeDashes.get(cleanLt.toUpperCase()) : undefined;
    const ocsFlip = extrusionZ < -0.5;

    if (!layersMap.has(layer)) {
      layersMap.set(layer, { name: layer, colorIndex: 7, visible: true, locked: false });
    }

    const pushDecodedText = (
      rawTxt: string,
      x: number,
      y: number,
      height: number,
      rotation: number,
      align: 'left' | 'center' | 'right',
      styleName?: string,
      attrBaseline?: ReturnType<typeof attributeBaseline>,
      annotationLayout?: { attachment: number; width?: number; spacing?: number }
    ) => {
      if (!rawTxt) return;
      const fontName = styleName ? styleFonts.get(styleName.toUpperCase()) : undefined;
      const decoded = decodeCadText(rawTxt, { fontName, styleName, mode: 'auto' });
      if (!decoded.text) return;
      targetEntities.push({
        id: createEntityId(),
        type: 'TEXT',
        layer,
        colorIndex,
        hexColor,
        x,
        y,
        text: decoded.text,
        rawText: rawTxt,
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

    switch (type) {
      case 'LINE':
        targetEntities.push({
          id: createEntityId(),
          type: 'LINE',
          layer,
          colorIndex,
          hexColor,
          lineType: cleanLt,
          dashPattern,
          lineWidth,
          x1: num(10),
          y1: num(20),
          x2: num(11),
          y2: num(21),
        });
        break;

      case 'RAY':
      case 'XLINE': {
        const bx = num(10);
        const by = num(20);
        const dx = num(11) * 50000;
        const dy = num(21) * 50000;
        targetEntities.push({
          id: createEntityId(),
          type: 'LINE',
          layer,
          colorIndex,
          hexColor,
          lineType: cleanLt || 'DASHED',
          dashPattern,
          lineWidth,
          isConstructionLine: true,
          x1: type === 'XLINE' ? bx - dx : bx,
          y1: type === 'XLINE' ? by - dy : by,
          x2: bx + dx,
          y2: by + dy,
        });
        break;
      }

      case 'LWPOLYLINE':
        if (lwVerts.length >= 2) {
          const pts = ocsFlip
            ? lwVerts.map((v) => ({ x: -v.x, y: v.y, bulge: v.bulge ? -v.bulge : undefined }))
            : lwVerts;
          targetEntities.push({
            id: createEntityId(),
            type: 'LWPOLYLINE',
            layer,
            colorIndex,
            hexColor,
            lineType: cleanLt,
            dashPattern,
            lineWidth,
            constantWidth: lwMaxWidth > 0 ? lwMaxWidth : undefined,
            points: pts,
            closed: (lwFlags & 1) === 1,
          });
        }
        break;

      case 'MLINE': {
        const xs = props[11] || [];
        const ys = props[21] || [];
        const count = Math.min(xs.length, ys.length);
        if (count >= 2) {
          const pts: PolyVertex[] = [];
          for (let k = 0; k < count; k++) pts.push({ x: parseFloat(xs[k]) || 0, y: parseFloat(ys[k]) || 0 });
          targetEntities.push({
            id: createEntityId(),
            type: 'LWPOLYLINE',
            layer,
            colorIndex,
            hexColor,
            lineType: cleanLt,
            dashPattern,
            lineWidth,
            points: pts,
            closed: (num(71) & 2) === 2,
          });
        }
        break;
      }

      case 'HATCH': {
        // Dropping only a bad inner loop would fill over the hole.
        if (invalidHatchPolyline) break;
        const isSolid = num(70, 0) === 1 || str(2).toUpperCase() === 'SOLID';
        const validLoops = selectHatchLoops(hatchLoops, hatchFlags, num(75))
          .filter((lp) => lp.length >= 3)
          .map((lp) => (ocsFlip ? lp.map((p) => ({ x: -p.x, y: p.y })) : lp));
        if (validLoops.length > 0) {
          const lines: HatchPatternLine[] = [];
          let j = hatchDefinition + 1;
          const read = (expected: number) => {
            const pair = j < i ? pairs[j++] : undefined;
            return pair?.code === expected && pair.value.trim() ? Number(pair.value) : NaN;
          };
          const n = hatchDefinition >= 0 ? Number(pairs[hatchDefinition].value) : 0;
          if (!isSolid && Number.isSafeInteger(n) && n > 0 && n <= MAX_PATTERN_FAMILIES) {
            for (let k = 0; k < n; k++) {
              const a = read(53) * Math.PI / 180;
              const base = { x: read(43), y: read(44) };
              const offset = { x: read(45), y: read(46) };
              const count = read(79);
              if (!Number.isSafeInteger(count) || count < 0 || count > MAX_PATTERN_DASHES) break;
              const dashes = Array.from({ length: count }, () => read(49));
              const line = makePatternLine(a, base, offset, dashes);
              if (!line) break;
              lines.push(line);
            }
            if (lines.length !== n) lines.length = 0;
          }
          targetEntities.push({
            id: createEntityId(),
            type: 'HATCH',
            layer,
            colorIndex,
            hexColor,
            loops: validLoops,
            solid: isSolid,
            patternName: str(2) || (isSolid ? 'SOLID' : undefined),
            patternLines: ocsFlip ? transformHatchPattern(lines, (x, y) => ({ x: -x, y })) : lines,
            opacity: isSolid ? 0.45 : 0.16,
          });
        }
        break;
      }

      case 'CIRCLE': {
        const r = Math.abs(num(40));
        if (r > 0) {
          targetEntities.push({
            id: createEntityId(),
            type: 'CIRCLE',
            layer,
            colorIndex,
            hexColor,
            lineType: cleanLt,
            dashPattern,
            lineWidth,
            cx: ocsFlip ? -num(10) : num(10),
            cy: num(20),
            r,
          });
        }
        break;
      }

      case 'ARC': {
        const r = Math.abs(num(40));
        if (r > 0) {
          const saRaw = (num(50) * Math.PI) / 180;
          const eaRaw = (num(51) * Math.PI) / 180;
          targetEntities.push({
            id: createEntityId(),
            type: 'ARC',
            layer,
            colorIndex,
            hexColor,
            lineType: cleanLt,
            dashPattern,
            lineWidth,
            cx: ocsFlip ? -num(10) : num(10),
            cy: num(20),
            r,
            startAngle: ocsFlip ? Math.PI - eaRaw : saRaw,
            endAngle: ocsFlip ? Math.PI - saRaw : eaRaw,
          });
        }
        break;
      }

      case 'ELLIPSE': {
        const cx = num(10);
        const cy = num(20);
        const mx = num(11);
        const my = num(21);
        const ratio = Math.abs(num(40, 1)) || 1;
        const rx = Math.hypot(mx, my);
        const ry = rx * ratio;
        const rotation = Math.atan2(my, mx);
        if (rx > 0) {
          targetEntities.push({
            id: createEntityId(),
            type: 'ELLIPSE',
            layer,
            colorIndex,
            hexColor,
            lineType: cleanLt,
            dashPattern,
            lineWidth,
            cx,
            cy,
            rx,
            ry,
            rotation,
            startAngle: num(41, 0),
            endAngle: num(42, Math.PI * 2),
          });
        }
        break;
      }

      case 'SPLINE': {
        const deg = num(71, 3);
        const pts = ctrlPts.length >= 2 ? evaluateBSpline(ctrlPts, deg) : fitPts.length >= 2 ? fitPts : [];
        if (pts.length >= 2) {
          targetEntities.push({
            id: createEntityId(),
            type: 'SPLINE',
            layer,
            colorIndex,
            hexColor,
            lineType: cleanLt,
            dashPattern,
            lineWidth,
            points: pts,
            closed: (num(70) & 1) === 1,
          });
        }
        break;
      }

      case 'TEXT':
      case 'ATTRIB':
      case 'ATTDEF': {
        if ((type === 'ATTRIB' || type === 'ATTDEF') && (num(70) & 1) === 1) break;
        const rawTxt =
          type === 'ATTDEF'
            ? (props[1] ? props[1].join('') : '') || str(2)
            : (props[3] ? props[3].join('') : '') + (props[1] ? props[1].join('') : '');
        if (rawTxt) {
          const halign = num(72, 0);
          const valign = num(type === 'TEXT' ? 73 : 74, 0);
          const useAlign = halign > 0 || valign > 0;
          const embeddedMText = props[101]?.some(v => v.trim().toUpperCase() === 'EMBEDDED OBJECT') ||
            props[100]?.some(v => v.trim().toUpperCase() === 'ACDBMTEXT');
          const singleAttr = type !== 'TEXT' && !embeddedMText;
          const attrBaseline = singleAttr ? attributeBaseline(halign, valign) : undefined;
          const legacyAlign = !!(props[11] && (Math.abs(num(11)) > 1e-6 || Math.abs(num(21)) > 1e-6));
          const hasAlignPt = singleAttr && halign !== 3 && halign !== 5
            ? [props[11]?.[0], props[21]?.[0]].every(v => !!v?.trim() && Number.isFinite(Number(v)))
            : legacyAlign;
          const x = useAlign && hasAlignPt ? num(11) : num(10);
          const y = useAlign && hasAlignPt ? num(21) : num(20);
          const align = halign === 1 || halign === 4 ? 'center' : halign === 2 ? 'right' : 'left';
          if (type === 'ATTDEF') {
            const isConstant = (num(70) & 2) !== 0;
            const tagKey = str(2).trim().toUpperCase();
            if (activeBlockAttdefs) {
              const tempOut: CadEntity[] = [];
              const fontName = str(7, 'STANDARD') ? styleFonts.get(str(7, 'STANDARD').toUpperCase()) : undefined;
              const decoded = decodeCadText(rawTxt, { fontName, styleName: str(7, 'STANDARD'), mode: 'auto' });
              if (decoded.text) {
                tempOut.push({
                  id: createEntityId(),
                  type: 'TEXT',
                  layer,
                  colorIndex,
                  hexColor,
                  x: ocsFlip ? -x : x,
                  y,
                  text: decoded.text,
                  rawText: rawTxt,
                  fontName,
                  styleName: str(7, 'STANDARD'),
                  fontFamily: decoded.fontFamily,
                  bold: decoded.bold,
                  italic: decoded.italic,
                  height: Math.max(0.5, num(40, 2.5)),
                  rotation: (num(50) * Math.PI) / 180,
                  align,
                  ...(attrBaseline ? { attrBaseline } : {}),
                });
                activeBlockAttdefs.push({ tag: tagKey, isConstant, entity: tempOut[0] });
              }
            } else if (isConstant) {
              pushDecodedText(rawTxt, ocsFlip ? -x : x, y, num(40, 2.5), (num(50) * Math.PI) / 180, align, str(7, 'STANDARD'), attrBaseline);
            }
          } else {
            pushDecodedText(rawTxt, ocsFlip ? -x : x, y, num(40, 2.5), (num(50) * Math.PI) / 180, align, str(7, 'STANDARD'), attrBaseline);
          }
        }
        break;
      }

      case 'TOLERANCE': {
        const rawTxt = str(1);
        if (rawTxt) {
          pushDecodedText(rawTxt.replace(/%%v/gi, ' | '), num(10), num(20), num(40, 2.5), 0, 'left', str(3, 'STANDARD'));
        }
        break;
      }

      case 'MTEXT': {
        const full = (props[3] ? props[3].join('') : '') + (props[1] ? props[1].join('') : '');
        if (full) {
          let rot = (num(50) * Math.PI) / 180;
          if (!props[50] && (props[11] || props[21])) {
            rot = Math.atan2(num(21), num(11));
          }
          const ap = num(71, 1);
          const align = ap === 2 || ap === 5 || ap === 8 ? 'center' : ap === 3 || ap === 6 || ap === 9 ? 'right' : 'left';
          const previous = targetEntities.length;
          pushDecodedText(full, num(10), num(20), num(40, 2.5), rot, align, str(7, 'STANDARD'));
          const entity = targetEntities[previous];
          if (handle && entity?.type === 'TEXT') mtextByHandle.set(handle, {
            entity, attachment: ap, width: num(41), spacing: num(44, 1),
          });
        }
        break;
      }

      case 'SOLID':
      case 'TRACE':
      case '3DFACE': {
        const pts: Point2D[] = [
          { x: num(10), y: num(20) },
          { x: num(11), y: num(21) },
          { x: num(12), y: num(22) },
        ];
        if (props[13] && props[23]) {
          if (type === 'SOLID' || type === 'TRACE') pts.splice(2, 0, { x: num(13), y: num(23) });
          else pts.push({ x: num(13), y: num(23) });
        }
        targetEntities.push({ id: createEntityId(), type: 'SOLID', layer, colorIndex, hexColor, points: pts });
        break;
      }

      case 'WIPEOUT': {
        const xs = props[14] || [];
        const ys = props[24] || [];
        const px0 = num(10), py0 = num(20);
        const ux = num(11), uy = num(21);
        const vx = num(12), vy = num(22);
        const w = num(13, 1), h = num(23, 1);
        const count = Math.min(xs.length, ys.length);
        if (count >= 2) {
          const rawB: Point2D[] = [];
          for (let k = 0; k < count; k++) {
            rawB.push({ x: parseFloat(xs[k]) || 0, y: parseFloat(ys[k]) || 0 });
          }
          const bVerts =
            rawB.length === 2
              ? [
                  { x: rawB[0].x, y: rawB[0].y },
                  { x: rawB[1].x, y: rawB[0].y },
                  { x: rawB[1].x, y: rawB[1].y },
                  { x: rawB[0].x, y: rawB[1].y },
                ]
              : rawB;
          let maxAbs = 0;
          for (const v of bVerts) maxAbs = Math.max(maxAbs, Math.abs(v.x), Math.abs(v.y));
          const isNorm = maxAbs <= 1.01;
          const pts: PolyVertex[] = bVerts.map((v) => {
            const uCoord = isNorm ? (v.x + 0.5) * w : v.x + 0.5;
            const vCoord = isNorm ? (0.5 - v.y) * h : h - 0.5 - v.y;
            return {
              x: px0 + uCoord * ux + vCoord * vx,
              y: py0 + uCoord * uy + vCoord * vy,
            };
          });
          targetEntities.push({ id: createEntityId(), type: 'WIPEOUT', layer, colorIndex, hexColor, points: pts });
        }
        break;
      }

      case 'IMAGE': {
        const px0 = num(10), py0 = num(20);
        const ux = num(11), uy = num(21);
        const vx = num(12), vy = num(22);
        const w = num(13, 0), h = num(23, 0);
        if (w > 0 && h > 0) {
          targetEntities.push({
            id: createEntityId(),
            type: 'LWPOLYLINE',
            layer,
            colorIndex,
            hexColor,
            lineType: cleanLt || 'DASHED',
            points: [
              { x: px0, y: py0 },
              { x: px0 + ux * w, y: py0 + uy * w },
              { x: px0 + ux * w + vx * h, y: py0 + uy * w + vy * h },
              { x: px0 + vx * h, y: py0 + vy * h },
            ],
            closed: true,
            imageRef: { definitionHandle: str(340).trim().toUpperCase() || undefined },
          });
        }
        break;
      }

      case 'POINT':
        targetEntities.push({ id: createEntityId(), type: 'POINT', layer, colorIndex, hexColor, x: num(10), y: num(20) });
        break;

      case 'INSERT': {
        const bname = str(2);
        const hasAttribsFollow = num(66, 0) === 1;
        const attachedAttribs: CadEntity[] = [];
        const attachedTags = new Set<string>();

        // Consume following ATTRIB..SEQEND entities directly into this INSERT so they share blockGroupId & insertLayers!
        if (hasAttribsFollow) {
          while (i < len) {
            const nextTag = pairs[i].code === 0 ? pairs[i].value.toUpperCase() : '';
            if (nextTag === 'ATTRIB') {
              // Capture tag (code 2) before delegating to parseEntityAt
              let scan = i + 1;
              while (scan < len && pairs[scan].code !== 0) {
                if (pairs[scan].code === 2) {
                  const t = pairs[scan].value.trim().toUpperCase();
                  if (t) attachedTags.add(t);
                }
                scan++;
              }
              const subInserts: RawInsert[] = [];
              i = parseEntityAt(i, attachedAttribs, subInserts, null, null, blockMap);
            } else if (nextTag === 'SEQEND') {
              i++;
              while (i < len && pairs[i].code !== 0) i++;
              break;
            } else {
              break;
            }
          }
        }

        if (bname) {
          const cols = Math.max(1, Math.min(num(70, 1), 50));
          const rows = Math.max(1, Math.min(num(71, 1), 50));
          const colSp = num(44, 0);
          const rowSp = num(45, 0);
          const rotRad = (num(50) * Math.PI) / 180;
          const cosR = Math.cos(rotRad);
          const sinR = Math.sin(rotRad);
          const bx = num(10);
          const by = num(20);
          for (let r = 0; r < rows; r++) {
            for (let c = 0; c < cols; c++) {
              const dx = c * colSp;
              const dy = r * rowSp;
              targetInserts.push({
                handle,
                xdictHandle,
                blockName: bname,
                x: bx + dx * cosR - dy * sinR,
                y: by + dx * sinR + dy * cosR,
                sx: num(41, 1) || 1,
                sy: num(42, 1) || 1,
                rotation: rotRad,
                extrusionZ,
                layer,
                colorIndex,
                hexColor,
                lineType: cleanLt,
                dashPattern,
                attribs: r === 0 && c === 0 && attachedAttribs.length > 0 ? attachedAttribs : undefined,
                attribTags: attachedTags.size > 0 ? attachedTags : undefined,
              });
            }
          }
        }
        break;
      }

      case 'LEADER':
      case 'MULTILEADER':
      case 'MLEADER': {
        if (type === 'LEADER' && num(73, 3) === 0) {
          const reference = str(340).trim().toUpperCase();
          if (reference) leaderMTextHandles.add(reference);
        }
        const scoped = type === 'LEADER' ? undefined : readDxfMLeader(pairs, entityDataStart, i);
        if (scoped) {
          for (let branch = 0; branch < scoped.branches.length; branch++) {
            const points = scoped.branches[branch];
            targetEntities.push({
              id: createEntityId(), type: 'LWPOLYLINE', layer, colorIndex, hexColor,
              lineType: cleanLt, dashPattern, lineWidth, points, closed: false,
            });
            deferredMLeaderHeads.push(() => {
              const sizeStyle = scoped.mleaderStyleHandle ? leaderMStyles.get(scoped.mleaderStyleHandle) : undefined;
              const lineIndex = scoped.branchIndices[branch];
              if (scoped.hiddenLeaders || sizeStyle?.hidden ||
                  (lineIndex === undefined && scoped.arrowOverrides.size > 0)) return;
              const override = lineIndex === undefined ? undefined : scoped.arrowOverrides.get(lineIndex);
              const ref = override ?? (isClosedFilledLeaderArrow(scoped.arrowRef) && sizeStyle?.ref
                ? sizeStyle.ref : scoped.arrowRef ?? sizeStyle?.ref);
              const arrow = standardLeaderArrow(points, scoped.arrowSize ?? sizeStyle?.size ?? 0,
                blockHandleToName.get(String(ref ?? '').trim().toUpperCase()) ?? ref);
              if (arrow) targetEntities.push({ id:createEntityId(), type:'SOLID', layer, colorIndex, hexColor, points:arrow, leaderArrowhead:true, ...(entAlpha === undefined ? {} : {alpha:entAlpha}) });
            });
          }
          if (scoped.raw && scoped.anchor) {
            pushDecodedText(scoped.raw, scoped.anchor.x, scoped.anchor.y,
              scoped.height, scoped.rotation, scoped.align,
              styleHandleToName.get(scoped.styleHandle?.toUpperCase() || ''),
              undefined, { attachment: scoped.attachment, width: scoped.width, spacing: scoped.spacing });
          }
          break;
        }
        const xs = props[10] || [];
        const ys = props[20] || [];
        const count = Math.min(xs.length, ys.length);
        if (count >= 2) {
          const pts: PolyVertex[] = [];
          for (let k = 0; k < count; k++) pts.push({ x: parseFloat(xs[k]) || 0, y: parseFloat(ys[k]) || 0 });
          targetEntities.push({
            id: createEntityId(),
            type: 'LWPOLYLINE',
            layer,
            colorIndex,
            hexColor,
            lineType: cleanLt,
            dashPattern,
            lineWidth,
            points: pts,
            closed: false,
          });
          if (type === 'LEADER' && num(71) === 1 && [xs[0],xs[1],ys[0],ys[1]].every(v=>!!v?.trim() && Number.isFinite(Number(v)))) {
            const style = leaderDimStyles.get(str(3).trim().toUpperCase());
            const own = readLeaderDimOverride(pairs, entityDataStart, i);
            const scale = own.scale ?? style?.scale ?? drawingDimScale;
            const size = (own.size ?? style?.size ?? drawingArrowSize) * (scale && scale > 0 ? scale : 1);
            const ref = own.ref ?? style?.ref ?? drawingArrowRef;
            const arrow = (own.tick ?? style?.tick ?? drawingTickSize) > 0
              ? undefined : standardLeaderArrow(pts, size, blockHandleToName.get(String(ref ?? '').trim().toUpperCase()) ?? ref);
            if (arrow) targetEntities.push({ id:createEntityId(), type:'SOLID', layer, colorIndex, hexColor, points:arrow, leaderArrowhead:true });
          }
        }
        if (type !== 'LEADER') {
          const mtxt = str(304);
          if (mtxt) {
            const tx = props[12] ? num(12) : num(10);
            const ty = props[22] ? num(22) : num(20);
            pushDecodedText(mtxt, tx, ty, num(41, num(40, 2.5)), 0, 'left');
          }
        }
        break;
      }

      case 'VIEWPORT': {
        const vpId = num(69, 0);
        const status = num(68, 1);
        const w = Math.abs(num(40, 0));
        const h = Math.abs(num(41, 0));
        const vh = Math.abs(num(45, 0));
        if (vpId >= 2 && status > 0 && w > 0 && h > 0 && vh > 0) {
          const vpList = paperSpace ? paperViewports : activeBlockViewports;
          if (vpList) {
            const vpFrozen = new Set<string>();
            for (const hVal of [...(props[331] || []), ...(props[341] || [])]) {
              const ln = layerHandleToName.get(hVal.toUpperCase());
              if (ln) vpFrozen.add(ln);
            }
            for (const ln of props[1003] || []) {
              if (ln) vpFrozen.add(ln);
            }
            vpList.push({
              id: createEntityId(),
              centerX: num(10),
              centerY: num(20),
              width: w,
              height: h,
              viewCenterX: num(17) + num(12),
              viewCenterY: num(27) + num(22),
              viewHeight: vh,
              twistAngle: (num(51) * Math.PI) / 180,
              layer,
              frozenLayers: vpFrozen.size > 0 ? Array.from(vpFrozen) : undefined,
            });
          }
        }
        break;
      }

      case 'DIMENSION': {
        const dimBlock = str(2);
        const dimTypeCode = num(70, 0) & 0x0f;
        const p1 = { x: num(13), y: num(23) };
        const p2 = { x: num(14), y: num(24) };
        const defPt = { x: num(10), y: num(20) };
        const textPt = props[11] && props[21] ? { x: num(11), y: num(21) } : defPt;
        const rawOverride = str(1);
        const decodedOverride = rawOverride && rawOverride !== '<>' ? cleanMText(rawOverride) : undefined;

        const existingDimBlock = dimBlock
          ? blockMap.get(dimBlock) || blockMap.get(dimBlock.toUpperCase())
          : undefined;
        if (dimBlock && existingDimBlock && existingDimBlock.entities.length > 0) {
          const dist = Math.hypot(p2.x - p1.x, p2.y - p1.y);
          const measured = num(42, dist) || dist;
          targetInserts.push({
            blockName: dimBlock,
            x: 0,
            y: 0,
            sx: 1,
            sy: 1,
            rotation: 0,
            layer,
            colorIndex,
            dimGroupMeta: { value: measured, text: decodedOverride, dimType: 'DIMENSION' },
          });
        } else {
          const dist = Math.hypot(p2.x - p1.x, p2.y - p1.y);
          const measured = num(42, dist) || dist;
          let dimKind: DimensionEntity['dimType'] = 'aligned';
          let orientation: DimensionEntity['orientation'] = 'aligned';
          if (dimTypeCode === 0) {
            dimKind = 'linear';
            const rotDeg = Math.abs(num(50, 0)) % 180;
            orientation = rotDeg > 45 && rotDeg < 135 ? 'vertical' : 'horizontal';
          } else if (dimTypeCode === 3) {
            dimKind = 'diameter';
          } else if (dimTypeCode === 4) {
            dimKind = 'radius';
          } else if (dimTypeCode === 2 || dimTypeCode === 5) {
            dimKind = 'angular';
          }

          targetEntities.push({
            id: createEntityId(),
            type: 'DIMENSION',
            layer,
            colorIndex: colorIndex ?? 2,
            dimType: dimKind,
            orientation,
            p1: dimKind === 'radius' || dimKind === 'diameter' ? defPt : p1,
            p2: dimKind === 'radius' || dimKind === 'diameter' ? { x: num(15, p2.x), y: num(25, p2.y) } : p2,
            textPos: textPt,
            value: measured,
            overrideText: decodedOverride,
            rawOverrideText: rawOverride && rawOverride !== '<>' ? rawOverride : undefined,
          });
        }
        break;
      }
    }
    if (entAlpha !== undefined) {
      for (let k = __alphaStart; k < targetEntities.length; k++) {
        if (targetEntities[k].alpha === undefined) targetEntities[k].alpha = entAlpha;
      }
    }
    return i;
  };

  const paperViewports: import('./types').CadViewport[] = [];
  let activeBlockViewports: import('./types').CadViewport[] | null = null;
  let activeBlockAttdefs: ParsedAttdef[] | null = null;
  const blockHandleToName = new Map<string, string>();
  const modelViewEntries:Parameters<typeof sourceModelView>[0][number][]=[];
  const rawDxfLayouts: { name: string; tabOrder: number; blockHandle: string }[] = [];
  const rawDicts: { handle: string; ownerHandle: string; entries: Record<string, string> }[] = [];
  const rawFilters: { handle: string; ownerHandle: string; data: Record<string, unknown> }[] = [];
  const rawXrecords: { handle: string; ownerHandle: string; data: Array<{ code: number; value: unknown }> }[] = [];

  while (idx < len) {
    if (pairs[idx].code === 0 && pairs[idx].value.toUpperCase() === 'SECTION') {
      idx++;
      if (idx >= len) break;
      const sectionName = pairs[idx].value.toUpperCase();
      idx++;

      if (sectionName === 'HEADER') {
        while (idx < len && !(pairs[idx].code === 0 && pairs[idx].value.toUpperCase() === 'ENDSEC')) {
          if (pairs[idx].code === 9) {
            const varName = pairs[idx].value.toUpperCase();
            idx++;
            if (idx < len && pairs[idx].code !== 9 && pairs[idx].code !== 0) {
              if (varName === '$INSUNITS') insunits = parseInt(pairs[idx].value, 10) || 4;
              if (varName === '$ACADVER') version = pairs[idx].value;
              if (varName === '$DIMASZ' && pairs[idx].code === 40) drawingArrowSize = Number(pairs[idx].value);
              if (varName === '$DIMSCALE' && pairs[idx].code === 40) drawingDimScale = Number(pairs[idx].value);
              if (varName === '$DIMLDRBLK') drawingArrowRef = pairs[idx].value;
              if (varName === '$DIMTSZ' && pairs[idx].code === 40) drawingTickSize = Number(pairs[idx].value);
              idx++;
            }
          } else {
            idx++;
          }
        }
      } else if (sectionName === 'TABLES') {
        while (idx < len && !(pairs[idx].code === 0 && pairs[idx].value.toUpperCase() === 'ENDSEC')) {
          const tag = pairs[idx].code === 0 ? pairs[idx].value.toUpperCase() : '';
          if (tag === 'VPORT') {
            idx++;
            const fields=new Map<number,string>();
            while(idx<len&&pairs[idx].code!==0){fields.set(pairs[idx].code,pairs[idx].value);idx++;}
            const n=(code:number,fallback?:number)=>fields.has(code)?Number(fields.get(code)):fallback;
            if(fields.get(2)?.trim().toUpperCase()==='*ACTIVE')modelViewEntries.push({
              name:fields.get(2),center:{x:n(12),y:n(22)},viewTarget:{x:n(17,0),y:n(27,0),z:n(37,0)},
              viewDirectionFromTarget:{x:n(16),y:n(26),z:n(36)},viewHeight:n(45,n(40)),aspectRatio:n(41),
              viewTwistAngle:(n(51,0)??0)*Math.PI/180,viewMode:n(71,0),
              lowerLeftCorner:{x:n(10,0),y:n(20,0)},upperRightCorner:{x:n(11,1),y:n(21,1)},
            });
          } else if (tag === 'DIMSTYLE') {
            idx++;
            let name = '';
            const style: {size?:number;scale?:number;ref?:string;tick?:number} = {};
            while (idx < len && pairs[idx].code !== 0) {
              const { code, value } = pairs[idx++];
              if (code === 2) name = value.trim().toUpperCase();
              else if (code === 40) style.scale = Number(value);
              else if (code === 41) style.size = Number(value);
              else if (code === 142) style.tick = Number(value);
              else if (code === 341) style.ref = value;
            }
            if (name) leaderDimStyles.set(name,style);
          } else if (tag === 'LTYPE') {
            idx++;
            let ltName = '';
            const pat: number[] = [];
            while (idx < len && pairs[idx].code !== 0) {
              const { code, value } = pairs[idx];
              if (code === 2) ltName = value;
              else if (code === 49) pat.push(parseFloat(value) || 0);
              idx++;
            }
            if (ltName) {
              const dash = ltypePatternToScreenDash(pat);
              if (dash) ltypeDashes.set(ltName.toUpperCase(), dash);
            }
          } else if (tag === 'LAYER') {
            idx++;
            let lHandle = '';
            let name = '';
            let color = 7;
            let flags = 0;
            let ltype = 'CONTINUOUS';
            let layerHex: string | undefined;
            let layerLw: number | undefined;
            let layerAlpha: number | undefined;
            while (idx < len && pairs[idx].code !== 0) {
              const { code, value } = pairs[idx];
              if (code === 5 && !lHandle) lHandle = value.toUpperCase();
              else if (code === 2) name = value;
              else if (code === 62) color = parseInt(value, 10) || 7;
              else if (code === 70) flags = parseInt(value, 10) || 0;
              else if (code === 6) ltype = value || 'CONTINUOUS';
              else if (code === 420) layerHex = int24ToHex(parseInt(value, 10));
              else if (code === 370) layerLw = dxfLineWeightToPx(parseInt(value, 10));
              else if (code === 440 || code === 1071) layerAlpha = dxfTransparencyToAlpha(parseInt(value, 10)) ?? layerAlpha;
              idx++;
            }
            if (name) {
              if (lHandle) layerHandleToName.set(lHandle, name);
              const isOff = color < 0;
              const isFrozen = (flags & 1) !== 0;
              layersMap.set(name, {
                name,
                handle: lHandle || undefined,
                colorIndex: Math.abs(color) || 7,
                hexColor: layerHex,
                visible: !isOff && !isFrozen,
                off: isOff,
                frozen: isFrozen,
                locked: (flags & 4) === 4,
                lineType: ltype,
                dashPattern: ltypeDashes.get(ltype.toUpperCase()),
                lineWidth: layerLw,
                alpha: layerAlpha,
              });
            }
          } else if (tag === 'STYLE') {
            idx++;
            let sname = '';
            let styleHandle = '';
            let primaryFont = '';
            let bigFont = '';
            while (idx < len && pairs[idx].code !== 0) {
              const { code, value } = pairs[idx];
              if (code === 2) sname = value;
              else if (code === 5) styleHandle = value.toUpperCase();
              else if (code === 3) primaryFont = value;
              else if (code === 4) bigFont = value;
              idx++;
            }
            if (sname && (primaryFont || bigFont)) {
              styleFonts.set(sname.toUpperCase(), primaryFont || bigFont);
              if (styleHandle) styleHandleToName.set(styleHandle, sname);
            }
          } else if (tag === 'BLOCK_RECORD') {
            idx++;
            let handle = '';
            let bname = '';
            while (idx < len && pairs[idx].code !== 0) {
              if (pairs[idx].code === 5) handle = pairs[idx].value.toUpperCase();
              else if (pairs[idx].code === 2) bname = pairs[idx].value;
              idx++;
            }
            if (handle && bname) blockHandleToName.set(handle, bname);
          } else {
            idx++;
          }
        }
      } else if (sectionName === 'BLOCKS') {
        while (idx < len && !(pairs[idx].code === 0 && pairs[idx].value.toUpperCase() === 'ENDSEC')) {
          if (pairs[idx].code === 0 && pairs[idx].value.toUpperCase() === 'BLOCK') {
            idx++;
            let bname = '';
            let bx = 0, by = 0;
            while (idx < len && pairs[idx].code !== 0) {
              const { code, value } = pairs[idx];
              if (code === 2 || code === 3) bname = bname || value;
              else if (code === 10) bx = parseFloat(value) || 0;
              else if (code === 20) by = parseFloat(value) || 0;
              idx++;
            }
            const blk: ParsedBlock = { name: bname, baseX: bx, baseY: by, entities: [], attdefs: [], inserts: [], viewports: [] };
            activeBlockViewports = blk.viewports;
            activeBlockAttdefs = blk.attdefs;
            while (idx < len && !(pairs[idx].code === 0 && pairs[idx].value.toUpperCase() === 'ENDBLK')) {
              if (pairs[idx].code === 0) {
                idx = parseEntityAt(idx, blk.entities, blk.inserts, null, null, blocks);
              } else {
                idx++;
              }
            }
            activeBlockViewports = null;
            activeBlockAttdefs = null;
            if (bname) {
              blocks.set(bname, blk);
              blocks.set(bname.toUpperCase(), blk);
            }
            if (idx < len) idx++;
          } else {
            idx++;
          }
        }
      } else if (sectionName === 'ENTITIES') {
        activeBlockViewports = null;
        activeBlockAttdefs = null;
        while (idx < len && !(pairs[idx].code === 0 && pairs[idx].value.toUpperCase() === 'ENDSEC')) {
          if (pairs[idx].code === 0) {
            idx = parseEntityAt(idx, modelEntities, modelInserts, paperEntities, paperInserts, blocks);
          } else {
            idx++;
          }
        }
      } else if (sectionName === 'OBJECTS') {
        while (idx < len && !(pairs[idx].code === 0 && pairs[idx].value.toUpperCase() === 'ENDSEC')) {
          if (pairs[idx].code === 0 && pairs[idx].value.toUpperCase() === 'LAYOUT') {
            idx++;
            let inLayoutSub = false;
            let lname = '';
            let tabOrder = 0;
            let blockHandle = '';
            while (idx < len && pairs[idx].code !== 0) {
              const { code, value } = pairs[idx];
              if (code === 100 && value === 'AcDbLayout') inLayoutSub = true;
              else if (inLayoutSub) {
                if (code === 1 && !lname) lname = value;
                else if (code === 71) tabOrder = parseInt(value, 10) || 0;
                else if (code === 330 && !blockHandle) blockHandle = value.toUpperCase();
              }
              idx++;
            }
            if (lname) rawDxfLayouts.push({ name: lname, tabOrder, blockHandle });
          } else if (pairs[idx].code === 0 && pairs[idx].value.toUpperCase() === 'MLEADERSTYLE') {
            idx++;
            let handle = '';
            const style: {size?:number;ref?:string;hidden?:boolean} = {};
            while (idx < len && pairs[idx].code !== 0) {
              const { code, value } = pairs[idx++];
              if (code === 5) handle = value.trim().toUpperCase();
              else if (code === 44) style.size = Number(value);
              else if (code === 341) style.ref = value;
              else if (code === 173) style.hidden = value.trim() === '0';
            }
            if (handle) leaderMStyles.set(handle, style);
          } else if (pairs[idx].code === 0 && pairs[idx].value.toUpperCase() === 'IMAGEDEF') {
            const first = ++idx;
            while (idx < len && pairs[idx].code !== 0) idx++;
            let handle = '';
            let label: string | undefined;
            for (let j = first; j < idx; j++) {
              if (pairs[j].code === 5 && !handle) handle = pairs[j].value.trim().toUpperCase();
              if (pairs[j].code === 1 && !label) label = imageReferenceLabel(pairs[j].value);
            }
            if (handle && label && !rasterDefs.has(handle)) rasterDefs.set(handle, label);
          } else if (pairs[idx].code === 0 && pairs[idx].value.toUpperCase() === 'DICTIONARY') {
            idx++;
            let h = '';
            let owner = '';
            let pendingKey = '';
            const entries: Record<string, string> = {};
            while (idx < len && pairs[idx].code !== 0) {
              const { code, value } = pairs[idx];
              if (code === 5) h = value.toUpperCase();
              else if (code === 330 && !owner) owner = value.toUpperCase();
              else if (code === 3) pendingKey = value;
              else if ((code === 350 || code === 360) && pendingKey) {
                entries[pendingKey] = value.toUpperCase();
                pendingKey = '';
              }
              idx++;
            }
            if (h) rawDicts.push({ handle: h, ownerHandle: owner, entries });
          } else if (pairs[idx].code === 0 && pairs[idx].value.toUpperCase() === 'SPATIAL_FILTER') {
            idx++;
            let h = '';
            let owner = '';
            const verts: Point2D[] = [];
            let curX: number | null = null;
            let enabled = true;
            let ox = 0, oy = 0;
            let ez = 1;
            const mats: number[] = [];
            while (idx < len && pairs[idx].code !== 0) {
              const { code, value } = pairs[idx];
              if (code === 5) h = value.toUpperCase();
              else if (code === 330 && !owner) owner = value.toUpperCase();
              else if (code === 10) curX = parseFloat(value) || 0;
              else if (code === 20 && curX !== null) {
                verts.push({ x: curX, y: parseFloat(value) || 0 });
                curX = null;
              } else if (code === 71) enabled = value.trim() !== '0';
              else if (code === 11) ox = parseFloat(value) || 0;
              else if (code === 21) oy = parseFloat(value) || 0;
              else if (code === 230) ez = parseFloat(value) || 1;
              else if (code === 40) mats.push(parseFloat(value) || 0);
              idx++;
            }
            if (h && verts.length >= 2) {
              rawFilters.push({
                handle: h,
                ownerHandle: owner,
                data: {
                  handle: h,
                  ownerHandle: owner,
                  vertices: verts,
                  clipBoundaryVisible: enabled,
                  origin: { x: ox, y: oy, z: 0 },
                  extrusionDirection: { x: 0, y: 0, z: ez },
                  invertBlockMatrix: mats.length >= 12 ? mats.slice(0, 12) : undefined,
                  matrix: mats.length >= 24 ? mats.slice(12, 24) : undefined,
                },
              });
            }
          } else if (pairs[idx].code === 0 && pairs[idx].value.toUpperCase() === 'XRECORD') {
            idx++;
            let h = '';
            let owner = '';
            let inv = false;
            while (idx < len && pairs[idx].code !== 0) {
              const { code, value } = pairs[idx];
              if (code === 5) h = value.toUpperCase();
              else if (code === 330 && !owner) owner = value.toUpperCase();
              else if (code === 290 && (value.trim() === '1' || value.trim().toLowerCase() === 'true')) inv = true;
              idx++;
            }
            if (h) rawXrecords.push({ handle: h, ownerHandle: owner, data: inv ? [{ code: 290, value: 1 }] : [] });
          } else {
            idx++;
          }
        }
      } else {
        while (idx < len && !(pairs[idx].code === 0 && pairs[idx].value.toUpperCase() === 'ENDSEC')) {
          idx++;
        }
      }
    } else {
      idx++;
    }
  }

  const attachImageLabels = (entities: CadEntity[]) => {
    for (const e of entities) {
      const ref = e.type === 'LWPOLYLINE' ? e.imageRef : undefined;
      if (ref?.definitionHandle) {
        const name = rasterDefs.get(ref.definitionHandle);
        if (name) ref.fileName = name;
      }
    }
  };
  if (rasterDefs.size) {
    attachImageLabels(modelEntities);
    attachImageLabels(paperEntities);
    for (const block of blocks.values()) attachImageLabels(block.entities);
  }

  for (const handle of leaderMTextHandles) {
    const annotation = mtextByHandle.get(handle);
    if (!annotation) continue;
    const { entity, ...layout } = annotation;
    entity.annotationLayout = layout;
  }
  for (const addArrow of deferredMLeaderHeads) addArrow();
  const xclipLookup: DxfXClipLookup = rawFilters.length
    ? buildXClipMapsFromObjects({ DICTIONARY: rawDicts, SPATIAL_FILTER: rawFilters.map((f) => f.data), XRECORD: rawXrecords })
    : { dictXClipMap: new Map(), insertXClipMap: new Map() };
  expandInserts(blocks, modelInserts, modelEntities, 0, xclipLookup, IDENTITY_MAT2D, layersMap);
  expandInserts(blocks, paperInserts, paperEntities, 0, xclipLookup, IDENTITY_MAT2D, layersMap);

  // Build complete Named Layouts array
  const layouts: import('./types').CadLayout[] = [
    { name: 'Model', isModel: true, tabOrder: 0, entities: modelEntities, viewports: [] },
  ];

  const addedBlocks = new Set<string>();
  const sortedLayouts = [...rawDxfLayouts].sort((a, b) => a.tabOrder - b.tabOrder);
  for (const lo of sortedLayouts) {
    if (lo.name.toUpperCase() === 'MODEL') continue;
    const bname = blockHandleToName.get(lo.blockHandle);
    const blk = bname ? blocks.get(bname) || blocks.get(bname.toUpperCase()) : undefined;
    const ents: CadEntity[] = [];
    const vps: import('./types').CadViewport[] = [];
    if (blk) {
      addedBlocks.add(blk.name.toUpperCase());
      ents.push(...blk.entities);
      expandInserts(blocks, blk.inserts, ents, 0, xclipLookup, IDENTITY_MAT2D, layersMap);
      vps.push(...blk.viewports);
      if (ents.length === 0 && vps.length === 0 && blk.name.toUpperCase() === '*PAPER_SPACE') {
        ents.push(...paperEntities);
        vps.push(...paperViewports);
      }
    }
    if (ents.length > 0 || vps.length > 0) {
      layouts.push({ name: lo.name, isModel: false, tabOrder: lo.tabOrder || layouts.length, entities: ents, viewports: vps });
    }
  }

  if (layouts.length === 1 && (paperEntities.length > 0 || paperViewports.length > 0)) {
    layouts.push({
      name: 'Layout1',
      isModel: false,
      tabOrder: 1,
      entities: paperEntities,
      viewports: paperViewports,
    });
  }

  const defaultLayout =
    modelEntities.length > 0
      ? layouts[0]
      : layouts.find((l) => l.entities.length > 0 || l.viewports.length > 0) || layouts[0];

  const savedModelView=sourceModelView(modelViewEntries);
  return {
    name: fileName,
    sourceFormat: 'dxf',
    ...(savedModelView?{sourceModelView:savedModelView}:{}),
    ...(unsupportedOleFrames ? { unsupportedOleFrames } : {}),
    version,
    layers: Array.from(layersMap.values()),
    entities: defaultLayout.entities,
    layouts,
    activeLayoutName: defaultLayout.name,
    fontEncoding: 'auto',
    dimSettings: {
      unit: insunitsToUnit(insunits),
      scaleFactor: 1,
      precision: insunits === 4 ? 0 : 2,
      textHeight: 0,
      colorIndex: 2,
      arrowStyle: 'tick',
    },
  };
}
