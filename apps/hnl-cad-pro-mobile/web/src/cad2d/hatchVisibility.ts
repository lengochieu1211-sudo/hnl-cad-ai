import type { CadDocument } from './types';

/** Viewer-only default: large drawings may defer hatch painting without changing entities or layers. */
export function initialHideHatches(doc: CadDocument, saved: unknown): boolean {
  if (typeof saved === 'boolean') return saved;
  const lists = new Set([doc.entities, ...(doc.layouts?.map(layout => layout.entities) ?? [])]);
  let entities = 0;
  let hatches = 0;
  let boundaryPoints = 0;
  for (const list of lists) {
    entities += list.length;
    for (const entity of list) {
      if (entity.type !== 'HATCH') continue;
      hatches++;
      for (const loop of entity.loops) boundaryPoints += loop.length;
      if (hatches >= 1000 || boundaryPoints >= 50000 || entities >= 50000) return true;
    }
    if (hatches && entities >= 50000) return true;
  }
  return false;
}
