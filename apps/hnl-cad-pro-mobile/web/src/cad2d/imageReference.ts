// IMAGEDEF may include a path local to the drawing author's device.
// Only show a sanitized display name; never resolve, request, or open that path.
export function imageReferenceLabel(source: unknown): string | undefined {
  if (typeof source !== 'string') return undefined;
  const name = source.slice(-2048).split(/[\\/]/).pop()?.replace(/[\p{Cc}\p{Cf}]/gu, '').trim();
  if (!name || name === '.' || name === '..' || /[:?#]/.test(name)) return undefined;
  return name.slice(0, 160);
}
