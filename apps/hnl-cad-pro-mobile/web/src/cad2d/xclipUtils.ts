import { Bounds2D, CadEntity, ClipRegion, Point2D } from './types';

// 2D affine matrix [a, b, c, d, tx, ty] mapping (x,y) -> (a*x + c*y + tx, b*x + d*y + ty)
export type Mat2D = [number, number, number, number, number, number];
export const IDENTITY_MAT2D: Mat2D = [1, 0, 0, 1, 0, 0];

export function mulMat2D(m1: Mat2D, m2: Mat2D): Mat2D {
  return [
    m1[0] * m2[0] + m1[2] * m2[1],
    m1[1] * m2[0] + m1[3] * m2[1],
    m1[0] * m2[2] + m1[2] * m2[3],
    m1[1] * m2[2] + m1[3] * m2[3],
    m1[0] * m2[4] + m1[2] * m2[5] + m1[4],
    m1[1] * m2[4] + m1[3] * m2[5] + m1[5],
  ];
}

export function applyMat2D(m: Mat2D, x: number, y: number): Point2D {
  return { x: m[0] * x + m[2] * y + m[4], y: m[1] * x + m[3] * y + m[5] };
}

export function invertMat2D(m: Mat2D): Mat2D | null {
  const det = m[0] * m[3] - m[1] * m[2];
  if (Math.abs(det) < 1e-12) return null;
  const invD = 1 / det;
  const a = m[3] * invD;
  const b = -m[1] * invD;
  const c = -m[2] * invD;
  const d = m[0] * invD;
  const tx = -(a * m[4] + c * m[5]);
  const ty = -(b * m[4] + d * m[5]);
  return [a, b, c, d, tx, ty];
}

/**
 * Convert AutoCAD 3x4 row-major matrix (12 doubles: [m00, m01, m02, tx, m10, m11, m12, ty, ...])
 * into our 2D affine matrix [a, b, c, d, tx, ty].
 */
export function mat4x3ToMat2D(arr?: number[] | null): Mat2D | null {
  if (!Array.isArray(arr) || arr.length < 8) return null;
  const a = arr[0];
  const c = arr[1];
  const tx = arr[3];
  const b = arr[4];
  const d = arr[5];
  const ty = arr[7];
  if (
    !Number.isFinite(a) ||
    !Number.isFinite(b) ||
    !Number.isFinite(c) ||
    !Number.isFinite(d) ||
    !Number.isFinite(tx) ||
    !Number.isFinite(ty)
  ) {
    return null;
  }
  // Reject all-zero uninitialized matrix
  if (Math.abs(a) + Math.abs(b) + Math.abs(c) + Math.abs(d) < 1e-12) return null;
  return [a, b, c, d, tx, ty];
}

export interface SpatialFilterData {
  vertices: Point2D[];
  enabled: boolean;
  inverted?: boolean;
  origin?: { x: number; y: number; z?: number };
  extrusion?: { x: number; y: number; z: number };
  transformMatrix?: number[]; // WCS -> clip OCS (12 doubles)
  invertBlockMatrix?: number[]; // WCS -> block local (12 doubles)
}

/**
 * Compute world-space 2D clipping polygon for an AutoCAD XCLIP (SPATIAL_FILTER) attached to an INSERT.
 * Follows the official AutoCAD SPATIAL_FILTER transform chain (verified against ezdxf PR #1432):
 *   P_world = M_parent * M_insert_current * M_invertBlock * inv(M_transform) * P_vertex
 */
