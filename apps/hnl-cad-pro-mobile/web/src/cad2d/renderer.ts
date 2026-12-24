import { plotHatchPattern, type HatchBudget } from './hatchPattern';
import { aciToHex, adaptHexForTheme } from './aciColors';
import { bulgeToArc, dist2D, entityBounds, formatDimValue, isEntityVisibleOnLayers, polygonAreaAndPerimeter } from './geometry';
import { getSpatialIndex } from './spatialIndex';
import {
  CadDocument,
  CadEntity,
  CadLayer,
  DimensionEntity,
  Point2D,
  SnapResult,
  ToolId,
} from './types';
import { resolveCanvasFontFamily } from './vietnameseFonts';

export interface Camera2D {
  offsetX: number; // screen px of world (0,0)
  offsetY: number;
  zoom: number; // px per world unit
}

export interface RenderOverlayState {
  selectedIds: Set<string>;
  activeTool: ToolId;
  draftPoints: Point2D[];
  cursorWorld: Point2D | null;
  snap: SnapResult | null;
  parkedCrosshair?: boolean;
  lightTheme: boolean;
  showGrid: boolean;
  hideHatches?: boolean; // view only, never modifies document/layer state
  showLoupe: boolean;
  touchScreenPos: Point2D | null;
  measurePoints: Point2D[];
  marqueeBox: { start: Point2D; end: Point2D } | null;
  highlightEntityId?: string | null;
  snapLabelMap: Record<string, string>;
  isInteracting?: boolean;
  canvasWidth?: number;
  canvasHeight?: number;
}

interface CullRect {
  minX: number;
  minY: number;
  maxX: number;
  maxY: number;
}

export function worldToScreen(pt: Point2D, cam: Camera2D): Point2D {
  return {
    x: cam.offsetX + pt.x * cam.zoom,
    y: cam.offsetY - pt.y * cam.zoom,
  };
}

export function screenToWorld(pt: Point2D, cam: Camera2D): Point2D {
  return {
    x: (pt.x - cam.offsetX) / cam.zoom,
    y: (cam.offsetY - pt.y) / cam.zoom,
  };
}

export function computeNiceGridStep(zoom: number): number {
  const targetWorld = 64 / Math.max(zoom, 1e-9);
  const mag = Math.pow(10, Math.floor(Math.log10(targetWorld)));
  const norm = targetWorld / mag;
  if (norm < 1.5) return mag;
  if (norm < 3.5) return mag * 2;
  if (norm < 7.5) return mag * 5;
  return mag * 10;
}

function resolveColor(ent: CadEntity, layerMap: Map<string, CadLayer>, lightTheme: boolean): string {
  if (ent.hexColor) return adaptHexForTheme(ent.hexColor, lightTheme);
  if (ent.colorIndex !== undefined && ent.colorIndex !== 256 && ent.colorIndex !== 0) {
    return aciToHex(ent.colorIndex, lightTheme);
  }
  const layer = layerMap.get(ent.layer);
  if (layer?.hexColor) return adaptHexForTheme(layer.hexColor, lightTheme);
  return aciToHex(layer?.colorIndex ?? 7, lightTheme);
}

function nameToFallbackDash(lineType?: string): number[] {
  const lt = (lineType || 'CONTINUOUS').toUpperCase();
  if (lt === 'CONTINUOUS' || lt === 'SOLID' || lt === 'BYLAYER' || lt === 'BYBLOCK') return [];
  if (lt.includes('PHANTOM') || lt.includes('ISO09')) return [14, 3, 3, 3, 3, 3];
  if (lt.includes('DIVIDE') || lt.includes('ISO05')) return [12, 3, 2, 3, 2, 3];
  if (lt.includes('DASHDOT') || lt.includes('ISO04')) return [10, 4, 2, 4];
  if (lt.includes('CENTER') || lt.includes('ISO08') || lt.includes('TRUC') || lt.includes('TIM')) return [14, 4, 3, 4];
  if (lt.includes('DASH') || lt.includes('HIDDEN') || lt.includes('ISO02') || lt.includes('ISO03') || lt.includes('NETDUT') || lt.includes('KHUAT')) {
    return [8, 5];
  }
  if (lt.includes('DOT') || lt.includes('ISO07') || lt.includes('CHAM')) return [2.5, 4];
  return [];
}

function resolveDashPattern(ent: CadEntity, layerMap: Map<string, CadLayer>): number[] {
  if (ent.dashPattern && ent.dashPattern.length >= 2) return ent.dashPattern;
  if (ent.lineType && ent.lineType.toUpperCase() !== 'BYLAYER') {
    return nameToFallbackDash(ent.lineType);
  }
  const layer = layerMap.get(ent.layer);
  if (layer?.dashPattern && layer.dashPattern.length >= 2) return layer.dashPattern;
  return nameToFallbackDash(layer?.lineType);
}

function resolveLineWidth(
  ent: CadEntity,
  layerMap: Map<string, CadLayer>,
  cam: Camera2D,
  isSelected: boolean,
  isHighlighted: boolean
): number {
  const layer = layerMap.get(ent.layer);
  let base = ent.lineWidth ?? layer?.lineWidth ?? 1.25;
  if (ent.type === 'LWPOLYLINE' && ent.constantWidth && ent.constantWidth > 0) {
    base = Math.max(base, Math.min(28, ent.constantWidth * cam.zoom));
  }
  if (isHighlighted) return Math.max(3, base + 1.4);
  if (isSelected) return Math.max(2.4, base + 1.1);
  return base;
}

function applyClipRegions(
  ctx: CanvasRenderingContext2D,
  clipRegions: NonNullable<CadEntity['clipRegions']>,
  cam: Camera2D,
  canvasW: number,
  canvasH: number
) {
  const ox = cam.offsetX;
  const oy = cam.offsetY;
  const z = cam.zoom;
  for (const reg of clipRegions) {
    if (!reg.polygon || reg.polygon.length < 3) continue;
    ctx.beginPath();
    if (reg.inverted) {
      ctx.rect(-canvasW, -canvasH, canvasW * 3, canvasH * 3);
    }
    ctx.moveTo(ox + reg.polygon[0].x * z, oy - reg.polygon[0].y * z);
    for (let i = 1; i < reg.polygon.length; i++) {
      ctx.lineTo(ox + reg.polygon[i].x * z, oy - reg.polygon[i].y * z);
    }
    ctx.closePath();
    if (reg.inverted) ctx.clip('evenodd');
    else ctx.clip();
  }
}

