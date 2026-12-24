import { transformHatchPattern } from './hatchPattern';
import { getSpatialIndex } from './spatialIndex';
import { isPointClippedVisible, pointInPolygon, polygonBounds } from './xclipUtils';
import {
  Bounds2D,
  CadDocument,
  CadEntity,
  CadLayer,
  createEntityId,
  DimSettings,
  Point2D,
  PolyVertex,
  SnapResult,
} from './types';

export function dist2D(a: Point2D, b: Point2D): number {
  return Math.hypot(b.x - a.x, b.y - a.y);
}

export function pointToSegmentDist(p: Point2D, a: Point2D, b: Point2D): { dist: number; proj: Point2D; t: number } {
  const dx = b.x - a.x;
  const dy = b.y - a.y;
  const len2 = dx * dx + dy * dy;
  if (len2 < 1e-12) return { dist: dist2D(p, a), proj: a, t: 0 };
  let t = ((p.x - a.x) * dx + (p.y - a.y) * dy) / len2;
  t = Math.max(0, Math.min(1, t));
  const proj = { x: a.x + t * dx, y: a.y + t * dy };
  return { dist: dist2D(p, proj), proj, t };
}

export function segmentIntersection(
  a1: Point2D,
  a2: Point2D,
  b1: Point2D,
  b2: Point2D
): Point2D | null {
  const d1x = a2.x - a1.x;
  const d1y = a2.y - a1.y;
  const d2x = b2.x - b1.x;
  const d2y = b2.y - b1.y;
  const denom = d1x * d2y - d1y * d2x;
  if (Math.abs(denom) < 1e-10) return null;
  const t = ((b1.x - a1.x) * d2y - (b1.y - a1.y) * d2x) / denom;
  const u = ((b1.x - a1.x) * d1y - (b1.y - a1.y) * d1x) / denom;
  if (t >= -1e-6 && t <= 1 + 1e-6 && u >= -1e-6 && u <= 1 + 1e-6) {
    return { x: a1.x + t * d1x, y: a1.y + t * d1y };
  }
  return null;
}

export function bulgeToArc(
  p1: Point2D,
  p2: Point2D,
  bulge: number
): { cx: number; cy: number; r: number; startAngle: number; endAngle: number; ccw: boolean } | null {
  if (!bulge || Math.abs(bulge) < 1e-6) return null;
  const dx = p2.x - p1.x;
  const dy = p2.y - p1.y;
  const chord = Math.hypot(dx, dy);
  if (chord < 1e-9) return null;
  const theta = 4 * Math.atan(Math.abs(bulge));
  const sinHalf = Math.sin(theta / 2);
  if (Math.abs(sinHalf) < 1e-9) return null;
  const r = chord / (2 * sinHalf);
  const mx = (p1.x + p2.x) / 2;
  const my = (p1.y + p2.y) / 2;
  const sagittaSign = bulge > 0 ? 1 : -1;
  const h = r * Math.cos(theta / 2) * (Math.abs(bulge) > 1 ? -1 : 1) * sagittaSign;
  const nx = -dy / chord;
  const ny = dx / chord;
  const cx = mx + nx * h;
  const cy = my + ny * h;
  const startAngle = Math.atan2(p1.y - cy, p1.x - cx);
  const endAngle = Math.atan2(p2.y - cy, p2.x - cx);
  return { cx, cy, r, startAngle, endAngle, ccw: bulge > 0 };
}

const boundsCache = new WeakMap<CadEntity, Bounds2D>();

