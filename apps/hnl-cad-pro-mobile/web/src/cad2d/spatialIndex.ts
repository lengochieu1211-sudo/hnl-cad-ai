import { entityBounds } from './geometry';
import { Bounds2D, CadEntity } from './types';

/**
 * Lightweight 2D Uniform Spatial Grid for O(1)-like viewport culling, hit-testing, and OSNAP queries
 * on large CAD drawings (10,000 - 100,000+ entities) with minimal memory overhead.
 */
export class SpatialIndex2D {
  private readonly gridRes: number;
  private readonly minX: number;
  private readonly minY: number;
  private readonly invCellW: number;
  private readonly invCellH: number;
  private readonly cells: Map<number, CadEntity[]>;
  private readonly largeEntities: CadEntity[]; // entities spanning > 16 cells (e.g., long grid axes, XLINEs)
  private readonly allEntities: CadEntity[];
  private populated = false;

  constructor(entities: CadEntity[], gridRes = 48) {
    this.allEntities = entities;
    this.gridRes = gridRes;
    this.cells = new Map();
    this.largeEntities = [];

    if (entities.length === 0) {
      this.minX = 0;
      this.minY = 0;
      this.invCellW = 1;
      this.invCellH = 1;
      return;
    }

    // Compute robust bounds (ignoring extreme outliers like XLINEs > 1e7)
    let minX = Infinity;
    let minY = Infinity;
    let maxX = -Infinity;
    let maxY = -Infinity;
    for (let i = 0; i < entities.length; i++) {
      const b = entityBounds(entities[i]);
      if (Math.abs(b.minX) > 1e8 || Math.abs(b.maxX) > 1e8) continue;
      if (b.minX < minX) minX = b.minX;
      if (b.minY < minY) minY = b.minY;
      if (b.maxX > maxX) maxX = b.maxX;
      if (b.maxY > maxY) maxY = b.maxY;
    }
    if (!Number.isFinite(minX)) {
      minX = -1000;
      minY = -1000;
      maxX = 1000;
      maxY = 1000;
    }

    const spanX = Math.max(maxX - minX, 1);
    const spanY = Math.max(maxY - minY, 1);
    this.minX = minX;
    this.minY = minY;
    this.invCellW = gridRes / spanX;
    this.invCellH = gridRes / spanY;
  }

  private populateCells() {
    if (this.populated) return;
    const entities = this.allEntities;
    const { minX, minY, gridRes } = this;

    for (let i = 0; i < entities.length; i++) {
      const ent = entities[i];
      const b = entityBounds(ent);
      const cx0 = this.clampCell(Math.floor((b.minX - minX) * this.invCellW));
      const cx1 = this.clampCell(Math.floor((b.maxX - minX) * this.invCellW));
      const cy0 = this.clampCell(Math.floor((b.minY - minY) * this.invCellH));
      const cy1 = this.clampCell(Math.floor((b.maxY - minY) * this.invCellH));

      const cellCount = (cx1 - cx0 + 1) * (cy1 - cy0 + 1);
      if (cellCount > 24) {
        this.largeEntities.push(ent);
        continue;
      }

      for (let cy = cy0; cy <= cy1; cy++) {
        const row = cy * gridRes;
        for (let cx = cx0; cx <= cx1; cx++) {
          const key = row + cx;
          let bucket = this.cells.get(key);
          if (!bucket) {
            bucket = [];
            this.cells.set(key, bucket);
          }
          bucket.push(ent);
        }
      }
    }
    this.populated = true;
  }

  private clampCell(v: number): number {
    if (v < 0) return 0;
    if (v >= this.gridRes) return this.gridRes - 1;
    return v;
  }

  /**
   * Returns deduplicated entities intersecting the query bounding box.
   * For small documents (< 400 entities) or full-viewport queries, returns the raw array directly with zero overhead!
   */
  query(box: Bounds2D): CadEntity[] {
    if (this.allEntities.length < 400) return this.allEntities;

    const cx0 = this.clampCell(Math.floor((box.minX - this.minX) * this.invCellW));
    const cx1 = this.clampCell(Math.floor((box.maxX - this.minX) * this.invCellW));
    const cy0 = this.clampCell(Math.floor((box.minY - this.minY) * this.invCellH));
    const cy1 = this.clampCell(Math.floor((box.maxY - this.minY) * this.invCellH));

    // If querying more than 65% of the grid, returning allEntities directly is faster than deduplicating
    const covered = (cx1 - cx0 + 1) * (cy1 - cy0 + 1);
    if (covered >= this.gridRes * this.gridRes * 0.65) {
      return this.allEntities;
    }

    // Initial Zoom Fit already returns all entities; build only for a narrow query.
    this.populateCells();
    const seen = new Set<CadEntity>();
    const out: CadEntity[] = [];

    for (let i = 0; i < this.largeEntities.length; i++) {
      const e = this.largeEntities[i];
      const b = entityBounds(e);
      if (b.maxX >= box.minX && b.minX <= box.maxX && b.maxY >= box.minY && b.minY <= box.maxY) {
        seen.add(e);
        out.push(e);
      }
    }

    for (let cy = cy0; cy <= cy1; cy++) {
      const row = cy * this.gridRes;
      for (let cx = cx0; cx <= cx1; cx++) {
        const bucket = this.cells.get(row + cx);
        if (!bucket) continue;
        for (let i = 0; i < bucket.length; i++) {
          const e = bucket[i];
          if (!seen.has(e)) {
            seen.add(e);
            out.push(e);
          }
        }
      }
    }
    return out;
  }
}

const indexCache = new WeakMap<CadEntity[], SpatialIndex2D>();

export function getSpatialIndex(entities: CadEntity[]): SpatialIndex2D {
  let idx = indexCache.get(entities);
  if (!idx) {
    idx = new SpatialIndex2D(entities);
    indexCache.set(entities, idx);
  }
  return idx;
}
