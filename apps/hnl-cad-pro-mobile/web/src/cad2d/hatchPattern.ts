import type { HatchPatternLine, Point2D } from './types';

export const MAX_PATTERN_FAMILIES = 96;
export const MAX_PATTERN_DASHES = 128;

type MapPoint = (x: number, y: number) => Point2D;

export function makePatternLine(angle: number, base: Point2D, offset: Point2D, dashes: readonly number[]): HatchPatternLine | null {
  if (!base || !offset || ![angle, base.x, base.y, offset.x, offset.y].every(Number.isFinite) ||
      dashes.length > MAX_PATTERN_DASHES || !dashes.every(Number.isFinite)) return null;
  return { base, offset, direction: { x: Math.cos(angle), y: Math.sin(angle) }, dashes: Array.from(dashes) };
}

export function transformHatchPattern(lines: HatchPatternLine[] | undefined, map: MapPoint, linear?: MapPoint): HatchPatternLine[] | undefined {
  if (!lines?.length) return undefined;
  const zero = linear ? { x: 0, y: 0 } : map(0, 0);
  const vector = linear ?? ((x, y) => {
    const p = map(x, y);
    return { x: p.x - zero.x, y: p.y - zero.y };
  });
  return lines.flatMap(line => {
    const dir = vector(line.direction.x, line.direction.y);
    const span = Math.hypot(dir.x, dir.y);
    if (!(span > 0 && Number.isFinite(span))) return [];
    return [{
      base: map(line.base.x, line.base.y),
      offset: vector(line.offset.x, line.offset.y),
      direction: { x: dir.x / span, y: dir.y / span },
      dashes: line.dashes.map(seg => seg * span),
    }];
  });
}

export function selectHatchLoops(loops: Point2D[][], flags: number[], style: number): Point2D[][] {
  // 1 External and 16 Outermost. Legacy files without meaningful flags retain even-odd.
  if ((style !== 1 && style !== 2) || !flags.some(flag => (flag & 1) !== 0)) return loops;
  const mask = style === 1 ? 17 : 1;
  return loops.filter((_, i) => ((flags[i] ?? 0) & mask) !== 0);
}

type Rect = { left: number; top: number; right: number; bottom: number };
export type HatchBudget = { remaining: number };
type Plotter = { line(x1: number, y1: number, x2: number, y2: number): void; dot(x: number, y: number): void };

// Coordinates below are CSS pixels. Bounds are the entity AABB intersected with the
// viewport; the caller still clips to the real paths (including holes).
export function plotHatchPattern(
  families: readonly HatchPatternLine[], bounds: Rect, ox: number, oy: number, zoom: number,
  budget: HatchBudget, plotter: Plotter,
): boolean {
  const { left, top, right, bottom } = bounds;
  if (!(right > left && bottom > top && zoom > 0)) return false;
  let usable = false;
  let workLeft = Math.min(10000, Math.max(0, budget.remaining));
  const spend = () => {
    if (workLeft <= 0) return false;
    workLeft--;
    budget.remaining--;
    return true;
  };
  for (const family of families) {
    if (!workLeft) return false;
    const dx = family.direction.x, dy = -family.direction.y;
    const nx = -dy, ny = dx;
    const sx = family.offset.x * zoom, sy = -family.offset.y * zoom;
    const step = nx * sx + ny * sy;
    const advance = dx * sx + dy * sy;
    const px = ox + family.base.x * zoom, py = oy - family.base.y * zoom;
    if (![px, py, step, advance].every(Number.isFinite)) continue;
    // Use a light fill at overview scales rather than aliased stripes or millions of dashes.
    if (Math.abs(step) < 1.05) continue;
    const xr = [left - px, right - px], yr = [top - py, bottom - py];
    const n1 = nx * xr[0], n2 = nx * xr[1], n3 = ny * yr[0], n4 = ny * yr[1];
    const nmin = Math.min(n1, n2) + Math.min(n3, n4), nmax = Math.max(n1, n2) + Math.max(n3, n4);
    const first = Math.ceil(Math.min(nmin / step, nmax / step) - 1e-8);
    const last = Math.floor(Math.max(nmin / step, nmax / step) + 1e-8);
    if (!Number.isSafeInteger(first) || !Number.isSafeInteger(last) || last - first >= 2200) continue;
    const t1 = dx * xr[0], t2 = dx * xr[1], t3 = dy * yr[0], t4 = dy * yr[1];
    const tmin = Math.min(t1, t2) + Math.min(t3, t4), tmax = Math.max(t1, t2) + Math.max(t3, t4);
    const isDashed = family.dashes.length > 0;
    let period = 0;
    const motif: { offset: number; length: number }[] = [];
    for (const value of family.dashes) {
      const dash = value * zoom;
      if (value >= 0) motif.push({ offset: period, length: dash });
      period += Math.abs(dash);
    }
    if (isDashed && (!(period >= 1.05) || !Number.isFinite(period) || motif.length === 0)) continue;
    usable = true;
    for (let i = first; i <= last; i++) {
      if (!spend()) return false;
      const normalPos = i * step;
      const bx = px + nx * normalPos, by = py + ny * normalPos;
      // Limit each row to the visible rectangle, not the whole world/AABB diagonal.
      let lo = tmin, hi = tmax;
      if (Math.abs(dx) > 1e-12) {
        const a = (left - bx) / dx, b = (right - bx) / dx;
        lo = Math.max(lo, Math.min(a, b)); hi = Math.min(hi, Math.max(a, b));
      } else if (bx < left || bx > right) continue;
      if (Math.abs(dy) > 1e-12) {
        const a = (top - by) / dy, b = (bottom - by) / dy;
        lo = Math.max(lo, Math.min(a, b)); hi = Math.min(hi, Math.max(a, b));
      } else if (by < top || by > bottom) continue;
      if (!(hi > lo)) continue;
      if (!isDashed) {
        plotter.line(bx + dx * lo, by + dy * lo, bx + dx * hi, by + dy * hi);
        continue;
      }
      // Offset parallel to the line staggers successive rows. Modulo preserves phase
      // while keeping the loop independent of distance from the drawing origin.
      const phase = (i * advance) % period;
      const start = phase + Math.floor((lo - phase) / period) * period;
      if (!Number.isFinite(start) || start + period <= start) continue;
      for (let t = start; t <= hi; t += period) {
        for (const mark of motif) {
          const cursor = t + mark.offset, end = cursor + mark.length;
          if (cursor > hi) break;
          if (mark.length === 0 && cursor >= lo) {
            if (!spend()) return false;
            plotter.dot(bx + dx * cursor, by + dy * cursor);
          } else if (mark.length > 0 && end > lo && cursor < hi) {
            if (!spend()) return false;
            const a = Math.max(lo, cursor), b = Math.min(hi, end);
            plotter.line(bx + dx * a, by + dy * a, bx + dx * b, by + dy * b);
          }
        }
      }
    }
  }
  return usable;
}