export function entityBounds(ent: CadEntity): Bounds2D {
  const cached = boundsCache.get(ent);
  if (cached) return cached;

  let minX = Infinity,
    minY = Infinity,
    maxX = -Infinity,
    maxY = -Infinity;
  const add = (x: number, y: number) => {
    if (!Number.isFinite(x) || !Number.isFinite(y)) return;
    if (x < minX) minX = x;
    if (y < minY) minY = y;
    if (x > maxX) maxX = x;
    if (y > maxY) maxY = y;
  };

  switch (ent.type) {
    case 'LINE':
      add(ent.x1, ent.y1);
      add(ent.x2, ent.y2);
      break;
    case 'LWPOLYLINE':
    case 'SPLINE':
    case 'SOLID':
    case 'WIPEOUT':
    case 'SKETCH':
    case 'REVCLOUD':
      for (const p of ent.points) add(p.x, p.y);
      break;
    case 'CIRCLE':
    case 'ARC':
      add(ent.cx - ent.r, ent.cy - ent.r);
      add(ent.cx + ent.r, ent.cy + ent.r);
      break;
    case 'ELLIPSE': {
      const m = Math.max(ent.rx, ent.ry);
      add(ent.cx - m, ent.cy - m);
      add(ent.cx + m, ent.cy + m);
      break;
    }
    case 'TEXT':
      add(ent.x, ent.y);
      add(ent.x + ent.text.length * ent.height * 0.65, ent.y + ent.height);
      break;
    case 'POINT':
      add(ent.x, ent.y);
      break;
    case 'DIMENSION':
      add(ent.p1.x, ent.p1.y);
      add(ent.p2.x, ent.p2.y);
      add(ent.textPos.x, ent.textPos.y);
      if (ent.p3) add(ent.p3.x, ent.p3.y);
      break;
    case 'HATCH':
      for (const loop of ent.loops) for (const p of loop) add(p.x, p.y);
      break;
  }
  // XCLIP: clamp bounds to the visible clip window so Zoom Fit frames only what is shown
  if (ent.clipRegions && Number.isFinite(minX)) {
    for (const reg of ent.clipRegions) {
      if (reg.inverted || reg.polygon.length < 3) continue;
      const cb = polygonBounds(reg.polygon);
      minX = Math.max(minX, cb.minX);
      minY = Math.max(minY, cb.minY);
      maxX = Math.min(maxX, cb.maxX);
      maxY = Math.min(maxY, cb.maxY);
    }
    if (minX > maxX || minY > maxY) minX = Infinity;
  }
  const result = !Number.isFinite(minX)
    ? { minX: 0, minY: 0, maxX: 0, maxY: 0 }
    : { minX, minY, maxX, maxY };
  boundsCache.set(ent, result);
  return result;
}

export function buildLayerMap(layers: CadLayer[]): Map<string, CadLayer> {
  const map = new Map<string, CadLayer>();
  for (let i = 0; i < layers.length; i++) map.set(layers[i].name, layers[i]);
  return map;
}

export function isEntityVisibleOnLayers(
  ent: CadEntity,
  layerMap: Map<string, CadLayer>,
  vpFrozenSet?: Set<string>
): boolean {
  const layer = layerMap.get(ent.layer);
  if (layer && (!layer.visible || layer.frozen || layer.off)) return false;
  if (vpFrozenSet && vpFrozenSet.has(ent.layer)) return false;
  if (ent.insertLayers && ent.insertLayers.length > 0) {
    for (let i = 0; i < ent.insertLayers.length; i++) {
      const ilName = ent.insertLayers[i];
      if (vpFrozenSet && vpFrozenSet.has(ilName)) return false;
      const il = layerMap.get(ilName);
      if (il && (!il.visible || il.frozen || il.off)) return false;
    }
  }
  return true;
}

export function documentBounds(doc: CadDocument): Bounds2D {
  const layerMap = buildLayerMap(doc.layers);
  let minX = Infinity,
    minY = Infinity,
    maxX = -Infinity,
    maxY = -Infinity;
  for (const ent of doc.entities) {
    if (ent.isConstructionLine) continue;
    if (!isEntityVisibleOnLayers(ent, layerMap)) continue;
    const b = entityBounds(ent);
    if (b.minX < minX) minX = b.minX;
    if (b.minY < minY) minY = b.minY;
    if (b.maxX > maxX) maxX = b.maxX;
    if (b.maxY > maxY) maxY = b.maxY;
  }
  const activeLayout = doc.layouts?.find((l) => l.name === doc.activeLayoutName);
  if (activeLayout && !activeLayout.isModel) {
    for (const vp of activeLayout.viewports) {
      const hw = vp.width / 2;
      const hh = vp.height / 2;
      if (vp.centerX - hw < minX) minX = vp.centerX - hw;
      if (vp.centerY - hh < minY) minY = vp.centerY - hh;
      if (vp.centerX + hw > maxX) maxX = vp.centerX + hw;
      if (vp.centerY + hh > maxY) maxY = vp.centerY + hh;
    }
  }
  if (!Number.isFinite(minX) || (maxX - minX < 1e-6 && maxY - minY < 1e-6)) {
    return { minX: -100, minY: -100, maxX: 1000, maxY: 1000 };
  }
  return { minX, minY, maxX, maxY };
}

export function extractLineSegments(ent: CadEntity): [Point2D, Point2D][] {
  if (ent.type === 'LINE') return [[{ x: ent.x1, y: ent.y1 }, { x: ent.x2, y: ent.y2 }]];
  if (ent.type === 'LWPOLYLINE' || (ent.type === 'SOLID' || ent.type === 'WIPEOUT') || ent.type === 'SPLINE' || ent.type === 'SKETCH') {
    const segs: [Point2D, Point2D][] = [];
    const pts = ent.points;
    for (let i = 0; i + 1 < pts.length; i++) {
      segs.push([pts[i], pts[i + 1]]);
    }
    if ((ent.type === 'LWPOLYLINE' && ent.closed) || (ent.type === 'SOLID' || ent.type === 'WIPEOUT')) {
      if (pts.length > 2) segs.push([pts[pts.length - 1], pts[0]]);
    }
    return segs;
  }
  if (ent.type === 'HATCH') {
    const segs: [Point2D, Point2D][] = [];
    for (const loop of ent.loops) {
      for (let i = 0; i < loop.length; i++) segs.push([loop[i], loop[(i + 1) % loop.length]]);
    }
    return segs;
  }
  return [];
}