function drawDimension(
  ctx: CanvasRenderingContext2D,
  dim: DimensionEntity,
  cam: Camera2D,
  doc: CadDocument,
  color: string,
  lightTheme: boolean
) {
  ctx.save();
  ctx.strokeStyle = color;
  ctx.fillStyle = color;
  ctx.lineWidth = 1.25;
  ctx.setLineDash([]);

  const fontSizePx = Math.max(
    11,
    Math.min(22, (dim.textHeight || doc.dimSettings.textHeight || 16 / Math.max(cam.zoom, 0.0001)) * cam.zoom)
  );
  const label =
    dim.overrideText ||
    (dim.dimType === 'radius'
      ? `R${formatDimValue(dim.value, doc.dimSettings)}`
      : dim.dimType === 'diameter'
        ? `Ø${formatDimValue(dim.value, doc.dimSettings)}`
        : dim.dimType === 'angular'
          ? formatDimValue(dim.value, doc.dimSettings, true)
          : formatDimValue(dim.value, doc.dimSettings));

  const drawLabelBox = (sx: number, sy: number, text: string, angleRad = 0) => {
    ctx.save();
    ctx.translate(sx, sy);
    let a = angleRad;
    if (a > Math.PI / 2) a -= Math.PI;
    if (a < -Math.PI / 2) a += Math.PI;
    ctx.rotate(a);
    ctx.font = `600 ${fontSizePx}px "CADSans", ui-monospace, Roboto, sans-serif`;
    const m = ctx.measureText(text);
    const padX = 4;
    const padY = 2;
    ctx.fillStyle = lightTheme ? 'rgba(255,255,255,0.9)' : 'rgba(15,20,27,0.9)';
    ctx.fillRect(-m.width / 2 - padX, -fontSizePx / 2 - padY, m.width + padX * 2, fontSizePx + padY * 2);
    ctx.fillStyle = color;
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    ctx.fillText(text, 0, 0);
    ctx.restore();
  };

  const drawTick = (sx: number, sy: number, dirAngle: number) => {
    const s = 5.5;
    if (doc.dimSettings.arrowStyle === 'tick') {
      ctx.beginPath();
      ctx.moveTo(sx + Math.cos(dirAngle + Math.PI / 4) * s, sy + Math.sin(dirAngle + Math.PI / 4) * s);
      ctx.lineTo(sx - Math.cos(dirAngle + Math.PI / 4) * s, sy - Math.sin(dirAngle + Math.PI / 4) * s);
      ctx.stroke();
    } else {
      ctx.beginPath();
      ctx.moveTo(sx, sy);
      ctx.lineTo(sx + Math.cos(dirAngle + 2.8) * s * 1.5, sy + Math.sin(dirAngle + 2.8) * s * 1.5);
      ctx.lineTo(sx + Math.cos(dirAngle - 2.8) * s * 1.5, sy + Math.sin(dirAngle - 2.8) * s * 1.5);
      ctx.closePath();
      ctx.fill();
    }
  };

  if (dim.dimType === 'radius' || dim.dimType === 'diameter') {
    const sCenter = worldToScreen(dim.p1, cam);
    const sEdge = worldToScreen(dim.p2, cam);
    const sText = worldToScreen(dim.textPos, cam);
    ctx.beginPath();
    if (dim.dimType === 'diameter') {
      ctx.moveTo(2 * sCenter.x - sEdge.x, 2 * sCenter.y - sEdge.y);
      ctx.lineTo(sEdge.x, sEdge.y);
    } else {
      ctx.moveTo(sCenter.x, sCenter.y);
      ctx.lineTo(sEdge.x, sEdge.y);
    }
    ctx.lineTo(sText.x, sText.y);
    ctx.stroke();
    drawTick(sEdge.x, sEdge.y, Math.atan2(sEdge.y - sCenter.y, sEdge.x - sCenter.x));
    ctx.beginPath();
    ctx.moveTo(sCenter.x - 4, sCenter.y);
    ctx.lineTo(sCenter.x + 4, sCenter.y);
    ctx.moveTo(sCenter.x, sCenter.y - 4);
    ctx.lineTo(sCenter.x, sCenter.y + 4);
    ctx.stroke();
    drawLabelBox(sText.x, sText.y - 8, label, 0);
    ctx.restore();
    return;
  }

  if (dim.dimType === 'angular' && dim.p3) {
    const sc = worldToScreen(dim.p1, cam);
    const sa = worldToScreen(dim.p2, cam);
    const sb = worldToScreen(dim.p3, cam);
    const st = worldToScreen(dim.textPos, cam);
    const r = Math.max(18, dist2D(sc, st));
    const a1 = Math.atan2(sa.y - sc.y, sa.x - sc.x);
    const a2 = Math.atan2(sb.y - sc.y, sb.x - sc.x);
    let diff = a2 - a1;
    while (diff > Math.PI) diff -= Math.PI * 2;
    while (diff < -Math.PI) diff += Math.PI * 2;
    ctx.beginPath();
    ctx.moveTo(sc.x, sc.y);
    ctx.lineTo(sc.x + Math.cos(a1) * (r + 10), sc.y + Math.sin(a1) * (r + 10));
    ctx.moveTo(sc.x, sc.y);
    ctx.lineTo(sc.x + Math.cos(a2) * (r + 10), sc.y + Math.sin(a2) * (r + 10));
    ctx.stroke();
    ctx.beginPath();
    ctx.arc(sc.x, sc.y, r, a1, a1 + diff, diff < 0);
    ctx.stroke();
    const midA = a1 + diff / 2;
    drawLabelBox(sc.x + Math.cos(midA) * (r + 14), sc.y + Math.sin(midA) * (r + 14), label, 0);
    ctx.restore();
    return;
  }

  const p1 = dim.p1;
  const p2 = dim.p2;
  let d1: Point2D;
  let d2: Point2D;
  if (dim.dimType === 'linear' && dim.orientation === 'horizontal') {
    d1 = { x: p1.x, y: dim.textPos.y };
    d2 = { x: p2.x, y: dim.textPos.y };
  } else if (dim.dimType === 'linear' && dim.orientation === 'vertical') {
    d1 = { x: dim.textPos.x, y: p1.y };
    d2 = { x: dim.textPos.x, y: p2.y };
  } else {
    const dx = p2.x - p1.x;
    const dy = p2.y - p1.y;
    const len = Math.hypot(dx, dy) || 1;
    const nx = -dy / len;
    const ny = dx / len;
    const offset = (dim.textPos.x - p1.x) * nx + (dim.textPos.y - p1.y) * ny;
    d1 = { x: p1.x + nx * offset, y: p1.y + ny * offset };
    d2 = { x: p2.x + nx * offset, y: p2.y + ny * offset };
  }

  const sp1 = worldToScreen(p1, cam);
  const sp2 = worldToScreen(p2, cam);
  const sd1 = worldToScreen(d1, cam);
  const sd2 = worldToScreen(d2, cam);

  ctx.save();
  ctx.globalAlpha = 0.65;
  ctx.lineWidth = 0.9;
  ctx.beginPath();
  ctx.moveTo(sp1.x, sp1.y);
  ctx.lineTo(sd1.x, sd1.y);
  ctx.moveTo(sp2.x, sp2.y);
  ctx.lineTo(sd2.x, sd2.y);
  ctx.stroke();
  ctx.restore();

  ctx.beginPath();
  ctx.moveTo(sd1.x, sd1.y);
  ctx.lineTo(sd2.x, sd2.y);
  ctx.stroke();

  const screenAngle = Math.atan2(sd2.y - sd1.y, sd2.x - sd1.x);
  drawTick(sd1.x, sd1.y, screenAngle);
  drawTick(sd2.x, sd2.y, screenAngle + Math.PI);
  drawLabelBox((sd1.x + sd2.x) / 2, (sd1.y + sd2.y) / 2, label, screenAngle);
  ctx.restore();
}

