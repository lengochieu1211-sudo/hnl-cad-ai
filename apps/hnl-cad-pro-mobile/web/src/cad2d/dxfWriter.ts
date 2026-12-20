import { documentBounds } from './geometry';
import { CadDocument, CadEntity, HatchEntity, UnitType } from './types';

function unitToInsunits(unit: UnitType): number {
  switch (unit) {
    case 'in':
      return 1;
    case 'ft':
      return 2;
    case 'mm':
      return 4;
    case 'cm':
      return 5;
    case 'm':
      return 6;
  }
}

function fmt(n: number): string {
  if (!Number.isFinite(n)) return '0.0';
  return Number(n.toFixed(6)).toString();
}

function escapeDxfUnicode(s: string): string {
  let out = '';
  for (let i = 0; i < s.length; i++) {
    const code = s.charCodeAt(i);
    if (code > 127) {
      out += '\\U+' + code.toString(16).toUpperCase().padStart(4, '0');
    } else {
      out += s[i];
    }
  }
  return out;
}

/** Only emit hatch geometry actually retained by the importer; do not invent a pattern or fill a lost hole. */
export function canWriteDxfHatch(hatch: HatchEntity): boolean {
  if (!hatch.loops.length || !hatch.loops.every(loop => loop.length >= 3 &&
    loop.every(pt => Number.isFinite(pt.x) && Number.isFinite(pt.y)) &&
    new Set(loop.map(pt => `${pt.x},${pt.y}`)).size >= 3)) return false;
  if (hatch.solid) return true;
  const lines = hatch.patternLines;
  return !!lines?.length && lines.every(line =>
    [line.base.x, line.base.y, line.offset.x, line.offset.y, line.direction.x, line.direction.y,
      ...line.dashes].every(Number.isFinite) && Math.hypot(line.direction.x, line.direction.y) > 0
  );
}