export function hitTestEntity(ent: CadEntity, pt: Point2D, tolerance: number): number {
  const b = entityBounds(ent);
  if (
    pt.x < b.minX - tolerance ||
    pt.x > b.maxX + tolerance ||
    pt.y < b.minY - tolerance ||
    pt.y > b.maxY + tolerance
  ) {
    return Infinity;
  }
  if (ent.clipRegions && !isPointClippedVisible(pt, ent.clipRegions)) return Infinity;

  switch (ent.type) {
    case 'HATCH': {
      let best = Infinity;
      for (const [a, c] of extractLineSegments(ent)) {
        const d = pointToSegmentDist(pt, a, c).dist;
        if (d < best) best = d;
      }
      // Tapping inside a filled hatch selects it too
      if (best > tolerance && ent.loops.some((l) => l.length >= 3 && pointInPolygon(pt, l))) return tolerance * 0.9;
      return best;
    }
    case 'LINE':
      return pointToSegmentDist(pt, { x: ent.x1, y: ent.y1 }, { x: ent.x2, y: ent.y2 }).dist;
    case 'LWPOLYLINE':
    case 'SPLINE':
    case 'SKETCH':
    case 'REVCLOUD':
    case 'SOLID':
    case 'WIPEOUT': {
      let best = Infinity;
      for (const [a, c] of extractLineSegments(ent)) {
        const d = pointToSegmentDist(pt, a, c).dist;
        if (d < best) best = d;
      }
      return best;
    }
    case 'CIRCLE':
      return Math.abs(dist2D(pt, { x: ent.cx, y: ent.cy }) - ent.r);
    case 'ARC': {
      const d = Math.abs(dist2D(pt, { x: ent.cx, y: ent.cy }) - ent.r);
      if (d > tolerance) return Infinity;
      let ang = Math.atan2(pt.y - ent.cy, pt.x - ent.cx);
      let sa = ent.startAngle;
      let ea = ent.endAngle;
      while (ang < 0) ang += Math.PI * 2;
      while (sa < 0) sa += Math.PI * 2;
      while (ea < 0) ea += Math.PI * 2;
      const inArc = sa <= ea ? ang >= sa - 0.15 && ang <= ea + 0.15 : ang >= sa - 0.15 || ang <= ea + 0.15;
      return inArc ? d : Infinity;
    }
    case 'ELLIPSE': {
      const dx = pt.x - ent.cx;
      const dy = pt.y - ent.cy;
      const cos = Math.cos(-ent.rotation);
      const sin = Math.sin(-ent.rotation);
      const lx = dx * cos - dy * sin;
      const ly = dx * sin + dy * cos;
      const norm = Math.hypot(lx / (ent.rx || 1), ly / (ent.ry || 1));
      return Math.abs(norm - 1) * Math.min(ent.rx, ent.ry);
    }
    case 'TEXT':
      return Math.min(
        dist2D(pt, { x: ent.x, y: ent.y }),
        pointToSegmentDist(
          pt,
          { x: ent.x, y: ent.y },
          {
            x: ent.x + Math.cos(ent.rotation) * ent.text.length * ent.height * 0.6,
            y: ent.y + Math.sin(ent.rotation) * ent.text.length * ent.height * 0.6,
          }
        ).dist
      );
    case 'POINT':
      return dist2D(pt, { x: ent.x, y: ent.y });
    case 'DIMENSION':
      return Math.min(
        dist2D(pt, ent.textPos),
        pointToSegmentDist(pt, ent.p1, ent.textPos).dist,
        pointToSegmentDist(pt, ent.p2, ent.textPos).dist
      );
  }
}

export function findHitEntity(
  doc: CadDocument,
  pt: Point2D,
  tolerance: number,
  hideHatches = false
): CadEntity | null {
  const layerMap = buildLayerMap(doc.layers);
  const candidates = getSpatialIndex(doc.entities).query({
    minX: pt.x - tolerance,
    minY: pt.y - tolerance,
    maxX: pt.x + tolerance,
    maxY: pt.y + tolerance,
  });
  let bestEnt: CadEntity | null = null;
  let bestDist = tolerance;
  for (let i = candidates.length - 1; i >= 0; i--) {
    const ent = candidates[i];
    if ((hideHatches && ent.type === 'HATCH') || !isEntityVisibleOnLayers(ent, layerMap)) continue;
    const d = hitTestEntity(ent, pt, tolerance);
    if (d < bestDist) {
      bestDist = d;
      bestEnt = ent;
    }
  }
  return bestEnt;
}

