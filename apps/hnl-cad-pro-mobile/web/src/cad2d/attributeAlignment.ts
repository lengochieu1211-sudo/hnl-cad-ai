/** Single-line CAD attribute anchors. FIT/ALIGNED need distinct text sizing. */
export function attributeBaseline(horizontal: number, vertical: number): 'top' | 'middle' | 'bottom' | undefined {
  if (horizontal === 3 || horizontal === 5) return undefined;
  if (horizontal === 4 || vertical === 2) return 'middle';
  if (vertical === 1) return 'bottom';
  if (vertical === 3) return 'top';
  return undefined;
}
