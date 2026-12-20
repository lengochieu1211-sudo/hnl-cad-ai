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

/** Standard saved leader symbol. An unknown or suppressed head stays absent. */
export function standardLeaderArrow(points: readonly Point2D[], size: number, symbol: unknown): Point2D[] | undefined {
  const ref = String(symbol ?? '').trim().toUpperCase();
  if (isClosedFilledLeaderArrow(ref)) return leaderArrowTriangle(points, size);
  if (ref !== '_DOT' && ref !== 'DOT') return undefined;
  if (!leaderArrowTriangle(points, size)) return undefined;
  const tip = points[0];
  return Array.from({ length: 32 }, (_, i) => {
    const angle = i * Math.PI / 16;
    return { x: tip.x + size / 2 * Math.cos(angle), y: tip.y + size / 2 * Math.sin(angle) };
  });
}