export function findSnapPoint(
  doc: CadDocument,
  worldPt: Point2D,
  worldTolerance: number,
  options: { osnap: boolean; gridSnap: boolean; gridStep: number; anchor?: Point2D | null; hideHatches?: boolean }
): SnapResult | null {
  if (!options.osnap && !options.gridSnap) return null;

  let best: SnapResult | null = null;
  let bestScore = Infinity;

  let activeClip: CadEntity['clipRegions'] = undefined;
  const consider = (pt: Point2D, type: SnapResult['type'], priorityBias: number, entityId?: string) => {
    // Never snap to parts of an XCLIPped block that are clipped out
    if (activeClip && !isPointClippedVisible(pt, activeClip)) return;
    const d = dist2D(worldPt, pt);
    if (d <= worldTolerance && d + priorityBias < bestScore) {
      bestScore = d + priorityBias;
      best = { point: pt, type, entityId };
    }
  };

  if (options.osnap) {
    const layerMap = buildLayerMap(doc.layers);
    const candidates = getSpatialIndex(doc.entities).query({
      minX: worldPt.x - worldTolerance,
      minY: worldPt.y - worldTolerance,
      maxX: worldPt.x + worldTolerance,
      maxY: worldPt.y + worldTolerance,
    });
    const nearSegs: { a: Point2D; b: Point2D; id: string }[] = [];
    const anchor = options.anchor || null;

    const considerSegment = (a: Point2D, b: Point2D, entId: string) => {
      consider(a, 'end', 0, entId);
      consider(b, 'end', 0, entId);
      consider({ x: (a.x + b.x) / 2, y: (a.y + b.y) / 2 }, 'mid', worldTolerance * 0.14, entId);
      const near = pointToSegmentDist(worldPt, a, b);
      if (near.dist <= worldTolerance) {
        consider(near.proj, 'near', worldTolerance * 0.55, entId);
        if (nearSegs.length < 32) nearSegs.push({ a, b, id: entId });
      }
      // Perpendicular foot from anchor onto this segment (hugely helpful for Dim wall-to-wall!)
      if (anchor) {
        const perp = pointToSegmentDist(anchor, a, b);
        if (perp.t > 0.01 && perp.t < 0.99 && dist2D(anchor, perp.proj) > 1e-4) {
          consider(perp.proj, 'perp', worldTolerance * 0.12, entId);
        }
      }
    };

    for (let i = 0; i < candidates.length; i++) {
      const ent = candidates[i];
      if ((options.hideHatches && ent.type === 'HATCH') || !isEntityVisibleOnLayers(ent, layerMap)) continue;
      const b = entityBounds(ent);
      if (
        worldPt.x < b.minX - worldTolerance ||
        worldPt.x > b.maxX + worldTolerance ||
        worldPt.y < b.minY - worldTolerance ||
        worldPt.y > b.maxY + worldTolerance
      ) {
        continue;
      }
      activeClip = ent.clipRegions;

      if (ent.type === 'LINE') {
        considerSegment({ x: ent.x1, y: ent.y1 }, { x: ent.x2, y: ent.y2 }, ent.id);
      } else if (ent.type === 'LWPOLYLINE' || (ent.type === 'SOLID' || ent.type === 'WIPEOUT') || ent.type === 'HATCH') {
        const segs = extractLineSegments(ent);
        for (let k = 0; k < segs.length; k++) {
          considerSegment(segs[k][0], segs[k][1], ent.id);
        }
      } else if (ent.type === 'SPLINE' && ent.points.length >= 2) {
        consider(ent.points[0], 'end', 0, ent.id);
        consider(ent.points[ent.points.length - 1], 'end', 0, ent.id);
      } else if (ent.type === 'CIRCLE') {
        const c = { x: ent.cx, y: ent.cy };
        consider(c, 'center', worldTolerance * 0.05, ent.id);
        consider({ x: c.x + ent.r, y: c.y }, 'quad', worldTolerance * 0.2, ent.id);
        consider({ x: c.x - ent.r, y: c.y }, 'quad', worldTolerance * 0.2, ent.id);
        consider({ x: c.x, y: c.y + ent.r }, 'quad', worldTolerance * 0.2, ent.id);
        consider({ x: c.x, y: c.y - ent.r }, 'quad', worldTolerance * 0.2, ent.id);
        const ang = Math.atan2(worldPt.y - c.y, worldPt.x - c.x);
        consider({ x: c.x + Math.cos(ang) * ent.r, y: c.y + Math.sin(ang) * ent.r }, 'near', worldTolerance * 0.55, ent.id);
      } else if (ent.type === 'ARC') {
        const c = { x: ent.cx, y: ent.cy };
        consider(c, 'center', worldTolerance * 0.05, ent.id);
        consider({ x: c.x + Math.cos(ent.startAngle) * ent.r, y: c.y + Math.sin(ent.startAngle) * ent.r }, 'end', 0, ent.id);
        consider({ x: c.x + Math.cos(ent.endAngle) * ent.r, y: c.y + Math.sin(ent.endAngle) * ent.r }, 'end', 0, ent.id);
        let sweep = ent.endAngle - ent.startAngle;
        while (sweep <= 0) sweep += Math.PI * 2;
        const midAng = ent.startAngle + sweep / 2;
        consider({ x: c.x + Math.cos(midAng) * ent.r, y: c.y + Math.sin(midAng) * ent.r }, 'mid', worldTolerance * 0.14, ent.id);
      } else if (ent.type === 'POINT') {
        consider({ x: ent.x, y: ent.y }, 'end', 0, ent.id);
      }
    }

    activeClip = undefined;
    // Intersections among nearby segments
    for (let i = 0; i < nearSegs.length; i++) {
      for (let j = i + 1; j < nearSegs.length; j++) {
        if (nearSegs[i].id === nearSegs[j].id) continue;
        const inter = segmentIntersection(nearSegs[i].a, nearSegs[i].b, nearSegs[j].a, nearSegs[j].b);
        if (inter) {
          consider(inter, 'int', worldTolerance * 0.02, nearSegs[i].id);
        }
      }
    }
  }

  if (!best && options.gridSnap && options.gridStep > 0) {
    const gx = Math.round(worldPt.x / options.gridStep) * options.gridStep;
    const gy = Math.round(worldPt.y / options.gridStep) * options.gridStep;
    consider({ x: gx, y: gy }, 'grid', worldTolerance * 0.8);
  }

  return best;
}