function drawSingleEntity(
  ctx: CanvasRenderingContext2D,
  ent: CadEntity,
  cam: Camera2D,
  doc: CadDocument,
  layerMap: Map<string, CadLayer>,
  color: string,
  dashPattern: number[],
  lightTheme: boolean,
  isSelected: boolean,
  isHighlighted: boolean,
  minTextPx: number,
  canvasW: number,
  canvasH: number,
  hatchBudget: HatchBudget = { remaining: 7200 }
) {
  const entLayer = layerMap.get(ent.layer);
  const entAlpha = ent.alpha ?? entLayer?.alpha ?? 1;
  const hasClip = !!(ent.clipRegions && ent.clipRegions.length > 0);
  const needsSave = hasClip || entAlpha < 0.99;
  if (needsSave) {
    ctx.save();
    if (entAlpha < 0.99) ctx.globalAlpha = entAlpha;
    if (hasClip) applyClipRegions(ctx, ent.clipRegions!, cam, canvasW, canvasH);
  }

  ctx.strokeStyle = color;
  ctx.fillStyle = color;
  ctx.lineWidth = resolveLineWidth(ent, layerMap, cam, isSelected, isHighlighted);
  ctx.setLineDash(isSelected ? [8, 5] : dashPattern);

  const ox = cam.offsetX;
  const oy = cam.offsetY;
  const z = cam.zoom;

  switch (ent.type) {
    case 'LINE': {
      ctx.beginPath();
      ctx.moveTo(ox + ent.x1 * z, oy - ent.y1 * z);
      ctx.lineTo(ox + ent.x2 * z, oy - ent.y2 * z);
      ctx.stroke();
      break;
    }

    case 'LWPOLYLINE': {
      if (ent.points.length < 2) break;
      ctx.beginPath();
      ctx.moveTo(ox + ent.points[0].x * z, oy - ent.points[0].y * z);
      const count = ent.closed ? ent.points.length : ent.points.length - 1;
      for (let i = 0; i < count; i++) {
        const cur = ent.points[i];
        const next = ent.points[(i + 1) % ent.points.length];
        if (cur.bulge && Math.abs(cur.bulge) > 1e-4) {
          const arc = bulgeToArc(cur, next, cur.bulge);
          if (arc) {
            ctx.arc(ox + arc.cx * z, oy - arc.cy * z, arc.r * z, -arc.startAngle, -arc.endAngle, arc.ccw);
            continue;
          }
        }
        ctx.lineTo(ox + next.x * z, oy - next.y * z);
      }
      if (ent.closed) ctx.closePath();
      ctx.stroke();
      break;
    }

    case 'CIRCLE': {
      const r = ent.r * z;
      if (r < 0.45) break;
      ctx.beginPath();
      ctx.arc(ox + ent.cx * z, oy - ent.cy * z, r, 0, Math.PI * 2);
      ctx.stroke();
      break;
    }

    case 'ARC': {
      const r = ent.r * z;
      if (r < 0.45) break;
      ctx.beginPath();
      ctx.arc(ox + ent.cx * z, oy - ent.cy * z, r, -ent.startAngle, -ent.endAngle, true);
      ctx.stroke();
      break;
    }

    case 'ELLIPSE': {
      const rx = ent.rx * z;
      const ry = ent.ry * z;
      if (rx < 0.5 && ry < 0.5) break;
      ctx.save();
      ctx.translate(ox + ent.cx * z, oy - ent.cy * z);
      ctx.rotate(-ent.rotation);
      ctx.beginPath();
      ctx.ellipse(0, 0, Math.max(0.5, rx), Math.max(0.5, ry), 0, -ent.startAngle, -ent.endAngle, true);
      ctx.stroke();
      ctx.restore();
      break;
    }

    case 'SPLINE':
    case 'SKETCH': {
      if (ent.points.length < 2) break;
      ctx.beginPath();
      ctx.moveTo(ox + ent.points[0].x * z, oy - ent.points[0].y * z);
      for (let i = 1; i < ent.points.length; i++) {
        ctx.lineTo(ox + ent.points[i].x * z, oy - ent.points[i].y * z);
      }
      if (ent.type === 'SPLINE' && ent.closed) ctx.closePath();
      ctx.stroke();
      break;
    }

    case 'REVCLOUD': {
      if (ent.points.length < 2) break;
      ctx.beginPath();
      const pts = ent.points;
      const total = ent.closed ? pts.length : pts.length - 1;
      for (let i = 0; i < total; i++) {
        const ax = ox + pts[i].x * z;
        const ay = oy - pts[i].y * z;
        const n = pts[(i + 1) % pts.length];
        const bx = ox + n.x * z;
        const by = oy - n.y * z;
        const cx = (ax + bx) / 2 - (by - ay) * 0.45;
        const cy = (ay + by) / 2 + (bx - ax) * 0.45;
        if (i === 0) ctx.moveTo(ax, ay);
        ctx.quadraticCurveTo(cx, cy, bx, by);
      }
      ctx.stroke();
      break;
    }

    case 'SOLID': {
      if (ent.points.length < 3) break;
      ctx.save();
      if (!ent.leaderArrowhead) ctx.globalAlpha = 0.32;
      ctx.beginPath();
      ctx.moveTo(ox + ent.points[0].x * z, oy - ent.points[0].y * z);
      for (let i = 1; i < ent.points.length; i++) {
        ctx.lineTo(ox + ent.points[i].x * z, oy - ent.points[i].y * z);
      }
      ctx.closePath();
      ctx.fill();
      if (!ent.leaderArrowhead) {
        ctx.globalAlpha = 0.85;
        ctx.stroke();
      }
      ctx.restore();
      break;
    }

    case 'HATCH': {
      if (!ent.loops?.length) break;
      const boundary = new Path2D();
      let left = Infinity, top = Infinity, right = -Infinity, bottom = -Infinity;
      for (const loop of ent.loops) {
        if (loop.length < 3) continue;
        for (let i = 0; i < loop.length; i++) {
          const x = ox + loop[i].x * z, y = oy - loop[i].y * z;
          if (i === 0) boundary.moveTo(x, y);
          else boundary.lineTo(x, y);
          left = Math.min(left, x); top = Math.min(top, y);
          right = Math.max(right, x); bottom = Math.max(bottom, y);
        }
        boundary.closePath();
      }
      if (!Number.isFinite(left)) break;
      ctx.save();
      ctx.setLineDash([]);
      const patterned = !ent.solid && !!ent.patternLines?.length;
      const bounds = {
        left: Math.max(-1, left - 1), top: Math.max(-1, top - 1),
        right: Math.min(canvasW + 1, right + 1), bottom: Math.min(canvasH + 1, bottom + 1),
      };
      let detailed = false;
      if (patterned && hatchBudget.remaining > 0) {
        const strokes = new Path2D();
        const dots = new Path2D();
        detailed = plotHatchPattern(ent.patternLines!, bounds, ox, oy, z, hatchBudget, {
          line(x1, y1, x2, y2) { strokes.moveTo(x1, y1); strokes.lineTo(x2, y2); },
          dot(x, y) { dots.moveTo(x + 0.66, y); dots.arc(x, y, 0.66, 0, Math.PI * 2); },
        });
        if (detailed) {
          ctx.save();
          ctx.clip(boundary, 'evenodd');
          ctx.globalAlpha = entAlpha;
          ctx.lineWidth = 0.9;
          ctx.lineCap = 'butt';
          ctx.stroke(strokes);
          ctx.fill(dots);
          ctx.restore();
        }
      }
      if (!detailed) {
        ctx.globalAlpha = (ent.opacity ?? (ent.solid ? 0.36 : 0.16)) * entAlpha;
        ctx.fill(boundary, 'evenodd');
      }
      if (!detailed || isSelected || isHighlighted) {
        ctx.globalAlpha = (isSelected || isHighlighted ? 0.9 : 0.42) * entAlpha;
        ctx.lineWidth = isSelected || isHighlighted ? 2 : 0.85;
        ctx.stroke(boundary);
      }
      ctx.restore();
      break;
    }

    case 'WIPEOUT': {
      if (ent.points.length < 3) break;
      ctx.save();
      ctx.setLineDash([]);
      ctx.fillStyle = lightTheme ? '#F8FAFC' : '#121720';
      ctx.beginPath();
      ctx.moveTo(ox + ent.points[0].x * z, oy - ent.points[0].y * z);
      for (let i = 1; i < ent.points.length; i++) {
        ctx.lineTo(ox + ent.points[i].x * z, oy - ent.points[i].y * z);
      }
      ctx.closePath();
      ctx.fill();
      if (isSelected || isHighlighted) {
        ctx.strokeStyle = color;
        ctx.setLineDash([6, 4]);
        ctx.lineWidth = 1.6;
        ctx.stroke();
      }
      ctx.restore();
      break;
    }

    case 'POINT': {
      const px = ox + ent.x * z;
      const py = oy - ent.y * z;
      ctx.beginPath();
      ctx.arc(px, py, isSelected || isHighlighted ? 3 : 1.5, 0, Math.PI * 2);
      ctx.fill();
      break;
    }

    case 'TEXT': {
      const pxHeight = ent.height * z;
      if (pxHeight < minTextPx) break;
      const px = ox + ent.x * z;
      const py = oy - ent.y * z;
      ctx.save();
      ctx.translate(px, py);
      if (ent.rotation) ctx.rotate(-ent.rotation);
      const weight = ent.bold ? '700' : '500';
      const style = ent.italic ? 'italic ' : '';
      ctx.font = `${style}${weight} ${Math.min(pxHeight, 120)}px ${resolveCanvasFontFamily(ent.fontFamily)}`;
      ctx.textAlign = ent.align || 'left';
      ctx.textBaseline = ent.attrBaseline ?? 'alphabetic';
      if (ent.annotationLayout) {
        const nominal = Math.min(pxHeight, 120);
        const localScale = pxHeight / nominal;
        const width = (ent.annotationLayout.width ?? 0) * z / localScale;
        ctx.scale(localScale, localScale);
        const lines = ent.text.split('\n').flatMap(paragraph => {
          if (!Number.isFinite(width) || width <= 0 || paragraph.length > 4096 || ctx.measureText(paragraph).width <= width) return [paragraph];
          const words = paragraph.match(/\S+\s*/g) || [paragraph];
          const wrapped: string[] = [];
          let line = '';
          for (const word of words) {
            if (line && ctx.measureText(line + word.trimEnd()).width > width) {
              wrapped.push(line.trimEnd());
              line = '';
            }
            line += word;
          }
          if (line) wrapped.push(line.trimEnd());
          return wrapped;
        });
        const factor = ent.annotationLayout.spacing ?? 1;
        const step = nominal * 1.25 * (Number.isFinite(factor) && factor > 0 ? Math.min(factor, 4) : 1);
        const attach = ent.annotationLayout.attachment;
        const height = nominal + (lines.length - 1) * step;
        const offset = attach >= 7 && attach <= 9 ? -height : attach >= 4 && attach <= 6 ? -height / 2 : 0;
        ctx.textBaseline = 'top';
        for (let i = 0; i < lines.length; i++) ctx.fillText(lines[i], 0, offset + i * step);
      } else if (ent.text.includes('\n')) {
        const lines = ent.text.split('\n');
        for (let idx = 0; idx < lines.length; idx++) {
          ctx.fillText(lines[idx], 0, idx * pxHeight * 1.25);
        }
      } else {
        ctx.fillText(ent.text, 0, 0);
      }
      ctx.restore();
      break;
    }

    case 'DIMENSION':
      drawDimension(ctx, ent, cam, doc, color, lightTheme);
      break;
  }

  if (needsSave) {
    ctx.restore();
  }

  if (isSelected) {
    ctx.save();
    ctx.setLineDash([]);
    ctx.fillStyle = '#0EA5E9';
    ctx.strokeStyle = '#FFFFFF';
    ctx.lineWidth = 1.2;
    const gripPts: Point2D[] = [];
    if (ent.type === 'LINE') gripPts.push({ x: ent.x1, y: ent.y1 }, { x: ent.x2, y: ent.y2 });
    else if (ent.type === 'CIRCLE' || ent.type === 'ARC') gripPts.push({ x: ent.cx, y: ent.cy });
    else if (ent.type === 'LWPOLYLINE') gripPts.push(...ent.points.slice(0, 12));
    else if (ent.type === 'TEXT' || ent.type === 'POINT') gripPts.push({ x: ent.x, y: ent.y });
    else if (ent.type === 'DIMENSION') gripPts.push(ent.p1, ent.p2, ent.textPos);
    for (const gp of gripPts) {
      const spx = ox + gp.x * z;
      const spy = oy - gp.y * z;
      ctx.fillRect(spx - 4, spy - 4, 8, 8);
      ctx.strokeRect(spx - 4, spy - 4, 8, 8);
    }
    ctx.restore();
  }
}