export function exportDocumentToDxf(doc: CadDocument): string {
  const lines: string[] = [];
  const p = (code: number, val: string | number) => {
    lines.push(String(code), String(val));
  };

  const bounds = documentBounds(doc);

  // HEADER
  p(0, 'SECTION');
  p(2, 'HEADER');
  p(9, '$ACADVER');
  p(1, 'AC1015');
  p(9, '$INSUNITS');
  p(70, unitToInsunits(doc.dimSettings.unit));
  p(9, '$EXTMIN');
  p(10, fmt(bounds.minX));
  p(20, fmt(bounds.minY));
  p(30, '0');
  p(9, '$EXTMAX');
  p(10, fmt(bounds.maxX));
  p(20, fmt(bounds.maxY));
  p(30, '0');
  p(0, 'ENDSEC');

  // TABLES (LAYER + LTYPE)
  p(0, 'SECTION');
  p(2, 'TABLES');

  p(0, 'TABLE');
  p(2, 'LTYPE');
  p(70, 3);
  for (const lt of [
    { name: 'CONTINUOUS', desc: 'Solid line', pattern: [] as number[] },
    { name: 'DASHED', desc: 'Dashed __ __ __', pattern: [6, -3] },
    { name: 'CENTER', desc: 'Center ____ _ ____', pattern: [10, -2.5, 2, -2.5] },
  ]) {
    p(0, 'LTYPE');
    p(2, lt.name);
    p(70, 0);
    p(3, lt.desc);
    p(72, 65);
    p(73, lt.pattern.length);
    p(40, lt.pattern.reduce((a, b) => a + Math.abs(b), 0));
    for (const seg of lt.pattern) {
      p(49, seg);
    }
  }
  p(0, 'ENDTAB');

  p(0, 'TABLE');
  p(2, 'LAYER');
  p(70, doc.layers.length);
  for (const layer of doc.layers) {
    p(0, 'LAYER');
    p(2, layer.name);
    p(70, layer.locked ? 4 : 0);
    p(62, layer.visible ? Math.abs(layer.colorIndex || 7) : -Math.abs(layer.colorIndex || 7));
    p(6, layer.lineType || 'CONTINUOUS');
  }
  p(0, 'ENDTAB');
  p(0, 'ENDSEC');

  // ENTITIES
  p(0, 'SECTION');
  p(2, 'ENTITIES');

  const writeCommon = (ent: CadEntity) => {
    p(8, ent.layer || '0');
    if (ent.colorIndex !== undefined && ent.colorIndex !== 256) {
      p(62, ent.colorIndex);
    }
    if (ent.lineType && ent.lineType !== 'CONTINUOUS') {
      p(6, ent.lineType);
    }
  };

  for (const ent of doc.entities) {
    switch (ent.type) {
      case 'LINE':
        p(0, 'LINE');
        writeCommon(ent);
        p(10, fmt(ent.x1));
        p(20, fmt(ent.y1));
        p(30, '0');
        p(11, fmt(ent.x2));
        p(21, fmt(ent.y2));
        p(31, '0');
        break;

      case 'LWPOLYLINE':
        if (ent.points.length < 2) break;
        p(0, 'LWPOLYLINE');
        writeCommon(ent);
        p(90, ent.points.length);
        p(70, ent.closed ? 1 : 0);
        for (const pt of ent.points) {
          p(10, fmt(pt.x));
          p(20, fmt(pt.y));
          if (pt.bulge) p(42, fmt(pt.bulge));
        }
        break;

      case 'CIRCLE':
        p(0, 'CIRCLE');
        writeCommon(ent);
        p(10, fmt(ent.cx));
        p(20, fmt(ent.cy));
        p(30, '0');
        p(40, fmt(ent.r));
        break;

      case 'ARC':
        p(0, 'ARC');
        writeCommon(ent);
        p(10, fmt(ent.cx));
        p(20, fmt(ent.cy));
        p(30, '0');
        p(40, fmt(ent.r));
        p(50, fmt((ent.startAngle * 180) / Math.PI));
        p(51, fmt((ent.endAngle * 180) / Math.PI));
        break;

      case 'ELLIPSE':
        p(0, 'ELLIPSE');
        writeCommon(ent);
        p(10, fmt(ent.cx));
        p(20, fmt(ent.cy));
        p(30, '0');
        p(11, fmt(Math.cos(ent.rotation) * ent.rx));
        p(21, fmt(Math.sin(ent.rotation) * ent.rx));
        p(31, '0');
        p(40, fmt(ent.rx > 0 ? ent.ry / ent.rx : 1));
        p(41, fmt(ent.startAngle));
        p(42, fmt(ent.endAngle));
        break;

      case 'SPLINE':
      case 'SKETCH':
      case 'REVCLOUD':
        if (ent.points.length < 2) break;
        p(0, 'LWPOLYLINE');
        writeCommon(ent);
        p(90, ent.points.length);
        p(70, ent.type === 'REVCLOUD' && ent.closed ? 1 : 0);
        for (const pt of ent.points) {
          p(10, fmt(pt.x));
          p(20, fmt(pt.y));
          if (ent.type === 'REVCLOUD') p(42, '0.45');
        }
        break;

      case 'SOLID':
        if (ent.points.length < 3) break;
        p(0, 'SOLID');
        writeCommon(ent);
        p(10, fmt(ent.points[0].x));
        p(20, fmt(ent.points[0].y));
        p(11, fmt(ent.points[1].x));
        p(21, fmt(ent.points[1].y));
        p(12, fmt(ent.points[2].x));
        p(22, fmt(ent.points[2].y));
        p(13, fmt((ent.points[3] || ent.points[2]).x));
        p(23, fmt((ent.points[3] || ent.points[2]).y));
        break;

      case 'HATCH': {
        if (!canWriteDxfHatch(ent)) break;
        const solid = !!ent.solid;
        const patternName = solid ? 'SOLID' :
          (/^[A-Za-z0-9_.$-]{1,64}$/.test(ent.patternName || '') && ent.patternName?.toUpperCase() !== 'SOLID'
            ? ent.patternName! : 'HNL_PATTERN');
        p(0, 'HATCH');
        p(100, 'AcDbEntity');
        writeCommon(ent);
        p(100, 'AcDbHatch');
        p(10, 0); p(20, 0); p(30, 0);
        p(210, 0); p(220, 0); p(230, 1);
        p(2, patternName);
        p(70, solid ? 1 : 0);
        // Boundary paths are the flattened, already world-transformed polygon loops.
        // No associative source handles are valid in this exported copy.
        p(71, 0);
        p(91, ent.loops.length);
        for (const loop of ent.loops) {
          p(92, 2); // polyline
          p(72, 0); // no bulges in retained polygon vertices
          p(73, 1); // closed
          p(93, loop.length);
          for (const point of loop) { p(10, point.x); p(20, point.y); }
          p(97, 0);
        }
        p(75, 0); // normal island detection; nested loops remain holes
        p(76, solid ? 1 : 2);
        if (!solid) {
          const families = ent.patternLines!;
          // The definition lines are already positioned, angled and scaled in drawing units.
          p(52, 0); p(41, 1); p(77, 0); p(78, families.length);
          for (const line of families) {
            const angle = Math.atan2(line.direction.y, line.direction.x) * 180 / Math.PI;
            p(53, angle < 0 ? angle + 360 : angle);
            p(43, line.base.x); p(44, line.base.y);
            p(45, line.offset.x); p(46, line.offset.y);
            p(79, line.dashes.length);
            for (const dash of line.dashes) p(49, dash);
          }
        }
        p(98, 0);
        break;
      }

      case 'POINT':
        p(0, 'POINT');
        writeCommon(ent);
        p(10, fmt(ent.x));
        p(20, fmt(ent.y));
        p(30, '0');
        break;

      case 'TEXT':
        p(0, 'TEXT');
        writeCommon(ent);
        p(10, fmt(ent.x));
        p(20, fmt(ent.y));
        p(30, '0');
        p(40, fmt(ent.height));
        p(1, escapeDxfUnicode(ent.text.replace(/\n/g, ' ')));
        p(50, fmt((ent.rotation * 180) / Math.PI));
        if (ent.align === 'center') {
          p(72, 1);
          p(11, fmt(ent.x));
          p(21, fmt(ent.y));
        } else if (ent.align === 'right') {
          p(72, 2);
          p(11, fmt(ent.x));
          p(21, fmt(ent.y));
        }
        break;

      case 'DIMENSION': {
        p(0, 'DIMENSION');
        writeCommon(ent);
        const dimCode =
          ent.dimType === 'linear'
            ? 0
            : ent.dimType === 'aligned'
              ? 1
              : ent.dimType === 'angular'
                ? 2
                : ent.dimType === 'diameter'
                  ? 3
                  : 4;
        p(70, dimCode);
        p(10, fmt(ent.textPos.x));
        p(20, fmt(ent.textPos.y));
        p(30, '0');
        p(11, fmt(ent.textPos.x));
        p(21, fmt(ent.textPos.y));
        p(31, '0');
        p(13, fmt(ent.p1.x));
        p(23, fmt(ent.p1.y));
        p(33, '0');
        p(14, fmt(ent.p2.x));
        p(24, fmt(ent.p2.y));
        p(34, '0');
        if (ent.dimType === 'linear') {
          p(50, ent.orientation === 'vertical' ? '90' : '0');
        }
        if (ent.overrideText) {
          p(1, escapeDxfUnicode(ent.overrideText));
        }
        p(42, fmt(ent.value));
        break;
      }
    }
  }

  p(0, 'ENDSEC');
  p(0, 'EOF');
  return lines.join('\n') + '\n';
}
