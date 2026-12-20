import type { Point2D } from './types';

/** Unnamed/null is AutoCAD's built-in closed-filled head. Unknown block refs
 * are deliberately not substituted (a ref can also mean No Arrow). */
export function isClosedFilledLeaderArrow(value: unknown): boolean {
  const ref = String(value ?? '').trim().toUpperCase();
  return ref === '' || /^0+$/.test(ref) || ref === '_CLOSEDFILLED' || ref === 'CLOSEDFILLED';
}

/** Points are in the leader's native plane. Transform all three together. */
export function leaderArrowTriangle(points: readonly Point2D[], size: number): Point2D[] | undefined {
  if (!Number.isFinite(size) || size <= 0 || size > 1e9 || points.length < 2) return undefined;
  const [tip, next] = points;
  if (![tip.x,tip.y,next.x,next.y].every(Number.isFinite)) return undefined;
  const dx = next.x - tip.x, dy = next.y - tip.y;
  const length = Math.hypot(dx,dy);
  if (!Number.isFinite(length) || length < 2*size) return undefined;
  const ux = dx/length, uy = dy/length;
  const cx = tip.x + size*ux, cy = tip.y + size*uy;
  const half = size/6;
  return [
    {x:tip.x, y:tip.y},
    {x:cx-uy*half, y:cy+ux*half},
    {x:cx+uy*half, y:cy-ux*half},
  ];
}