/**
 * High-FPS Batched Entity Renderer:
 * Groups unselected straight LINEs & non-bulge LWPOLYLINEs by color+dash+width into single Canvas Path batches
 * (turns 20,000+ CAD lines into ~12 GPU draw calls!) while preserving full XCLIP, lineweight, and LTYPE fidelity.
 */
function renderEntityListBatched(
  ctx: CanvasRenderingContext2D,
  entities: CadEntity[],
  cam: Camera2D,
  doc: CadDocument,
  layerMap: Map<string, CadLayer>,
  cull: CullRect,
  overlay: RenderOverlayState,
  allowSelection: boolean,
  vpFrozenSet?: Set<string>
) {
  const ox = cam.offsetX;
  const oy = cam.offsetY;
  const z = cam.zoom;
  const canvasW = overlay.canvasWidth || ctx.canvas.width || 1200;
  const canvasH = overlay.canvasHeight || ctx.canvas.height || 1200;
  const minWorldSpan = (overlay.isInteracting ? 1.15 : 0.55) / Math.max(z, 1e-9);
  const minTextPx = overlay.isInteracting ? 8.0 : 3.8;

  // Spatial Grid Query: on huge 30,000+ entity drawings when zoomed in, only iterates visible cells!
  const visibleCandidates = getSpatialIndex(entities).query(cull);

  // The fast gesture blit can still reuse the last detailed frame. When the
  // camera leaves that bitmap, never regenerate dash/dot paths mid-gesture:
  // draw clipped boundaries with a tinted preview and rebuild at rest.
  const hatchBudget: HatchBudget = { remaining: overlay.isInteracting ? 0 : 42000 };
  const lineBatches = new Map<string, { color: string; dash: number[]; width: number; alpha: number; coords: number[] }>();
  const deferred: { ent: CadEntity; color: string; dash: number[]; sel: boolean; hl: boolean }[] = [];

  const flushBatchesAndDeferred = () => {
    // Draw HATCHes before lines so solid/pattern fills never cover thin lines
    if (deferred.length > 0) {
      for (let j = 0; j < deferred.length; j++) {
        const item = deferred[j];
        if (item.ent.type !== 'HATCH') continue;
        drawSingleEntity(ctx, item.ent, cam, doc, layerMap, item.color, item.dash, overlay.lightTheme, item.sel, item.hl, minTextPx, canvasW, canvasH, hatchBudget);
      }
    }
    for (const batch of lineBatches.values()) {
      ctx.globalAlpha = batch.alpha;
      ctx.strokeStyle = batch.color;
      ctx.lineWidth = batch.width;
      ctx.setLineDash(batch.dash);
      ctx.beginPath();
      const coords = batch.coords;
      for (let j = 0; j < coords.length; j += 4) {
        ctx.moveTo(coords[j], coords[j + 1]);
        ctx.lineTo(coords[j + 2], coords[j + 3]);
      }
      ctx.stroke();
    }
    ctx.globalAlpha = 1;
    lineBatches.clear();

    if (deferred.length > 0) {
      for (let j = 0; j < deferred.length; j++) {
        const item = deferred[j];
        if (item.ent.type === 'HATCH' || item.ent.type === 'TEXT' || item.ent.type === 'DIMENSION') continue;
        drawSingleEntity(ctx, item.ent, cam, doc, layerMap, item.color, item.dash, overlay.lightTheme, item.sel, item.hl, minTextPx, canvasW, canvasH, hatchBudget);
      }
      for (let j = 0; j < deferred.length; j++) {
        const item = deferred[j];
        if (item.ent.type !== 'TEXT' && item.ent.type !== 'DIMENSION') continue;
        drawSingleEntity(ctx, item.ent, cam, doc, layerMap, item.color, item.dash, overlay.lightTheme, item.sel, item.hl, minTextPx, canvasW, canvasH, hatchBudget);
      }
      deferred.length = 0;
    }
  };

  for (let i = 0; i < visibleCandidates.length; i++) {
    const ent = visibleCandidates[i];
    if ((overlay.hideHatches && ent.type === 'HATCH') || !isEntityVisibleOnLayers(ent, layerMap, vpFrozenSet)) continue;
    const layer = layerMap.get(ent.layer);

    const b = entityBounds(ent);
    if (b.maxX < cull.minX || b.minX > cull.maxX || b.maxY < cull.minY || b.minY > cull.maxY) {
      continue;
    }
    const isSelected = allowSelection && overlay.selectedIds.has(ent.id);
    const isHighlighted = allowSelection && overlay.highlightEntityId === ent.id;
    if (!isSelected && !isHighlighted && ent.type !== 'POINT') {
      if (b.maxX - b.minX < minWorldSpan && b.maxY - b.minY < minWorldSpan) continue;
    }

    const color = isHighlighted ? '#F97316' : isSelected ? '#38BDF8' : resolveColor(ent, layerMap, overlay.lightTheme);
    const dash = resolveDashPattern(ent, layerMap);

    // True AutoCAD WIPEOUT draw order: flush geometry drawn BEFORE this wipeout, mask with wipeout, then draw subsequent block lines/text ON TOP!
    if (ent.type === 'WIPEOUT') {
      flushBatchesAndDeferred();
      drawSingleEntity(ctx, ent, cam, doc, layerMap, color, dash, overlay.lightTheme, isSelected, isHighlighted, minTextPx, canvasW, canvasH);
      continue;
    }

    const hasClip = !!(ent.clipRegions && ent.clipRegions.length > 0);
    const hasThickPoly = ent.type === 'LWPOLYLINE' && !!(ent.constantWidth && ent.constantWidth > 0);

    if (!isSelected && !isHighlighted && !hasClip && !hasThickPoly) {
      const lw = ent.lineWidth ?? layer?.lineWidth ?? 1.25;
      const alpha = ent.alpha ?? layer?.alpha ?? 1;
      if (ent.type === 'LINE') {
        const key = `${color}|${lw.toFixed(2)}|${dash.join(',')}|${alpha.toFixed(2)}`;
        let batch = lineBatches.get(key);
        if (!batch) {
          batch = { color, dash, width: lw, alpha, coords: [] };
          lineBatches.set(key, batch);
        }
        batch.coords.push(ox + ent.x1 * z, oy - ent.y1 * z, ox + ent.x2 * z, oy - ent.y2 * z);
        continue;
      }
      if (ent.type === 'LWPOLYLINE' && ent.points.length >= 2) {
        let hasBulge = false;
        for (let k = 0; k < ent.points.length; k++) {
          if (ent.points[k].bulge && Math.abs(ent.points[k].bulge!) > 1e-4) {
            hasBulge = true;
            break;
          }
        }
        if (!hasBulge) {
          const key = `${color}|${lw.toFixed(2)}|${dash.join(',')}|${alpha.toFixed(2)}`;
          let batch = lineBatches.get(key);
          if (!batch) {
            batch = { color, dash, width: lw, alpha, coords: [] };
            lineBatches.set(key, batch);
          }
          const pts = ent.points;
          const cnt = ent.closed ? pts.length : pts.length - 1;
          for (let k = 0; k < cnt; k++) {
            const pA = pts[k];
            const pB = pts[(k + 1) % pts.length];
            batch.coords.push(ox + pA.x * z, oy - pA.y * z, ox + pB.x * z, oy - pB.y * z);
          }
          continue;
        }
      }
    }

    deferred.push({ ent, color, dash, sel: isSelected, hl: isHighlighted });
  }

  flushBatchesAndDeferred();
}

