import { plotHatchPattern } from './hatchPattern';
import { aciToHex, adaptHexForTheme } from './aciColors';
import { bulgeToArc, documentBounds, formatDimValue, isEntityVisibleOnLayers } from './geometry';
import { CadDocument, CadEntity, CadLayer, Point2D } from './types';

function escXml(s: string): string {
  return s
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;');
}

function resolveHex(ent: CadEntity, layerMap: Map<string, CadLayer>, lightTheme: boolean): string {
  if (ent.hexColor) return adaptHexForTheme(ent.hexColor, lightTheme);
  if (ent.colorIndex !== undefined && ent.colorIndex !== 256 && ent.colorIndex !== 0) {
    return aciToHex(ent.colorIndex, lightTheme);
  }
  const layer = layerMap.get(ent.layer);
  if (layer?.hexColor) return adaptHexForTheme(layer.hexColor, lightTheme);
  return aciToHex(layer?.colorIndex ?? 7, lightTheme);
}

function n(v: number): string {
  return Number.isFinite(v) ? v.toFixed(2) : '0';
}

/**
 * Export a 2D CAD document to a crisp, resolution-independent Vector SVG string.
 * Ideal for sharing high-DPI prints, WhatsApp/Zalo previews, or browser viewing.
 */
export function exportDocumentToSvg(doc: CadDocument, lightTheme = true): string {
  const b = documentBounds(doc);
  const bw = Math.max(b.maxX - b.minX, 10);
  const bh = Math.max(b.maxY - b.minY, 10);
  const pad = Math.max(bw, bh) * 0.05;
  const minX = b.minX - pad;
  const maxY = b.maxY + pad;
  const vbW = bw + pad * 2;
  const vbH = bh + pad * 2;

  const strokeW = Math.max(vbW, vbH) * 0.0014;
  const bg = lightTheme ? '#FFFFFF' : '#0F141B';
  const layerMap = new Map<string, CadLayer>();
  for (const l of doc.layers) layerMap.set(l.name, l);

  // Convert CAD Y-up into SVG Y-down: sy = maxY - y
  const sy = (y: number) => maxY - y;
  const sx = (x: number) => x - minX;

  const defs: string[] = [];
  let clipSeq = 1;
  const hatchBudget = { remaining: 42000 };
  const hatchZoom = 1600 / Math.max(vbW, vbH);
  const q = (v: number) => v.toFixed(6);
  const validLoop = (loop: readonly Point2D[]) =>
    loop.length >= 3 && loop.every(pt => Number.isFinite(pt.x) && Number.isFinite(pt.y));
  const pathOf = (loop: readonly Point2D[]) =>
    `M ${loop.map(pt => `${q(sx(pt.x))} ${q(sy(pt.y))}`).join(' L ')} Z`;
  const outerFrame = `M -1 -1 H ${q(vbW + 1)} V ${q(vbH + 1)} H -1 Z `;
  const openEvenOddClip = (id: string, path: string) => {
    defs.push(`    <clipPath id="${id}"><path d="${path}" clip-rule="evenodd"/></clipPath>`);
    parts.push(`    <g clip-path="url(#${id})">`);
  };

  const parts: string[] = [
    `<?xml version="1.0" encoding="UTF-8"?>`,
    `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${n(vbW)} ${n(vbH)}" width="1600" height="${Math.round((1600 * vbH) / Math.max(vbW, 1))}">`,
    `  <rect x="0" y="0" width="${n(vbW)}" height="${n(vbH)}" fill="${bg}"/>`,
    `__DEFS__`,
    `  <g fill="none" stroke-linecap="round" stroke-linejoin="round" stroke-width="${n(strokeW)}">`,
  ];

  for (const ent of doc.entities) {
    const layer = layerMap.get(ent.layer);
    if (!isEntityVisibleOnLayers(ent, layerMap)) continue;
    const color = resolveHex(ent, layerMap, lightTheme);
    const lt = (ent.lineType || layer?.lineType || '').toUpperCase();
    const rawDash = ent.dashPattern || (!ent.lineType ? layer?.dashPattern : undefined);
    const dashAttr =
      rawDash && rawDash.length >= 2
        ? ` stroke-dasharray="${rawDash.map((d) => n(strokeW * Math.max(0.8, d * 0.7))).join(' ')}"`
        : lt.includes('DASH') || lt.includes('HIDDEN') || lt.includes('ISO02') || lt.includes('NETDUT')
          ? ` stroke-dasharray="${n(strokeW * 7)} ${n(strokeW * 4)}"`
          : lt.includes('CENTER') || lt.includes('ISO08') || lt.includes('TRUC')
            ? ` stroke-dasharray="${n(strokeW * 12)} ${n(strokeW * 4)} ${n(strokeW * 2)} ${n(strokeW * 4)}"`
            : lt.includes('DOT') || lt.includes('ISO07')
              ? ` stroke-dasharray="${n(strokeW * 2)} ${n(strokeW * 3)}"`
              : '';

    const lwFactor = (ent.lineWidth ?? layer?.lineWidth ?? 1.25) / 1.25;
    const entStrokeW =
      ent.type === 'LWPOLYLINE' && ent.constantWidth && ent.constantWidth > 0
        ? Math.max(strokeW * lwFactor, ent.constantWidth)
        : strokeW * lwFactor;
    const widthAttr = Math.abs(entStrokeW - strokeW) > strokeW * 0.08 ? ` stroke-width="${n(entStrokeW)}"` : '';

    const regions = ent.clipRegions ?? [];
    const clips = regions.filter(region => validLoop(region.polygon));
    if (clips.length !== regions.length) parts.push('    <desc data-clip-preview="simplified">Unsupported clip boundary</desc>');
    for (const reg of clips) openEvenOddClip(`xc${clipSeq++}`, (reg.inverted ? outerFrame : '') + pathOf(reg.polygon));
    const styleAttrs = `${dashAttr}${widthAttr}`;

    switch (ent.type) {
      case 'LINE':
        parts.push(
          `    <line x1="${n(sx(ent.x1))}" y1="${n(sy(ent.y1))}" x2="${n(sx(ent.x2))}" y2="${n(sy(ent.y2))}" stroke="${color}"${styleAttrs}/>`
        );
        break;

      case 'CIRCLE':
        parts.push(
          `    <circle cx="${n(sx(ent.cx))}" cy="${n(sy(ent.cy))}" r="${n(ent.r)}" stroke="${color}"${styleAttrs}/>`
        );
        break;

      case 'ARC': {
        const x1 = ent.cx + Math.cos(ent.startAngle) * ent.r;
        const y1 = ent.cy + Math.sin(ent.startAngle) * ent.r;
        const x2 = ent.cx + Math.cos(ent.endAngle) * ent.r;
        const y2 = ent.cy + Math.sin(ent.endAngle) * ent.r;
        let sweep = ent.endAngle - ent.startAngle;
        while (sweep < 0) sweep += Math.PI * 2;
        const largeArc = sweep > Math.PI ? 1 : 0;
        // CAD CCW becomes SVG sweep-flag=0 because Y is inverted
        parts.push(
          `    <path d="M ${n(sx(x1))} ${n(sy(y1))} A ${n(ent.r)} ${n(ent.r)} 0 ${largeArc} 0 ${n(sx(x2))} ${n(sy(y2))}" stroke="${color}"${styleAttrs}/>`
        );
        break;
      }

      case 'ELLIPSE': {
        const rotDeg = -(ent.rotation * 180) / Math.PI;
        parts.push(
          `    <ellipse cx="${n(sx(ent.cx))}" cy="${n(sy(ent.cy))}" rx="${n(ent.rx)}" ry="${n(ent.ry)}" transform="rotate(${n(rotDeg)} ${n(sx(ent.cx))} ${n(sy(ent.cy))})" stroke="${color}"${styleAttrs}/>`
        );
        break;
      }

      case 'LWPOLYLINE': {
        if (ent.points.length < 2) break;
        const segs: string[] = [`M ${n(sx(ent.points[0].x))} ${n(sy(ent.points[0].y))}`];
        const count = ent.closed ? ent.points.length : ent.points.length - 1;
        for (let i = 0; i < count; i++) {
          const a = ent.points[i];
          const bPt = ent.points[(i + 1) % ent.points.length];
          if (a.bulge && Math.abs(a.bulge) > 1e-6) {
            const arc = bulgeToArc(a, bPt, a.bulge);
            if (arc) {
              const largeArc = Math.abs(a.bulge) > 1 ? 1 : 0;
              const sweepFlag = a.bulge > 0 ? 0 : 1;
              segs.push(`A ${n(arc.r)} ${n(arc.r)} 0 ${largeArc} ${sweepFlag} ${n(sx(bPt.x))} ${n(sy(bPt.y))}`);
              continue;
            }
          }
          segs.push(`L ${n(sx(bPt.x))} ${n(sy(bPt.y))}`);
        }
        if (ent.closed) segs.push('Z');
        parts.push(`    <path d="${segs.join(' ')}" stroke="${color}"${styleAttrs}/>`);
        break;
      }

      case 'SPLINE':
      case 'SKETCH':
      case 'REVCLOUD': {
        if (ent.points.length < 2) break;
        const ptsStr = ent.points.map((p) => `${n(sx(p.x))},${n(sy(p.y))}`).join(' ');
        const tag = ent.type !== 'SKETCH' && ent.closed ? 'polygon' : 'polyline';
        parts.push(`    <${tag} points="${ptsStr}" stroke="${color}"${styleAttrs}/>`);
        break;
      }

      case 'WIPEOUT': {
        if (ent.points.length >= 3) {
          const ptsStr = ent.points.map((p) => `${n(sx(p.x))},${n(sy(p.y))}`).join(' ');
          parts.push(`    <polygon points="${ptsStr}" fill="${bg}" stroke="none"/>`);
        }
        break;
      }

      case 'SOLID': {
        if (!validLoop(ent.points)) break;
        const points = ent.points.map(pt => `${q(sx(pt.x))},${q(sy(pt.y))}`).join(' ');
        const alpha = ent.alpha ?? layer?.alpha ?? 1;
        if (ent.leaderArrowhead) {
          parts.push(`    <polygon points="${points}" fill="${color}" fill-opacity="${alpha}"/>`);
        } else {
          parts.push(`    <polygon points="${points}" fill="${color}" fill-opacity="${alpha * 0.32}" stroke="${color}" stroke-opacity="${alpha * 0.85}"/>`);
        }
        break;
      }

      case 'HATCH': {
        if (!ent.loops.length || !ent.loops.every(validLoop)) {
          parts.push('    <desc data-hatch-preview="omitted">Unsupported hatch boundary</desc>');
          break;
        }
        const boundary = ent.loops.map(pathOf).join(' ');
        const alpha = ent.alpha ?? layer?.alpha ?? 1;
        let detailed = false;
        if (!ent.solid && ent.patternLines?.length && hatchBudget.remaining > 0) {
          let left = Infinity, right = -Infinity, top = Infinity, bottom = -Infinity;
          for (const loop of ent.loops) for (const pt of loop) {
            const x = sx(pt.x) * hatchZoom, y = sy(pt.y) * hatchZoom;
            left = Math.min(left, x); right = Math.max(right, x);
            top = Math.min(top, y); bottom = Math.max(bottom, y);
          }
          const bounds = {
            left: Math.max(-1, left - 1), top: Math.max(-1, top - 1),
            right: Math.min(vbW * hatchZoom + 1, right + 1), bottom: Math.min(vbH * hatchZoom + 1, bottom + 1),
          };
          const lines: string[] = [], dots: string[] = [];
          const u = (v: number) => q(v / hatchZoom);
          detailed = plotHatchPattern(ent.patternLines, bounds, -minX * hatchZoom, maxY * hatchZoom,
            hatchZoom, hatchBudget, {
              line(x1, y1, x2, y2) { lines.push(`M ${u(x1)} ${u(y1)} L ${u(x2)} ${u(y2)}`); },
              dot(x, y) { dots.push(`<circle cx="${u(x)}" cy="${u(y)}" r="${u(0.66)}"/>`); },
            });
          if (detailed) {
            openEvenOddClip(`hc${clipSeq++}`, boundary);
            if (lines.length) parts.push(`    <path d="${lines.join(' ')}" fill="none" stroke="${color}" stroke-width="${u(0.9)}" stroke-opacity="${alpha}" stroke-linecap="butt"/>`);
            if (dots.length) parts.push(`    <g fill="${color}" fill-opacity="${alpha}" stroke="none">${dots.join('')}</g>`);
            parts.push('    </g>');
          }
        }
        if (!detailed) {
          const marker = ent.solid ? '' : ' data-hatch-preview="simplified"';
          const op = (ent.opacity ?? (ent.solid ? 0.36 : 0.16)) * alpha;
          parts.push(`    <path d="${boundary}" fill="${color}" fill-opacity="${op}" fill-rule="evenodd" stroke="${color}" stroke-opacity="${0.42 * alpha}" stroke-width="${q(0.85 / hatchZoom)}"${marker}/>`);
        }
        break;
      }

      case 'TEXT': {
        const lines = ent.text.split(/\r?\n/);
        const fs = Math.max(ent.height, strokeW * 5);
        const anchor = ent.align === 'center' ? 'middle' : ent.align === 'right' ? 'end' : 'start';
        const baseline = ent.attrBaseline === 'top' ? 'text-before-edge'
          : ent.attrBaseline === 'middle' ? 'central'
          : ent.attrBaseline === 'bottom' ? 'text-after-edge' : '';
        const baselineAttr = baseline ? ` dominant-baseline="${baseline}"` : '';
        const rotDeg = -(ent.rotation * 180) / Math.PI;
        const tx = sx(ent.x);
        const ty = sy(ent.y);
        lines.forEach((line, idx) => {
          parts.push(
            `    <text x="${n(tx)}" y="${n(ty + idx * fs * 1.25)}" fill="${color}" font-family="sans-serif" font-size="${n(fs)}" text-anchor="${anchor}"${baselineAttr} transform="rotate(${n(rotDeg)} ${n(tx)} ${n(ty)})">${escXml(line)}</text>`
          );
        });
        break;
      }

      case 'DIMENSION': {
        const label =
          ent.overrideText ||
          (ent.dimType === 'radius'
            ? `R${formatDimValue(ent.value, doc.dimSettings)}`
            : ent.dimType === 'diameter'
              ? `Ø${formatDimValue(ent.value, doc.dimSettings)}`
              : ent.dimType === 'angular'
                ? `${ent.value.toFixed(1)}°`
                : formatDimValue(ent.value, doc.dimSettings));
        const fs = Math.max(ent.textHeight || doc.dimSettings.textHeight || strokeW * 10, strokeW * 6);
        parts.push(
          `    <line x1="${n(sx(ent.p1.x))}" y1="${n(sy(ent.p1.y))}" x2="${n(sx(ent.textPos.x))}" y2="${n(sy(ent.textPos.y))}" stroke="${color}" stroke-opacity="0.7"/>`,
          `    <line x1="${n(sx(ent.p2.x))}" y1="${n(sy(ent.p2.y))}" x2="${n(sx(ent.textPos.x))}" y2="${n(sy(ent.textPos.y))}" stroke="${color}" stroke-opacity="0.7"/>`,
          `    <text x="${n(sx(ent.textPos.x))}" y="${n(sy(ent.textPos.y))}" fill="${color}" font-family="sans-serif" font-size="${n(fs)}" font-weight="600" text-anchor="middle">${escXml(label)}</text>`
        );
        break;
      }

      case 'POINT':
        parts.push(
          `    <circle cx="${n(sx(ent.x))}" cy="${n(sy(ent.y))}" r="${n(strokeW * 2)}" fill="${color}" stroke="none"/>`
        );
        break;
    }
    for (const _region of clips) parts.push('    </g>');
  }

  parts.push('  </g>', '</svg>');
  const defsBlock = defs.length > 0 ? `  <defs>\n${defs.join('\n')}\n  </defs>` : '';
  return parts.join('\n').replace('__DEFS__', defsBlock);
}