export function applyOrtho(base: Point2D, pt: Point2D): Point2D {
  const dx = Math.abs(pt.x - base.x);
  const dy = Math.abs(pt.y - base.y);
  return dx >= dy ? { x: pt.x, y: base.y } : { x: base.x, y: pt.y };
}

export function formatDimValue(rawValue: number, settings: DimSettings, isAngle = false): string {
  if (isAngle) {
    return `${rawValue.toFixed(Math.min(settings.precision, 2))}°`;
  }
  const scaled = rawValue * settings.scaleFactor;
  const txt = Number(scaled.toFixed(settings.precision)).toString();
  return settings.unit === 'mm' ? txt : `${txt} ${settings.unit}`;
}

export function polygonAreaAndPerimeter(points: Point2D[]): { area: number; perimeter: number } {
  if (points.length < 2) return { area: 0, perimeter: 0 };
  let perimeter = 0;
  let area2 = 0;
  for (let i = 0; i < points.length; i++) {
    const a = points[i];
    const b = points[(i + 1) % points.length];
    if (i < points.length - 1 || points.length >= 3) {
      perimeter += dist2D(a, b);
    }
    area2 += a.x * b.y - b.x * a.y;
  }
  return { area: Math.abs(area2) / 2, perimeter };
}

export function entityLengthOrArea(ent: CadEntity): { length?: number; area?: number } {
  switch (ent.type) {
    case 'LINE':
      return { length: dist2D({ x: ent.x1, y: ent.y1 }, { x: ent.x2, y: ent.y2 }) };
    case 'CIRCLE':
      return { length: 2 * Math.PI * ent.r, area: Math.PI * ent.r * ent.r };
    case 'ARC': {
      let sweep = ent.endAngle - ent.startAngle;
      while (sweep <= 0) sweep += Math.PI * 2;
      return { length: sweep * ent.r };
    }
    case 'LWPOLYLINE': {
      let len = 0;
      for (let i = 0; i + 1 < ent.points.length; i++) len += dist2D(ent.points[i], ent.points[i + 1]);
      if (ent.closed && ent.points.length > 2) {
        len += dist2D(ent.points[ent.points.length - 1], ent.points[0]);
        return { length: len, area: polygonAreaAndPerimeter(ent.points).area };
      }
      return { length: len };
    }
    default:
      return {};
  }
}

export function translateEntity(ent: CadEntity, dx: number, dy: number, clone = false): CadEntity {
  const id = clone ? createEntityId() : ent.id;
  switch (ent.type) {
    case 'LINE':
      return { ...ent, id, x1: ent.x1 + dx, y1: ent.y1 + dy, x2: ent.x2 + dx, y2: ent.y2 + dy };
    case 'LWPOLYLINE':
      return { ...ent, id, points: ent.points.map((p) => ({ ...p, x: p.x + dx, y: p.y + dy })) };
    case 'CIRCLE':
    case 'ARC':
    case 'ELLIPSE':
      return { ...ent, id, cx: ent.cx + dx, cy: ent.cy + dy };
    case 'TEXT':
    case 'POINT':
      return { ...ent, id, x: ent.x + dx, y: ent.y + dy };
    case 'SPLINE':
    case 'SOLID':
    case 'WIPEOUT':
    case 'SKETCH':
    case 'REVCLOUD':
      return { ...ent, id, points: ent.points.map((p) => ({ x: p.x + dx, y: p.y + dy })) };
    case 'HATCH':
      return { ...ent, id, clipRegions: undefined, loops: ent.loops.map((l) => l.map((p) => ({ x: p.x + dx, y: p.y + dy }))), patternLines: transformHatchPattern(ent.patternLines, (x, y) => ({ x: x + dx, y: y + dy }), (x, y) => ({ x, y })) };
    case 'DIMENSION':
      return {
        ...ent,
        id,
        p1: { x: ent.p1.x + dx, y: ent.p1.y + dy },
        p2: { x: ent.p2.x + dx, y: ent.p2.y + dy },
        p3: ent.p3 ? { x: ent.p3.x + dx, y: ent.p3.y + dy } : undefined,
        textPos: { x: ent.textPos.x + dx, y: ent.textPos.y + dy },
      };
  }
}