function renderStaticLayer(
  ctx: CanvasRenderingContext2D,
  width: number,
  height: number,
  doc: CadDocument,
  cam: Camera2D,
  overlay: RenderOverlayState,
  screenCullRect?: { left: number; top: number; right: number; bottom: number }
) {
  const activeLayout = doc.layouts?.find((l) => l.name === doc.activeLayoutName);
  const isPaperLayout = Boolean(activeLayout && !activeLayout.isModel);

  ctx.fillStyle = overlay.lightTheme
    ? isPaperLayout
      ? '#E2E8F0'
      : '#F8FAFC'
    : isPaperLayout
      ? '#171E29'
      : '#121720';
  ctx.fillRect(0, 0, width, height);

  const cr = screenCullRect || { left: 0, top: 0, right: width, bottom: height };
  const worldTL = screenToWorld({ x: cr.left, y: cr.top }, cam);
  const worldBR = screenToWorld({ x: cr.right, y: cr.bottom }, cam);
  const cull: CullRect = {
    minX: Math.min(worldTL.x, worldBR.x),
    maxX: Math.max(worldTL.x, worldBR.x),
    minY: Math.min(worldTL.y, worldBR.y),
    maxY: Math.max(worldTL.y, worldBR.y),
  };

  if (overlay.showGrid && !isPaperLayout) {
    const step = computeNiceGridStep(cam.zoom);
    const startX = Math.floor(cull.minX / step) * step;
    const startY = Math.floor(cull.minY / step) * step;

    ctx.save();
    ctx.lineWidth = 1;
    const minorPath = new Path2D();
    const majorPath = new Path2D();
    for (let x = startX; x <= cull.maxX; x += step) {
      const sx = cam.offsetX + x * cam.zoom;
      const target = Math.abs(Math.round(x / step)) % 5 === 0 ? majorPath : minorPath;
      target.moveTo(sx, cr.top);
      target.lineTo(sx, cr.bottom);
    }
    for (let y = startY; y <= cull.maxY; y += step) {
      const sy = cam.offsetY - y * cam.zoom;
      const target = Math.abs(Math.round(y / step)) % 5 === 0 ? majorPath : minorPath;
      target.moveTo(cr.left, sy);
      target.lineTo(cr.right, sy);
    }
    ctx.strokeStyle = overlay.lightTheme ? 'rgba(15,23,42,0.05)' : 'rgba(148,163,184,0.06)';
    ctx.stroke(minorPath);
    ctx.strokeStyle = overlay.lightTheme ? 'rgba(15,23,42,0.11)' : 'rgba(148,163,184,0.14)';
    ctx.stroke(majorPath);

    const originX = cam.offsetX;
    const originY = cam.offsetY;
    if (originX >= cr.left - 50 && originX <= cr.right + 50 && originY >= cr.top - 50 && originY <= cr.bottom + 50) {
      ctx.lineWidth = 1.5;
      ctx.strokeStyle = 'rgba(239,68,68,0.65)';
      ctx.beginPath();
      ctx.moveTo(originX, originY);
      ctx.lineTo(originX + 36, originY);
      ctx.stroke();
      ctx.strokeStyle = 'rgba(34,197,94,0.65)';
      ctx.beginPath();
      ctx.moveTo(originX, originY);
      ctx.lineTo(originX, originY - 36);
      ctx.stroke();
    }
    ctx.restore();
  }

  const layerMap = new Map<string, CadLayer>();
  for (let i = 0; i < doc.layers.length; i++) layerMap.set(doc.layers[i].name, doc.layers[i]);

  if (isPaperLayout && activeLayout && activeLayout.viewports.length > 0) {
    const modelLayout = doc.layouts?.find((l) => l.isModel);
    const modelEnts = modelLayout?.entities || [];

    for (const vp of activeLayout.viewports) {
      const vpLayer = layerMap.get(vp.layer);
      if (vpLayer && (!vpLayer.visible || vpLayer.frozen || vpLayer.off)) continue;

      const hw = vp.width / 2;
      const hh = vp.height / 2;
      if (
        vp.centerX + hw < cull.minX ||
        vp.centerX - hw > cull.maxX ||
        vp.centerY + hh < cull.minY ||
        vp.centerY - hh > cull.maxY
      ) {
        continue;
      }

      const topLeft = worldToScreen({ x: vp.centerX - hw, y: vp.centerY + hh }, cam);
      const vpW = vp.width * cam.zoom;
      const vpH = vp.height * cam.zoom;
      const vpCenterScreen = worldToScreen({ x: vp.centerX, y: vp.centerY }, cam);

      ctx.save();
      ctx.beginPath();
      ctx.rect(topLeft.x, topLeft.y, vpW, vpH);
      ctx.clip();

      ctx.fillStyle = overlay.lightTheme ? '#FFFFFF' : '#10151D';
      ctx.fillRect(topLeft.x, topLeft.y, vpW, vpH);

      const scale = vp.height / Math.max(vp.viewHeight, 1e-6);
      const vpZoom = cam.zoom * scale;
      if (vp.twistAngle) {
        ctx.translate(vpCenterScreen.x, vpCenterScreen.y);
        ctx.rotate(-vp.twistAngle);
        ctx.translate(-vpCenterScreen.x, -vpCenterScreen.y);
      }
      const vpCam: Camera2D = {
        zoom: vpZoom,
        offsetX: vpCenterScreen.x - vp.viewCenterX * vpZoom,
        offsetY: vpCenterScreen.y + vp.viewCenterY * vpZoom,
      };
      const vpHalfWModel = (vp.width / scale) * 0.6;
      const vpHalfHModel = vp.viewHeight * 0.6;
      const vpCull: CullRect = {
        minX: vp.viewCenterX - vpHalfWModel,
        maxX: vp.viewCenterX + vpHalfWModel,
        minY: vp.viewCenterY - vpHalfHModel,
        maxY: vp.viewCenterY + vpHalfHModel,
      };
      const vpFrozenSet = vp.frozenLayers && vp.frozenLayers.length > 0 ? new Set(vp.frozenLayers) : undefined;
      renderEntityListBatched(ctx, modelEnts, vpCam, doc, layerMap, vpCull, overlay, false, vpFrozenSet);
      ctx.restore();

      ctx.save();
      ctx.strokeStyle = overlay.lightTheme ? 'rgba(59,130,246,0.45)' : 'rgba(56,189,248,0.45)';
      ctx.lineWidth = 1;
      ctx.setLineDash([4, 3]);
      ctx.strokeRect(topLeft.x, topLeft.y, vpW, vpH);
      ctx.restore();
    }
  }

  renderEntityListBatched(ctx, doc.entities, cam, doc, layerMap, cull, overlay, true);
}

