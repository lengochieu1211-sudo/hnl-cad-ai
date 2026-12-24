interface LeaderXDataPair { code: number; value: string }
export interface LeaderDimOverride { size?: number; scale?: number; tick?: number; ref?: string }

/** Read only ACAD/DSTYLE; a LEADER's group 41 outside xdata is text width. */
export function readLeaderDimOverride(pairs: readonly LeaderXDataPair[], start: number, end: number): LeaderDimOverride {
  let acad = false;
  for (let i = start; i < end; i++) {
    const p = pairs[i];
    const label = p.value.trim().toUpperCase();
    if (p.code === 1001) { acad = label === 'ACAD'; continue; }
    if (!acad || p.code !== 1000 || label !== 'DSTYLE' ||
        pairs[i+1]?.code !== 1002 || pairs[i+1].value.trim() !== '{') continue;
    const result: LeaderDimOverride = {};
    for (i += 2; i < end;) {
      const tag = pairs[i++];
      if (tag.code === 1002 && tag.value.trim() === '}') return result;
      if (tag.code !== 1070 || i >= end) return {};
      const value = pairs[i++];
      if (value.code < 1000 || value.code === 1001 || value.code === 1002) return {};
      const dxfCode = Number(tag.value);
      if (dxfCode === 341 && value.code === 1005 && /^[a-f\d]+$/i.test(value.value.trim())) {
        result.ref = value.value.trim().toUpperCase();
        continue;
      }
      if (value.code !== 1040 || !value.value.trim()) continue;
      const amount = Number(value.value);
      if (!Number.isFinite(amount) || amount < 0) continue;
      if (dxfCode === 40) result.scale = amount;
      else if (dxfCode === 41) result.size = amount;
      else if (dxfCode === 142) result.tick = amount;
    }
  }
  return {};
}

/** LibreDWG emits EED/XDATA as an array of app groups. Use the same scoped
 * ACAD/DSTYLE parser as DXF; zero block handle is an explicit closed-filled
 * arrow, not a missing override. Never inspect unrelated XDATA applications. */
export function readDwgLeaderDimOverride(xdata: unknown): LeaderDimOverride {
  const groups = Array.isArray(xdata) ? xdata : xdata ? [xdata] : [];
  for (const group of groups) {
    if (typeof group?.appName !== 'string' || group.appName.trim().toUpperCase() !== 'ACAD' ||
        !Array.isArray(group.value)) continue;
    const pairs: LeaderXDataPair[] = [{code:1001, value:'ACAD'}];
    for (const entry of group.value) {
      if (!Number.isInteger(entry?.code) ||
          (typeof entry.value !== 'string' && typeof entry.value !== 'number')) {
        // Preserve the boundary of malformed/nested data instead of shifting pairs.
        pairs.push({code:-1,value:''});
      } else pairs.push({code:entry.code,value:String(entry.value)});
    }
    return readLeaderDimOverride(pairs,0,pairs.length);
  }
  return {};
}