export function rotateEntity(ent: CadEntity, origin: Point2D, angleRad: number): CadEntity {
  const cos = Math.cos(angleRad);
  const sin = Math.sin(angleRad);
  const rp = (p: Point2D): Point2D => ({
    x: origin.x + (p.x - origin.x) * cos - (p.y - origin.y) * sin,
    y: origin.y + (p.x - origin.x) * sin + (p.y - origin.y) * cos,
  });

  switch (ent.type) {
    case 'LINE': {
      const a = rp({ x: ent.x1, y: ent.y1 });
      const b = rp({ x: ent.x2, y: ent.y2 });
      return { ...ent, x1: a.x, y1: a.y, x2: b.x, y2: b.y };
    }
    case 'LWPOLYLINE':
      return { ...ent, points: ent.points.map((p) => ({ ...p, ...rp(p) })) };
    case 'CIRCLE': {
      const c = rp({ x: ent.cx, y: ent.cy });
      return { ...ent, cx: c.x, cy: c.y };
    }
    case 'ARC': {
      const c = rp({ x: ent.cx, y: ent.cy });
      return { ...ent, cx: c.x, cy: c.y, startAngle: ent.startAngle + angleRad, endAngle: ent.endAngle + angleRad };
    }
    case 'ELLIPSE': {
      const c = rp({ x: ent.cx, y: ent.cy });
      return { ...ent, cx: c.x, cy: c.y, rotation: ent.rotation + angleRad };
    }
    case 'TEXT': {
      const p = rp({ x: ent.x, y: ent.y });
      return { ...ent, x: p.x, y: p.y, rotation: ent.rotation + angleRad };
    }
    case 'POINT': {
      const p = rp({ x: ent.x, y: ent.y });
      return { ...ent, x: p.x, y: p.y };
    }
    case 'SPLINE':
    case 'SOLID':
    case 'WIPEOUT':
    case 'SKETCH':
    case 'REVCLOUD':
      return { ...ent, points: ent.points.map(rp) };
    case 'HATCH':
      return { ...ent, loops: ent.loops.map((l) => l.map(rp)), patternLines: transformHatchPattern(ent.patternLines, (x, y) => rp({ x, y })) };
    case 'DIMENSION':
      return {
        ...ent,
        p1: rp(ent.p1),
        p2: rp(ent.p2),
        p3: ent.p3 ? rp(ent.p3) : undefined,
        textPos: rp(ent.textPos),
      };
  }
}

export function scaleEntity(ent: CadEntity, origin: Point2D, factor: number): CadEntity {
  const f = Math.max(0.001, factor);
  const sp = (p: Point2D): Point2D => ({
    x: origin.x + (p.x - origin.x) * f,
    y: origin.y + (p.y - origin.y) * f,
  });

  switch (ent.type) {
    case 'LINE': {
      const a = sp({ x: ent.x1, y: ent.y1 });
      const b = sp({ x: ent.x2, y: ent.y2 });
      return { ...ent, x1: a.x, y1: a.y, x2: b.x, y2: b.y };
    }
    case 'LWPOLYLINE':
      return { ...ent, points: ent.points.map((p) => ({ ...p, ...sp(p) })) };
    case 'CIRCLE':
    case 'ARC': {
      const c = sp({ x: ent.cx, y: ent.cy });
      return { ...ent, cx: c.x, cy: c.y, r: ent.r * f };
    }
    case 'ELLIPSE': {
      const c = sp({ x: ent.cx, y: ent.cy });
      return { ...ent, cx: c.x, cy: c.y, rx: ent.rx * f, ry: ent.ry * f };
    }
    case 'TEXT': {
      const p = sp({ x: ent.x, y: ent.y });
      return { ...ent, x: p.x, y: p.y, height: ent.height * f };
    }
    case 'POINT': {
      const p = sp({ x: ent.x, y: ent.y });
      return { ...ent, x: p.x, y: p.y };
    }
    case 'SPLINE':
    case 'SOLID':
    case 'WIPEOUT':
    case 'SKETCH':
    case 'REVCLOUD':
      return { ...ent, points: ent.points.map(sp) };
    case 'HATCH':
      return { ...ent, loops: ent.loops.map((l) => l.map(sp)), patternLines: transformHatchPattern(ent.patternLines, (x, y) => sp({ x, y })) };
    case 'DIMENSION':
      return {
        ...ent,
        p1: sp(ent.p1),
        p2: sp(ent.p2),
        p3: ent.p3 ? sp(ent.p3) : undefined,
        textPos: sp(ent.textPos),
        value: ent.dimType === 'angular' ? ent.value : ent.value * f,
      };
  }
}