function drawSnapMarker(
  ctx: CanvasRenderingContext2D,
  sp: Point2D,
  snap: SnapResult,
  labelText: string,
  showInlineLabel: boolean
) {
  ctx.save();
  const isPerpOrNear = snap.type === 'perp' || snap.type === 'near';
  const strokeCol = isPerpOrNear ? '#38BDF8' : '#22C55E';

  // Soft outer targeting ring so snap point stands out crisply on phone screens
  ctx.strokeStyle = isPerpOrNear ? 'rgba(56,189,248,0.35)' : 'rgba(34,197,94,0.35)';
  ctx.lineWidth = 4;
  ctx.setLineDash([]);
  ctx.beginPath();
  ctx.arc(sp.x, sp.y, 11, 0, Math.PI * 2);
  ctx.stroke();

  ctx.strokeStyle = strokeCol;
  ctx.lineWidth = 2.2;

  if (snap.type === 'end') {
    ctx.strokeRect(sp.x - 6.5, sp.y - 6.5, 13, 13);
  } else if (snap.type === 'mid') {
    ctx.beginPath();
    ctx.moveTo(sp.x, sp.y - 7.5);
    ctx.lineTo(sp.x + 7.5, sp.y + 6.5);
    ctx.lineTo(sp.x - 7.5, sp.y + 6.5);
    ctx.closePath();
    ctx.stroke();
  } else if (snap.type === 'center') {
    ctx.beginPath();
    ctx.arc(sp.x, sp.y, 7, 0, Math.PI * 2);
    ctx.stroke();
  } else if (snap.type === 'int') {
    ctx.beginPath();
    ctx.moveTo(sp.x - 6.5, sp.y - 6.5);
    ctx.lineTo(sp.x + 6.5, sp.y + 6.5);
    ctx.moveTo(sp.x + 6.5, sp.y - 6.5);
    ctx.lineTo(sp.x - 6.5, sp.y + 6.5);
    ctx.stroke();
  } else if (snap.type === 'perp') {
    // Classic AutoCAD Perpendicular right-angle symbol (⊥)
    ctx.beginPath();
    ctx.moveTo(sp.x - 7, sp.y + 6);
    ctx.lineTo(sp.x + 7, sp.y + 6);
    ctx.moveTo(sp.x, sp.y + 6);
    ctx.lineTo(sp.x, sp.y - 7);
    ctx.moveTo(sp.x, sp.y + 1);
    ctx.lineTo(sp.x + 5, sp.y + 1);
    ctx.lineTo(sp.x + 5, sp.y + 6);
    ctx.stroke();
  } else if (snap.type === 'near') {
    // Classic AutoCAD Nearest hourglass symbol
    ctx.beginPath();
    ctx.moveTo(sp.x - 6, sp.y - 6);
    ctx.lineTo(sp.x + 6, sp.y - 6);
    ctx.lineTo(sp.x - 6, sp.y + 6);
    ctx.lineTo(sp.x + 6, sp.y + 6);
    ctx.closePath();
    ctx.stroke();
  } else {
    ctx.beginPath();
    ctx.moveTo(sp.x, sp.y - 6.5);
    ctx.lineTo(sp.x + 6.5, sp.y);
    ctx.lineTo(sp.x, sp.y + 6.5);
    ctx.lineTo(sp.x - 6.5, sp.y);
    ctx.closePath();
    ctx.stroke();
  }

  // Center pinpoint dot
  ctx.fillStyle = '#FFFFFF';
  ctx.beginPath();
  ctx.arc(sp.x, sp.y, 2, 0, Math.PI * 2);
  ctx.fill();

  if (showInlineLabel && labelText) {
    ctx.font = '700 10px "CADSans", sans-serif';
    const bw = ctx.measureText(labelText).width + 12;
    const bx = sp.x + 14;
    const by = sp.y - 14;
    ctx.fillStyle = isPerpOrNear ? 'rgba(2,132,199,0.95)' : 'rgba(22,163,74,0.95)';
    ctx.beginPath();
    ctx.roundRect(bx, by - 9, bw, 18, 5);
    ctx.fill();
    ctx.fillStyle = '#FFFFFF';
    ctx.textAlign = 'left';
    ctx.textBaseline = 'middle';
    ctx.fillText(labelText, bx + 6, by);
  }
  ctx.restore();
}

