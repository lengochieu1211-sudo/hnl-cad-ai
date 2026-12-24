/** Sort by authored draw-order keys. Unlisted entities use their own handle. */
export function sortDwgBlockEntities<T extends { handle?: string }>(entities: T[], keys?: ReadonlyMap<string,string>): T[] {
  if (!keys?.size || entities.length < 2 || !entities.some(e => keys.has(String(e.handle ?? '').trim().toUpperCase().replace(/^0+(?=[0-9A-F])/, '')))) return entities;
  const keyed = entities.map(entity => {
    const handle = String(entity.handle ?? '').trim().toUpperCase().replace(/^0+(?=[0-9A-F])/, '');
    const key = keys.get(handle) ?? handle;
    return {entity,key:/^[0-9A-F]{1,16}$/.test(key) ? BigInt('0x'+key) : undefined};
  });
  // Do not move a handleless member across a mask or inside another position.
  if (keyed.some(x => x.key === undefined) || new Set(keyed.map(x=>x.key)).size !== keyed.length) return entities;
  return keyed.sort((a,b)=>a.key! < b.key! ? -1 : a.key! > b.key! ? 1 : 0).map(x=>x.entity);
}