export function mirrorEntity(ent: CadEntity, a: Point2D, b: Point2D): CadEntity {
  const dx = b.x - a.x;
  const dy = b.y - a.y;
  const len2 = dx * dx + dy * dy;
  if (len2 < 1e-10) return ent;
  const mp = (p: Point2D): Point2D => {
    const t = ((p.x - a.x) * dx + (p.y - a.y) * dy) / len2;
    const px = a.x + t * dx;
    const py = a.y + t * dy;
    return { x: 2 * px - p.x, y: 2 * py - p.y };
  };
  const id = createEntityId();

  switch (ent.type) {
    case 'LINE': {
      const p1 = mp({ x: ent.x1, y: ent.y1 });
      const p2 = mp({ x: ent.x2, y: ent.y2 });
      return { ...ent, id, x1: p1.x, y1: p1.y, x2: p2.x, y2: p2.y };
    }
    case 'LWPOLYLINE':
      return {
        ...ent,
        id,
        points: ent.points.map((p) => ({ ...mp(p), bulge: p.bulge ? -p.bulge : undefined })),
      };
    case 'CIRCLE': {
      const c = mp({ x: ent.cx, y: ent.cy });
      return { ...ent, id, cx: c.x, cy: c.y };
    }
    case 'ARC': {
      const c = mp({ x: ent.cx, y: ent.cy });
      const axisAngle = Math.atan2(dy, dx);
      return {
        ...ent,
        id,
        cx: c.x,
        cy: c.y,
        startAngle: 2 * axisAngle - ent.endAngle,
        endAngle: 2 * axisAngle - ent.startAngle,
      };
    }
    case 'TEXT': {
      const p = mp({ x: ent.x, y: ent.y });
      return { ...ent, id, x: p.x, y: p.y };
    }
    case 'POINT': {
      const p = mp({ x: ent.x, y: ent.y });
      return { ...ent, id, x: p.x, y: p.y };
    }
    case 'SPLINE':
    case 'SOLID':
    case 'WIPEOUT':
    case 'SKETCH':
    case 'REVCLOUD':
      return { ...ent, id, points: ent.points.map(mp) };
    case 'HATCH':
      return { ...ent, id, loops: ent.loops.map((l) => l.map(mp)), patternLines: transformHatchPattern(ent.patternLines, (x, y) => mp({ x, y })) };
    case 'ELLIPSE': {
      const c = mp({ x: ent.cx, y: ent.cy });
      const axisAngle = Math.atan2(dy, dx);
      return { ...ent, id, cx: c.x, cy: c.y, rotation: 2 * axisAngle - ent.rotation };
    }
    case 'DIMENSION':
      return {
        ...ent,
        id,
        p1: mp(ent.p1),
        p2: mp(ent.p2),
        p3: ent.p3 ? mp(ent.p3) : undefined,
        textPos: mp(ent.textPos),
      };
  }
}

export function offsetEntity(ent: CadEntity, sidePoint: Point2D, distance: number): CadEntity | null {
  if (distance <= 0) return null;
  if (ent.type === 'LINE') {
    const dx = ent.x2 - ent.x1;
    const dy = ent.y2 - ent.y1;
    const len = Math.hypot(dx, dy);
    if (len < 1e-9) return null;
    const nx = -dy / len;
    const ny = dx / len;
    const side = (sidePoint.x - ent.x1) * nx + (sidePoint.y - ent.y1) * ny >= 0 ? 1 : -1;
    return {
      ...ent,
      id: createEntityId(),
      x1: ent.x1 + nx * distance * side,
      y1: ent.y1 + ny * distance * side,
      x2: ent.x2 + nx * distance * side,
      y2: ent.y2 + ny * distance * side,
    };
  }
  if (ent.type === 'CIRCLE') {
    const d = dist2D(sidePoint, { x: ent.cx, y: ent.cy });
    const newR = d >= ent.r ? ent.r + distance : Math.max(0.5, ent.r - distance);
    return { ...ent, id: createEntityId(), r: newR };
  }
  if (ent.type === 'LWPOLYLINE' && ent.points.length >= 2) {
    // Simple parallel vertex offset
    const pts = ent.points;
    const cx = pts.reduce((s, p) => s + p.x, 0) / pts.length;
    const cy = pts.reduce((s, p) => s + p.y, 0) / pts.length;
    const outDist = dist2D(sidePoint, { x: cx, y: cy });
    const avgDist = pts.reduce((s, p) => s + dist2D(p, { x: cx, y: cy }), 0) / pts.length || 1;
    const sign = outDist >= avgDist ? 1 : -1;
    const newPts: PolyVertex[] = pts.map((p) => {
      const vx = p.x - cx;
      const vy = p.y - cy;
      const l = Math.hypot(vx, vy) || 1;
      return { x: p.x + (vx / l) * distance * sign, y: p.y + (vy / l) * distance * sign, bulge: p.bulge };
    });
    return { ...ent, id: createEntityId(), points: newPts };
  }
  return null;
}