export function buildXClipRegion(
  filter: SpatialFilterData,
  insertLocalMat: Mat2D,
  parentMat: Mat2D
): ClipRegion | null {
  if (!filter.enabled || !filter.vertices || filter.vertices.length < 2) return null;

  // AutoCAD represents rectangular XCLIPs with exactly 2 diagonal corner vertices
  let rawVerts: Point2D[];
  if (filter.vertices.length === 2) {
    const [p0, p1] = filter.vertices;
    rawVerts = [
      { x: p0.x, y: p0.y },
      { x: p1.x, y: p0.y },
      { x: p1.x, y: p1.y },
      { x: p0.x, y: p1.y },
    ];
  } else {
    rawVerts = filter.vertices.map((v) => ({ x: v.x, y: v.y }));
  }

  // Handle inverted Z extrusion (OCS X-flip)
  if (filter.extrusion && filter.extrusion.z < -0.5) {
    rawVerts = rawVerts.map((v) => ({ x: -v.x, y: v.y }));
  }

  // Step 1: clip boundary OCS -> WCS at creation time = inv(transformMatrix)
  const mTransform = mat4x3ToMat2D(filter.transformMatrix);
  let mClipToWcs: Mat2D = IDENTITY_MAT2D;
  if (mTransform) {
    const invT = invertMat2D(mTransform);
    if (invT) {
      mClipToWcs = invT;
    }
  } else if (filter.origin && (filter.origin.x || filter.origin.y)) {
    mClipToWcs = [1, 0, 0, 1, filter.origin.x, filter.origin.y];
  }

  // Step 2: WCS at creation time -> block space = invertBlockMatrix
  const mInvBlock = mat4x3ToMat2D(filter.invertBlockMatrix);

  // Step 3: block space -> current world space = parentMat * insertLocalMat
  let totalMat: Mat2D;
  if (mInvBlock) {
    totalMat = mulMat2D(mulMat2D(parentMat, insertLocalMat), mulMat2D(mInvBlock, mClipToWcs));
  } else {
    // Fallback if invertBlockMatrix wasn't stored: vertices are already in parent/WCS space
    totalMat = mulMat2D(parentMat, mClipToWcs);
  }

  const worldPoly = rawVerts.map((v) => applyMat2D(totalMat, v.x, v.y));

  // Sanity check: polygon must have non-zero area
  let area2 = 0;
  for (let i = 0; i < worldPoly.length; i++) {
    const a = worldPoly[i];
    const b = worldPoly[(i + 1) % worldPoly.length];
    area2 += a.x * b.y - b.x * a.y;
  }
  if (Math.abs(area2) < 1e-8) return null;

  return { polygon: worldPoly, inverted: !!filter.inverted };
}

export function polygonBounds(poly: Point2D[]): Bounds2D {
  let minX = Infinity;
  let minY = Infinity;
  let maxX = -Infinity;
  let maxY = -Infinity;
  for (const p of poly) {
    if (p.x < minX) minX = p.x;
    if (p.y < minY) minY = p.y;
    if (p.x > maxX) maxX = p.x;
    if (p.y > maxY) maxY = p.y;
  }
  return { minX, minY, maxX, maxY };
}

export function pointInPolygon(pt: Point2D, poly: Point2D[]): boolean {
  let inside = false;
  const n = poly.length;
  for (let i = 0, j = n - 1; i < n; j = i++) {
    const xi = poly[i].x;
    const yi = poly[i].y;
    const xj = poly[j].x;
    const yj = poly[j].y;
    const intersect = yi > pt.y !== yj > pt.y && pt.x < ((xj - xi) * (pt.y - yi)) / (yj - yi + 1e-18) + xi;
    if (intersect) inside = !inside;
  }
  return inside;
}

export function isPointClippedVisible(pt: Point2D, clipRegions?: ClipRegion[]): boolean {
  if (!clipRegions || clipRegions.length === 0) return true;
  for (const r of clipRegions) {
    const inside = pointInPolygon(pt, r.polygon);
    if (r.inverted ? inside : !inside) return false;
  }
  return true;
}

/**
 * Fast conservative entity bounding box for XCLIP culling during parsing
 */