function renderInteractiveOverlay(
  ctx: CanvasRenderingContext2D,
  doc: CadDocument,
  cam: Camera2D,
  overlay: RenderOverlayState,
  showInlineSnapLabel: boolean
) {
  // 1) Highlight hovered/snapped target entity (Line, Circle, Arc, Polyline) with bright halo!
  if (overlay.snap?.entityId && overlay.activeTool !== 'pan') {
    const hoveredEnt = doc.entities.find((e) => e.id === overlay.snap!.entityId);
    if (hoveredEnt && !(overlay.hideHatches && hoveredEnt.type === 'HATCH')) {
      const emptyLayers = new Map<string, CadLayer>();
      const cw = overlay.canvasWidth || ctx.canvas.width || 1200;
      const ch = overlay.canvasHeight || ctx.canvas.height || 1200;
      ctx.save();
      ctx.globalAlpha = 0.35;
      drawSingleEntity(ctx, hoveredEnt, cam, doc, emptyLayers, '#22C55E', [], overlay.lightTheme, false, true, 4, cw, ch);
      ctx.globalAlpha = 1;
      drawSingleEntity(ctx, hoveredEnt, cam, doc, emptyLayers, '#4ADE80', [], overlay.lightTheme, false, false, 4, cw, ch);
      ctx.restore();
    }
  }

  // 2) Live ghost preview for Draw / Dim / Modify
  const pts = overlay.draftPoints;
  const cur = overlay.snap ? overlay.snap.point : overlay.cursorWorld;
  if (pts.length > 0 && cur) {
    ctx.save();
    ctx.strokeStyle = '#38BDF8';
    ctx.fillStyle = 'rgba(56,189,248,0.16)';
    ctx.lineWidth = 1.6;
    ctx.setLineDash([6, 4]);

    const t = overlay.activeTool;
    if (t === 'line' || t === 'move' || t === 'copy' || t === 'mirror' || t === 'rotate' || t === 'scale') {
      const a = worldToScreen(pts[0], cam);
      const b = worldToScreen(cur, cam);
      ctx.beginPath();
      ctx.moveTo(a.x, a.y);
      ctx.lineTo(b.x, b.y);
      ctx.stroke();
    } else if (t === 'polyline' || t === 'revcloud' || t === 'sketch') {
      ctx.beginPath();
      const s0 = worldToScreen(pts[0], cam);
      ctx.moveTo(s0.x, s0.y);
      for (let i = 1; i < pts.length; i++) {
        const si = worldToScreen(pts[i], cam);
        ctx.lineTo(si.x, si.y);
      }
      const sc = worldToScreen(cur, cam);
      ctx.lineTo(sc.x, sc.y);
      ctx.stroke();
    } else if (t === 'rect') {
      const a = worldToScreen(pts[0], cam);
      const b = worldToScreen(cur, cam);
      ctx.strokeRect(Math.min(a.x, b.x), Math.min(a.y, b.y), Math.abs(b.x - a.x), Math.abs(b.y - a.y));
    } else if (t === 'circle') {
      const c = worldToScreen(pts[0], cam);
      const r = dist2D(pts[0], cur) * cam.zoom;
      ctx.beginPath();
      ctx.arc(c.x, c.y, r, 0, Math.PI * 2);
      ctx.stroke();
    } else if (t === 'ellipse') {
      const c = worldToScreen(pts[0], cam);
      const rx = Math.max(2, Math.abs(cur.x - pts[0].x) * cam.zoom);
      const ry = Math.max(2, Math.abs(cur.y - pts[0].y) * cam.zoom);
      ctx.beginPath();
      ctx.ellipse(c.x, c.y, rx, ry, 0, 0, Math.PI * 2);
      ctx.stroke();
    } else if (t === 'arc') {
      if (pts.length === 1) {
        const s0 = worldToScreen(pts[0], cam);
        const sc = worldToScreen(cur, cam);
        ctx.beginPath();
        ctx.moveTo(s0.x, s0.y);
        ctx.lineTo(sc.x, sc.y);
        ctx.stroke();
      } else if (pts.length >= 2) {
        const a = pts[0];
        const b = pts[1];
        const c = cur;
        const d = 2 * (a.x * (b.y - c.y) + b.x * (c.y - a.y) + c.x * (a.y - b.y));
        if (Math.abs(d) > 1e-6) {
          const a2 = a.x * a.x + a.y * a.y;
          const b2 = b.x * b.x + b.y * b.y;
          const c2 = c.x * c.x + c.y * c.y;
          const ux = (a2 * (b.y - c.y) + b2 * (c.y - a.y) + c2 * (a.y - b.y)) / d;
          const uy = (a2 * (c.x - b.x) + b2 * (a.x - c.x) + c2 * (b.x - a.x)) / d;
          const r = Math.hypot(a.x - ux, a.y - uy);
          const ang1 = Math.atan2(a.y - uy, a.x - ux);
          const ang2 = Math.atan2(b.y - uy, b.x - ux);
          const ang3 = Math.atan2(c.y - uy, c.x - ux);
          const norm = (ang: number) => ((ang % (Math.PI * 2)) + Math.PI * 2) % (Math.PI * 2);
          const ccwSweep = norm(norm(ang2) - norm(ang1)) < norm(norm(ang3) - norm(ang1));
          const sc = worldToScreen({ x: ux, y: uy }, cam);
          ctx.beginPath();
          ctx.arc(sc.x, sc.y, r * cam.zoom, -(ccwSweep ? ang1 : ang3), -(ccwSweep ? ang3 : ang1), true);
          ctx.stroke();
        }
      }
    } else if (t === 'dim_aligned' || t === 'dim_linear') {
      if (pts.length === 1) {
        const a = worldToScreen(pts[0], cam);
        const b = worldToScreen(cur, cam);
        ctx.beginPath();
        ctx.moveTo(a.x, a.y);
        ctx.lineTo(b.x, b.y);
        ctx.stroke();
      } else if (pts.length >= 2) {
        const isLinear = t === 'dim_linear';
        const dx = Math.abs(pts[1].x - pts[0].x);
        const dy = Math.abs(pts[1].y - pts[0].y);
        const orient =
          Math.abs(cur.y - (pts[0].y + pts[1].y) / 2) >= Math.abs(cur.x - (pts[0].x + pts[1].x) / 2)
            ? 'horizontal'
            : 'vertical';
        const val = isLinear ? (orient === 'horizontal' ? dx : dy) : dist2D(pts[0], pts[1]);
        drawDimension(
          ctx,
          {
            id: 'preview',
            type: 'DIMENSION',
            layer: 'DIM',
            dimType: isLinear ? 'linear' : 'aligned',
            orientation: isLinear ? orient : 'aligned',
            p1: pts[0],
            p2: pts[1],
            textPos: cur,
            value: val,
          },
          cam,
          doc,
          '#38BDF8',
          overlay.lightTheme
        );
      }
    }

    const lastAnchor = pts[pts.length - 1];
    const segLen = dist2D(lastAnchor, cur);
    if (segLen > 1e-4) {
      const sa = worldToScreen(lastAnchor, cam);
      const sb = worldToScreen(cur, cam);
      const mx = (sa.x + sb.x) / 2;
      const my = (sa.y + sb.y) / 2 - 14;
      const txt = formatDimValue(segLen, doc.dimSettings);
      ctx.setLineDash([]);
      ctx.font = '600 11px "CADSans", ui-monospace, sans-serif';
      const w = ctx.measureText(txt).width + 10;
      ctx.fillStyle = 'rgba(14,165,233,0.94)';
      ctx.beginPath();
      ctx.roundRect(mx - w / 2, my - 9, w, 18, 4);
      ctx.fill();
      ctx.fillStyle = '#FFFFFF';
      ctx.textAlign = 'center';
      ctx.textBaseline = 'middle';
      ctx.fillText(txt, mx, my);
    }
    ctx.restore();
  }

  // 3) Measurement overlay
  if (overlay.measurePoints.length > 0) {
    ctx.save();
    ctx.strokeStyle = '#10B981';
    ctx.fillStyle = 'rgba(16,185,129,0.18)';
    ctx.lineWidth = 2;
    ctx.setLineDash([]);
    const mpts = overlay.measurePoints;
    ctx.beginPath();
    const s0 = worldToScreen(mpts[0], cam);
    ctx.moveTo(s0.x, s0.y);
    for (let i = 1; i < mpts.length; i++) {
      const si = worldToScreen(mpts[i], cam);
      ctx.lineTo(si.x, si.y);
    }
    if (overlay.activeTool === 'measure_area' && mpts.length >= 3) {
      ctx.closePath();
      ctx.fill();
    }
    ctx.stroke();
    for (const mp of mpts) {
      const sp = worldToScreen(mp, cam);
      ctx.fillStyle = '#10B981';
      ctx.beginPath();
      ctx.arc(sp.x, sp.y, 4.5, 0, Math.PI * 2);
      ctx.fill();
      ctx.strokeStyle = '#FFFFFF';
      ctx.lineWidth = 1.5;
      ctx.stroke();
    }
    if (overlay.activeTool === 'measure_area' && mpts.length >= 3) {
      const { area } = polygonAreaAndPerimeter(mpts);
      const cx = mpts.reduce((s, p) => s + p.x, 0) / mpts.length;
      const cy = mpts.reduce((s, p) => s + p.y, 0) / mpts.length;
      const sc = worldToScreen({ x: cx, y: cy }, cam);
      const scale = doc.dimSettings.scaleFactor;
      const unitArea = area * scale * scale;
      const label =
        doc.dimSettings.unit === 'mm'
          ? `${(unitArea / 1_000_000).toFixed(2)} m²`
          : `${unitArea.toFixed(doc.dimSettings.precision)} ${doc.dimSettings.unit}²`;
      ctx.font = '700 13px "CADSans", ui-monospace, sans-serif';
      const w = ctx.measureText(label).width + 14;
      ctx.fillStyle = 'rgba(6,78,59,0.92)';
      ctx.beginPath();
      ctx.roundRect(sc.x - w / 2, sc.y - 12, w, 24, 6);
      ctx.fill();
      ctx.fillStyle = '#6EE7B7';
      ctx.textAlign = 'center';
      ctx.textBaseline = 'middle';
      ctx.fillText(label, sc.x, sc.y);
    }
    ctx.restore();
  }

  // 4) Marquee box (Select or Window Zoom)
  if (overlay.marqueeBox) {
    const a = worldToScreen(overlay.marqueeBox.start, cam);
    const b = worldToScreen(overlay.marqueeBox.end, cam);
    const isZoomWin = overlay.activeTool === 'zoom_window';
    const crossing = !isZoomWin && b.x < a.x;
    ctx.save();
    ctx.fillStyle = isZoomWin
      ? 'rgba(245,158,11,0.14)'
      : crossing
        ? 'rgba(34,197,94,0.14)'
        : 'rgba(56,189,248,0.14)';
    ctx.strokeStyle = isZoomWin ? '#F59E0B' : crossing ? '#22C55E' : '#38BDF8';
    ctx.lineWidth = isZoomWin ? 1.6 : 1.2;
    ctx.setLineDash(isZoomWin || crossing ? [6, 4] : []);
    ctx.fillRect(Math.min(a.x, b.x), Math.min(a.y, b.y), Math.abs(b.x - a.x), Math.abs(b.y - a.y));
    ctx.strokeRect(Math.min(a.x, b.x), Math.min(a.y, b.y), Math.abs(b.x - a.x), Math.abs(b.y - a.y));
    ctx.restore();
  }

  // 5) Floating CAD Crosshair (+) when aiming or parked on a snapped point
  if (
    (overlay.parkedCrosshair || overlay.touchScreenPos) &&
    cur &&
    overlay.activeTool !== 'pan' &&
    overlay.activeTool !== 'select' &&
    overlay.activeTool !== 'zoom_window' &&
    overlay.activeTool !== 'sketch'
  ) {
    const sp = worldToScreen(cur, cam);
    ctx.save();
    ctx.strokeStyle = overlay.snap ? 'rgba(74,222,128,0.85)' : 'rgba(56,189,248,0.85)';
    ctx.lineWidth = 1.25;
    ctx.setLineDash([]);
    ctx.beginPath();
    ctx.moveTo(sp.x - 22, sp.y);
    ctx.lineTo(sp.x + 22, sp.y);
    ctx.moveTo(sp.x, sp.y - 22);
    ctx.lineTo(sp.x, sp.y + 22);
    ctx.stroke();
    ctx.restore();
  }

  // 6) OSNAP Marker + Inline Label Pill
  if (overlay.snap) {
    const sp = worldToScreen(overlay.snap.point, cam);
    const labelText = overlay.snapLabelMap[overlay.snap.type] || overlay.snap.type.toUpperCase();
    drawSnapMarker(ctx, sp, overlay.snap, labelText, showInlineSnapLabel);
  }
}

// ============================================================================
// Offscreen Static Layer Cache + Fast GPU Pan/Pinch Blit for Huge Drawings
// ============================================================================
let cacheCanvas: HTMLCanvasElement | null = null;
let cacheKey = '';
let cacheSceneKey = '';
let cacheDocRef: CadDocument | null = null;
let cacheSelRef: Set<string> | null = null;
let cacheCam: Camera2D | null = null;

function buildSceneKey(
  doc: CadDocument,
  overlay: RenderOverlayState,
  w: number,
  h: number,
  dpr: number
): string {
  return `${doc.activeLayoutName || 'M'}|${doc.entities.length}|${overlay.lightTheme ? 1 : 0}|${overlay.showGrid ? 1 : 0}|${overlay.hideHatches ? 1 : 0}|${overlay.highlightEntityId || ''}|${w}x${h}@${dpr}`;
}