export function trimLineEntity(doc: CadDocument, target: CadEntity, clickPt: Point2D): CadEntity[] | null {
  if (target.type !== 'LINE') return null;
  const a = { x: target.x1, y: target.y1 };
  const b = { x: target.x2, y: target.y2 };
  const dx = b.x - a.x;
  const dy = b.y - a.y;
  const len2 = dx * dx + dy * dy;
  if (len2 < 1e-9) return null;

  const layerMap = buildLayerMap(doc.layers);
  const cutTs: number[] = [0, 1];

  for (const other of doc.entities) {
    if (other.id === target.id || !isEntityVisibleOnLayers(other, layerMap)) continue;
    for (const [o1, o2] of extractLineSegments(other)) {
      const inter = segmentIntersection(a, b, o1, o2);
      if (inter) {
        const t = ((inter.x - a.x) * dx + (inter.y - a.y) * dy) / len2;
        if (t > 1e-4 && t < 1 - 1e-4) cutTs.push(t);
      }
    }
  }
  if (cutTs.length <= 2) return null;
  cutTs.sort((x, y) => x - y);

  const clickT = Math.max(0, Math.min(1, ((clickPt.x - a.x) * dx + (clickPt.y - a.y) * dy) / len2));
  let removeIdx = -1;
  for (let i = 0; i + 1 < cutTs.length; i++) {
    if (clickT >= cutTs[i] && clickT <= cutTs[i + 1]) {
      removeIdx = i;
      break;
    }
  }
  if (removeIdx === -1) return null;

  const results: CadEntity[] = [];
  if (cutTs[removeIdx] > 1e-4) {
    const tEnd = cutTs[removeIdx];
    results.push({
      ...target,
      id: createEntityId(),
      x1: a.x,
      y1: a.y,
      x2: a.x + dx * tEnd,
      y2: a.y + dy * tEnd,
    });
  }
  if (cutTs[removeIdx + 1] < 1 - 1e-4) {
    const tStart = cutTs[removeIdx + 1];
    results.push({
      ...target,
      id: createEntityId(),
      x1: a.x + dx * tStart,
      y1: a.y + dy * tStart,
      x2: b.x,
      y2: b.y,
    });
  }
  return results;
}

export function parsePrecisionInput(
  raw: string,
  anchor: Point2D | null,
  cursorDir: Point2D | null
): Point2D | null {
  const s = raw.trim();
  if (!s) return null;

  // Polar: @dist<angleDeg
  const polar = s.match(/^@?\s*(-?\d+(?:\.\d+)?)\s*<\s*(-?\d+(?:\.\d+)?)$/);
  if (polar && anchor) {
    const d = parseFloat(polar[1]);
    const rad = (parseFloat(polar[2]) * Math.PI) / 180;
    return { x: anchor.x + Math.cos(rad) * d, y: anchor.y + Math.sin(rad) * d };
  }

  // Relative cartesian: @dx,dy
  const rel = s.match(/^@\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)$/);
  if (rel && anchor) {
    return { x: anchor.x + parseFloat(rel[1]), y: anchor.y + parseFloat(rel[2]) };
  }

  // Absolute cartesian: x,y
  const abs = s.match(/^(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)$/);
  if (abs) {
    return { x: parseFloat(abs[1]), y: parseFloat(abs[2]) };
  }

  // Direct distance along current direction: e.g. "2500"
  const single = s.match(/^(-?\d+(?:\.\d+)?)$/);
  if (single && anchor) {
    const d = parseFloat(single[1]);
    let angle = 0;
    if (cursorDir && dist2D(anchor, cursorDir) > 1e-6) {
      angle = Math.atan2(cursorDir.y - anchor.y, cursorDir.x - anchor.x);
    }
    return { x: anchor.x + Math.cos(angle) * d, y: anchor.y + Math.sin(angle) * d };
  }

  return null;
}

export function isLayerLocked(layers: CadLayer[], layerName: string): boolean {
  return layers.some((l) => l.name === layerName && l.locked);
}