function quickEntityBounds(ent: CadEntity): Bounds2D | null {
  switch (ent.type) {
    case 'LINE':
      return {
        minX: Math.min(ent.x1, ent.x2),
        minY: Math.min(ent.y1, ent.y2),
        maxX: Math.max(ent.x1, ent.x2),
        maxY: Math.max(ent.y1, ent.y2),
      };
    case 'CIRCLE':
    case 'ARC':
      return { minX: ent.cx - ent.r, minY: ent.cy - ent.r, maxX: ent.cx + ent.r, maxY: ent.cy + ent.r };
    case 'ELLIPSE': {
      const m = Math.max(ent.rx, ent.ry);
      return { minX: ent.cx - m, minY: ent.cy - m, maxX: ent.cx + m, maxY: ent.cy + m };
    }
    case 'POINT':
      return { minX: ent.x, minY: ent.y, maxX: ent.x, maxY: ent.y };
    case 'TEXT': {
      const estW = Math.max(ent.height, ent.text.length * ent.height * 0.65);
      return { minX: ent.x - estW, minY: ent.y - ent.height * 2, maxX: ent.x + estW, maxY: ent.y + ent.height * 2 };
    }
    case 'LWPOLYLINE':
    case 'SPLINE':
    case 'SOLID':
    case 'WIPEOUT':
    case 'REVCLOUD':
    case 'SKETCH':
      return ent.points.length > 0 ? polygonBounds(ent.points) : null;
    case 'HATCH': {
      let minX = Infinity, minY = Infinity, maxX = -Infinity, maxY = -Infinity;
      for (const loop of ent.loops) {
        for (const p of loop) {
          if (p.x < minX) minX = p.x;
          if (p.y < minY) minY = p.y;
          if (p.x > maxX) maxX = p.x;
          if (p.y > maxY) maxY = p.y;
        }
      }
      return Number.isFinite(minX) ? { minX, minY, maxX, maxY } : null;
    }
    case 'DIMENSION':
      return {
        minX: Math.min(ent.p1.x, ent.p2.x, ent.textPos.x),
        minY: Math.min(ent.p1.y, ent.p2.y, ent.textPos.y),
        maxX: Math.max(ent.p1.x, ent.p2.x, ent.textPos.x),
        maxY: Math.max(ent.p1.y, ent.p2.y, ent.textPos.y),
      };
  }
}

function isBoxFullyInsidePolygon(b: Bounds2D, poly: Point2D[]): boolean {
  // Fast check: all 4 AABB corners inside polygon AND no polygon edge intersects AABB interior
  const corners: Point2D[] = [
    { x: b.minX, y: b.minY },
    { x: b.maxX, y: b.minY },
    { x: b.maxX, y: b.maxY },
    { x: b.minX, y: b.maxY },
  ];
  for (const c of corners) {
    if (!pointInPolygon(c, poly)) return false;
  }
  // Ensure no polygon vertex sits strictly inside the AABB (concavity check)
  for (const v of poly) {
    if (v.x > b.minX && v.x < b.maxX && v.y > b.minY && v.y < b.maxY) return false;
  }
  return true;
}

/**
 * Filter & tag a list of expanded block entities against an XCLIP ClipRegion.
 * - Drops entities completely outside a non-inverted XCLIP (massive speedup & clean Zoom Fit!)
 * - Leaves entities completely inside untouched (zero ctx.clip() runtime cost!)
 * - Attaches `clipRegions` to straddling entities (or any entity inside an inverted XCLIP) for exact pixel-level clipping!
 */