function buildCacheKey(
  sceneKey: string,
  cam: Camera2D,
  isInteracting: boolean
): string {
  return `${sceneKey}|${cam.offsetX.toFixed(2)}|${cam.offsetY.toFixed(2)}|${cam.zoom.toPrecision(7)}|${isInteracting ? 1 : 0}`;
}

export function renderCad2D(
  canvas: HTMLCanvasElement,
  doc: CadDocument,
  cam: Camera2D,
  overlay: RenderOverlayState
) {
  const dpr = Math.min(window.devicePixelRatio || 1, 2);
  let width = overlay.canvasWidth || 0;
  let height = overlay.canvasHeight || 0;
  if (width < 1 || height < 1) {
    const rect = canvas.getBoundingClientRect();
    width = Math.max(1, Math.floor(rect.width));
    height = Math.max(1, Math.floor(rect.height));
  }

  const targetW = Math.floor(width * dpr);
  const targetH = Math.floor(height * dpr);
  if (canvas.width !== targetW || canvas.height !== targetH) {
    canvas.width = targetW;
    canvas.height = targetH;
  }

  const ctx = canvas.getContext('2d', { alpha: false });
  if (!ctx) return;

  const sceneKey = buildSceneKey(doc, overlay, width, height, dpr);
  const nextKey = buildCacheKey(sceneKey, cam, !!overlay.isInteracting);
  const sameScene =
    cacheCanvas !== null &&
    cacheDocRef === doc &&
    cacheSelRef === overlay.selectedIds &&
    cacheSceneKey === sceneKey &&
    cacheCanvas.width === targetW &&
    cacheCanvas.height === targetH;

  const exactCacheHit = sameScene && cacheKey === nextKey;

  // On medium/large drawings (>= 1200 entities), during active pan/pinch gestures,
  // composite the cached offscreen bitmap via GPU affine transform (<0.5ms -> 60-120fps!),
  // then automatically settle to razor-sharp full vector render when fingers lift!
  let usedFastPanBlit = false;
  let blitDx = 0;
  let blitDy = 0;
  let blitScale = 1;

  if (!exactCacheHit && sameScene && overlay.isInteracting && doc.entities.length >= 1200 && cacheCam) {
    const s = cam.zoom / Math.max(cacheCam.zoom, 1e-12);
    const dx = cam.offsetX - s * cacheCam.offsetX;
    const dy = cam.offsetY - s * cacheCam.offsetY;
    if (s >= 0.45 && s <= 2.25 && Math.abs(dx) < width * 0.45 && Math.abs(dy) < height * 0.45) {
      usedFastPanBlit = true;
      blitScale = s;
      blitDx = dx;
      blitDy = dy;
    }
  }

  if (!exactCacheHit && !usedFastPanBlit) {
    if (!cacheCanvas) cacheCanvas = document.createElement('canvas');
    if (cacheCanvas.width !== targetW || cacheCanvas.height !== targetH) {
      cacheCanvas.width = targetW;
      cacheCanvas.height = targetH;
    }
    const cctx = cacheCanvas.getContext('2d', { alpha: false });
    if (cctx) {
      cctx.save();
      cctx.scale(dpr, dpr);
      renderStaticLayer(cctx, width, height, doc, cam, overlay);
      cctx.restore();
      cacheKey = nextKey;
      cacheSceneKey = sceneKey;
      cacheDocRef = doc;
      cacheSelRef = overlay.selectedIds;
      cacheCam = { ...cam };
    }
  }

  // Instant GPU blit of static CAD scene
  ctx.save();
  ctx.setTransform(1, 0, 0, 1, 0, 0);
  if (usedFastPanBlit && cacheCanvas) {
    ctx.fillStyle = overlay.lightTheme ? '#FFFFFF' : '#0F141B';
    ctx.fillRect(0, 0, targetW, targetH);
    ctx.drawImage(
      cacheCanvas,
      blitDx * dpr,
      blitDy * dpr,
      targetW * blitScale,
      targetH * blitScale
    );
  } else if (cacheCanvas) {
    ctx.drawImage(cacheCanvas, 0, 0);
  }
  ctx.scale(dpr, dpr);

  // Draw lightweight interactive overlay (hovered entity glow, crosshair, snap marker, ghost preview)
  renderInteractiveOverlay(ctx, doc, cam, overlay, true);

  // Dynamic CAD Scale Bar (bottom-left)
  {
    const niceWorld = computeNiceGridStep(cam.zoom);
    const barPx = niceWorld * cam.zoom;
    if (barPx >= 28 && barPx <= 160) {
      const bx = 14;
      const by = height - 18;
      const label = formatDimValue(niceWorld, doc.dimSettings);
      ctx.save();
      ctx.strokeStyle = overlay.lightTheme ? 'rgba(15,23,42,0.55)' : 'rgba(203,213,225,0.6)';
      ctx.fillStyle = overlay.lightTheme ? 'rgba(15,23,42,0.7)' : 'rgba(203,213,225,0.75)';
      ctx.lineWidth = 1.5;
      ctx.beginPath();
      ctx.moveTo(bx, by - 5);
      ctx.lineTo(bx, by);
      ctx.lineTo(bx + barPx, by);
      ctx.lineTo(bx + barPx, by - 5);
      ctx.stroke();
      ctx.font = '600 10px "CADSans", ui-monospace, sans-serif';
      ctx.textAlign = 'center';
      ctx.textBaseline = 'bottom';
      ctx.fillText(label, bx + barPx / 2, by - 3);
      ctx.restore();
    }
  }

  // Tightly-clipped Touch Magnifier Loupe (renders ONLY the 108×108 circle via SpatialIndex2D!)
  if (overlay.showLoupe && overlay.touchScreenPos && overlay.cursorWorld && overlay.activeTool !== 'pan') {
    const loupeR = 54;
    const tx = overlay.touchScreenPos.x;
    const ty = overlay.touchScreenPos.y;
    const lx = Math.max(loupeR + 12, Math.min(width - loupeR - 12, tx));
    const ly = ty > loupeR * 2 + 44 ? ty - loupeR - 48 : ty + loupeR + 48;

    const targetWorld = overlay.snap ? overlay.snap.point : overlay.cursorWorld;
    const loupeZoom = cam.zoom * 2.4;
    const loupeCam: Camera2D = {
      zoom: loupeZoom,
      offsetX: lx - targetWorld.x * loupeZoom,
      offsetY: ly + targetWorld.y * loupeZoom,
    };

    ctx.save();
    ctx.beginPath();
    ctx.arc(lx, ly, loupeR, 0, Math.PI * 2);
    ctx.fillStyle = overlay.lightTheme ? '#FFFFFF' : '#0F141B';
    ctx.fill();
    ctx.clip();

    const loupeCull = { left: lx - loupeR, top: ly - loupeR, right: lx + loupeR, bottom: ly + loupeR };
    renderStaticLayer(ctx, width, height, doc, loupeCam, { ...overlay, showLoupe: false, isInteracting: false }, loupeCull);
    renderInteractiveOverlay(ctx, doc, loupeCam, { ...overlay, showLoupe: false, parkedCrosshair: false }, false);

    ctx.strokeStyle = '#38BDF8';
    ctx.lineWidth = 1;
    ctx.setLineDash([]);
    ctx.beginPath();
    ctx.moveTo(lx - loupeR, ly);
    ctx.lineTo(lx + loupeR, ly);
    ctx.moveTo(lx, ly - loupeR);
    ctx.lineTo(lx, ly + loupeR);
    ctx.stroke();

    ctx.strokeStyle = overlay.snap ? '#22C55E' : '#38BDF8';
    ctx.lineWidth = 2.5;
    ctx.beginPath();
    ctx.arc(lx, ly, loupeR - 1, 0, Math.PI * 2);
    ctx.stroke();
    ctx.restore();

    if (overlay.snap) {
      const badgeText = overlay.snapLabelMap[overlay.snap.type] || overlay.snap.type.toUpperCase();
      ctx.save();
      ctx.font = '700 10px "CADSans", sans-serif';
      const bw = ctx.measureText(badgeText).width + 14;
      ctx.fillStyle = overlay.snap.type === 'perp' || overlay.snap.type === 'near' ? '#0284C7' : '#16A34A';
      ctx.beginPath();
      ctx.roundRect(lx - bw / 2, ly + loupeR - 8, bw, 18, 9);
      ctx.fill();
      ctx.fillStyle = '#FFFFFF';
      ctx.textAlign = 'center';
      ctx.textBaseline = 'middle';
      ctx.fillText(badgeText, lx, ly + loupeR + 1);
      ctx.restore();
    }
  }

  ctx.restore();
}