export function applyXClipToEntities(entities: CadEntity[], region: ClipRegion): CadEntity[] {
  const polyB = polygonBounds(region.polygon);
  const kept: CadEntity[] = [];

  for (const ent of entities) {
    const b = quickEntityBounds(ent);
    if (!b) {
      kept.push(ent);
      continue;
    }

    const overlapsAabb = !(b.maxX < polyB.minX || b.minX > polyB.maxX || b.maxY < polyB.minY || b.minY > polyB.maxY);

    if (!region.inverted) {
      // Normal XCLIP: keep inside polygon, drop outside
      if (!overlapsAabb) continue; // 100% outside -> cull immediately!

      // Extra fast cull for POINT / TEXT center completely outside polygon
      if (ent.type === 'POINT' && !pointInPolygon({ x: ent.x, y: ent.y }, region.polygon)) {
        continue;
      }

      if (isBoxFullyInsidePolygon(b, region.polygon)) {
        kept.push(ent); // 100% inside -> no clip overhead needed!
      } else {
        kept.push({
          ...ent,
          clipRegions: ent.clipRegions ? [...ent.clipRegions, region] : [region],
        });
      }
    } else {
      // Inverted XCLIP: hide inside polygon, keep outside
      if (!overlapsAabb) {
        kept.push(ent); // 100% outside hole -> visible with no clip overhead!
      } else if (isBoxFullyInsidePolygon(b, region.polygon)) {
        continue; // 100% inside inverted hole -> cull immediately!
      } else {
        kept.push({
          ...ent,
          clipRegions: ent.clipRegions ? [...ent.clipRegions, region] : [region],
        });
      }
    }
  }

  return kept;
}

/**
 * Convert an AutoCAD LTYPE pattern array (positive=dash, negative=gap, 0=dot) into crisp screen px dashes.
 */
export function ltypePatternToScreenDash(pattern?: number[] | null): number[] | undefined {
  if (!Array.isArray(pattern) || pattern.length < 2) return undefined;
  // Find smallest non-zero positive/negative magnitude to normalize to ~4-14px on screen
  const nonZero = pattern.map((v) => Math.abs(v)).filter((v) => v > 1e-6);
  if (nonZero.length === 0) return undefined;
  const minVal = Math.min(...nonZero);
  const scale = 4.5 / minVal;
  const out: number[] = [];
  for (const v of pattern) {
    if (Math.abs(v) < 1e-6) {
      out.push(2); // Dot
    } else {
      out.push(Math.max(2, Math.min(24, Math.abs(v) * scale)));
    }
  }
  if (out.length % 2 === 1) out.push(4);
  return out;
}

/** Resolve INSERT -> SPATIAL_FILTER links from DICTIONARY / SPATIAL_FILTER / XRECORD objects (shared by DWG + DXF). */
// eslint-disable-next-line @typescript-eslint/no-explicit-any
export function buildXClipMapsFromObjects(objectsAny: any) {
  const dictXClipMap = new Map<string, SpatialFilterData>();
  const insertXClipMap = new Map<string, SpatialFilterData>();

  const dicts: Array<{ handle?: string; ownerHandle?: string; entries?: Record<string, string> }> =
    Array.isArray(objectsAny.DICTIONARY) ? objectsAny.DICTIONARY : [];
  const filters: Array<Record<string, unknown>> =
    Array.isArray(objectsAny.SPATIAL_FILTER) ? objectsAny.SPATIAL_FILTER : [];
  const xrecords: Array<{ handle?: string; ownerHandle?: string; data?: Array<{ code: number; value: unknown }> }> =
    Array.isArray(objectsAny.XRECORD) ? objectsAny.XRECORD : [];

  if (filters.length === 0) return { dictXClipMap, insertXClipMap };

  const dictByHandle = new Map<string, { handle: string; ownerHandle: string; entries: Record<string, string> }>();
  for (const d of dicts) {
    const h = String(d.handle || '').toUpperCase();
    if (!h) continue;
    dictByHandle.set(h, {
      handle: h,
      ownerHandle: String(d.ownerHandle || '').toUpperCase(),
      entries: d.entries || {},
    });
  }

  // Detect any inverted XCLIP flags stored in XRECORDs owned by ACAD_FILTER / SPATIAL_FILTER dictionaries
  const invertedOwnerHandles = new Set<string>();
  for (const xr of xrecords) {
    const ownerH = String(xr.ownerHandle || '').toUpperCase();
    if (!ownerH) continue;
    const hasInvertFlag = Array.isArray(xr.data) && xr.data.some((item) => item.code === 290 && Boolean(item.value));
    if (hasInvertFlag) invertedOwnerHandles.add(ownerH);
  }

  const filterByHandle = new Map<string, SpatialFilterData>();
  for (const f of filters) {
    const h = String(f.handle || '').toUpperCase();
    const ownerH = String(f.ownerHandle || '').toUpperCase();
    const verts = Array.isArray(f.vertices)
      ? (f.vertices as Array<{ x: number; y: number }>).map((v) => ({ x: Number(v.x) || 0, y: Number(v.y) || 0 }))
      : [];
    if (verts.length < 2) continue;

    // Check if an ACAD_XCLIP_INVERTED XRECORD is attached to this SPATIAL_FILTER's parent dictionary
    const parentDict = ownerH ? dictByHandle.get(ownerH) : undefined;
    let isInverted = invertedOwnerHandles.has(ownerH);
    if (parentDict && !isInverted) {
      for (const [k, v] of Object.entries(parentDict.entries)) {
        if (k.toUpperCase().includes('INVERT')) {
          const xrH = String(v || '').toUpperCase();
          if (invertedOwnerHandles.has(xrH) || invertedOwnerHandles.has(ownerH)) {
            isInverted = true;
          }
        }
      }
    }

    const sfData: SpatialFilterData = {
      vertices: verts,
      // In LibreDWG, clipBoundaryVisible maps to DXF code 71 (display_boundary_on / clip enabled)
      enabled: f.clipBoundaryVisible !== false,
      inverted: isInverted,
      origin: f.origin as { x: number; y: number; z?: number } | undefined,
      extrusion: f.extrusionDirection as { x: number; y: number; z: number } | undefined,
      transformMatrix: Array.isArray(f.matrix) ? (f.matrix as number[]) : undefined,
      invertBlockMatrix: Array.isArray(f.invertBlockMatrix) ? (f.invertBlockMatrix as number[]) : undefined,
    };

    if (h) filterByHandle.set(h, sfData);

    // Walk backward: SPATIAL_FILTER -> ACAD_FILTER dict -> INSERT xdictionary -> INSERT handle
    if (parentDict) {
      const extDict = parentDict.ownerHandle ? dictByHandle.get(parentDict.ownerHandle) : undefined;
      if (extDict) {
        dictXClipMap.set(extDict.handle, sfData);
        if (extDict.ownerHandle) insertXClipMap.set(extDict.ownerHandle, sfData);
      } else {
        dictXClipMap.set(parentDict.handle, sfData);
        if (parentDict.ownerHandle) insertXClipMap.set(parentDict.ownerHandle, sfData);
      }
    }
  }

  // Forward walk: extDict['ACAD_FILTER'] -> filterDict['SPATIAL'] -> SPATIAL_FILTER
  for (const extDict of dictByHandle.values()) {
    let acadFilterHandle = '';
    for (const [k, v] of Object.entries(extDict.entries)) {
      if (k.toUpperCase() === 'ACAD_FILTER') {
        acadFilterHandle = String(v || '').toUpperCase();
        break;
      }
    }
    if (!acadFilterHandle) continue;
    const filterDict = dictByHandle.get(acadFilterHandle);
    if (!filterDict) continue;
    let spatialHandle = '';
    for (const [k, v] of Object.entries(filterDict.entries)) {
      if (k.toUpperCase() === 'SPATIAL') {
        spatialHandle = String(v || '').toUpperCase();
        break;
      }
    }
    if (!spatialHandle) continue;
    const sfData = filterByHandle.get(spatialHandle);
    if (sfData) {
      dictXClipMap.set(extDict.handle, sfData);
      if (extDict.ownerHandle) insertXClipMap.set(extDict.ownerHandle, sfData);
    }
  }

  return { dictXClipMap, insertXClipMap };
}

