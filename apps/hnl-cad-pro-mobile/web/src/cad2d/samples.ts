import { CadDocument, CadEntity, createEntityId } from './types';

function line(
  x1: number,
  y1: number,
  x2: number,
  y2: number,
  layer: string,
  lineType?: string
): CadEntity {
  return { id: createEntityId(), type: 'LINE', x1, y1, x2, y2, layer, lineType };
}

function rect(x: number, y: number, w: number, h: number, layer: string, closed = true): CadEntity {
  return {
    id: createEntityId(),
    type: 'LWPOLYLINE',
    layer,
    closed,
    points: [
      { x, y },
      { x: x + w, y },
      { x: x + w, y: y + h },
      { x, y: y + h },
    ],
  };
}

function solidRect(x: number, y: number, w: number, h: number, layer: string): CadEntity {
  return {
    id: createEntityId(),
    type: 'SOLID',
    layer,
    points: [
      { x, y },
      { x: x + w, y },
      { x: x + w, y: y + h },
      { x, y: y + h },
    ],
  };
}

function text(
  x: number,
  y: number,
  content: string,
  height: number,
  layer: string,
  align: 'left' | 'center' | 'right' = 'center',
  rotation = 0
): CadEntity {
  return { id: createEntityId(), type: 'TEXT', x, y, text: content, height, rotation, align, layer };
}

function dimAligned(
  x1: number,
  y1: number,
  x2: number,
  y2: number,
  tx: number,
  ty: number,
  layer = 'DIM'
): CadEntity {
  return {
    id: createEntityId(),
    type: 'DIMENSION',
    dimType: 'aligned',
    orientation: 'aligned',
    layer,
    p1: { x: x1, y: y1 },
    p2: { x: x2, y: y2 },
    textPos: { x: tx, y: ty },
    value: Math.hypot(x2 - x1, y2 - y1),
  };
}

export function createSampleHousePlan(): CadDocument {
  const entities: CadEntity[] = [];
  const W = 5000;
  const L = 14000;
  const wallT = 200;

  // Grid Axes (Trục định vị 1-4, A-B)
  const yAxes = [
    { y: 0, label: '1' },
    { y: 4500, label: '2' },
    { y: 9200, label: '3' },
    { y: 14000, label: '4' },
  ];
  for (const ax of yAxes) {
    entities.push(line(-1200, ax.y, W + 900, ax.y, 'AXIS', 'CENTER'));
    entities.push({ id: createEntityId(), type: 'CIRCLE', cx: -1550, cy: ax.y, r: 320, layer: 'AXIS' });
    entities.push(text(-1550, ax.y - 110, ax.label, 300, 'AXIS', 'center'));
  }

  const xAxes = [
    { x: 0, label: 'A' },
    { x: 5000, label: 'B' },
  ];
  for (const ax of xAxes) {
    entities.push(line(ax.x, -1200, ax.x, L + 900, 'AXIS', 'CENTER'));
    entities.push({ id: createEntityId(), type: 'CIRCLE', cx: ax.x, cy: -1550, r: 320, layer: 'AXIS' });
    entities.push(text(ax.x, -1660, ax.label, 300, 'AXIS', 'center'));
  }

  // Outer perimeter walls (double line wall)
  entities.push(rect(0, 0, W, L, 'WALL'));
  entities.push(rect(wallT, wallT, W - wallT * 2, L - wallT * 2, 'WALL'));

  // Columns 200x200 (Cột BTCT)
  for (const cx of [0, W - 200]) {
    for (const cy of [0, 4400, 9100, L - 200]) {
      entities.push(solidRect(cx, cy, 200, 200, 'COLUMN'));
    }
  }

  // Partition walls
  // Living room / Staircase divider at y = 4500 (opening for hallway on right)
  entities.push(rect(wallT, 4450, 2600, 120, 'WALL'));
  // Kitchen / Bedroom divider at y = 9200 (door opening 900mm)
  entities.push(rect(wallT, 9150, 1400, 120, 'WALL'));
  entities.push(rect(2500, 9150, 2300, 120, 'WALL'));
  // WC wall at top-right corner
  entities.push(rect(3100, 9270, 120, 2300, 'WALL'));
  entities.push(rect(3100, 11570, 1700, 120, 'WALL'));

  // Main front door (2 leaves, width 1600)
  entities.push(line(1700, 0, 1700, 800, 'DOOR'));
  entities.push({ id: createEntityId(), type: 'ARC', cx: 1700, cy: 0, r: 800, startAngle: 0, endAngle: Math.PI / 2, layer: 'DOOR' });
  entities.push(line(3300, 0, 3300, 800, 'DOOR'));
  entities.push({ id: createEntityId(), type: 'ARC', cx: 3300, cy: 0, r: 800, startAngle: Math.PI / 2, endAngle: Math.PI, layer: 'DOOR' });

  // Bedroom door (900mm)
  entities.push(line(1600, 9270, 1600, 10170, 'DOOR'));
  entities.push({
    id: createEntityId(),
    type: 'ARC',
    cx: 1600,
    cy: 9270,
    r: 900,
    startAngle: 0,
    endAngle: Math.PI / 2,
    layer: 'DOOR',
  });

  // Staircase (Cầu thang 11 bậc)
  entities.push(rect(200, 4650, 2200, 3200, 'FURNITURE'));
  for (let i = 1; i <= 10; i++) {
    entities.push(line(200, 4650 + i * 290, 1250, 4650 + i * 290, 'FURNITURE'));
    entities.push(line(1350, 4650 + i * 290, 2400, 4650 + i * 290, 'FURNITURE'));
  }
  entities.push(line(1250, 4650, 1250, 7850, 'FURNITURE'));
  entities.push(line(1350, 4650, 1350, 7850, 'FURNITURE'));

  // Living room Sofa & Coffee table
  entities.push(rect(400, 1200, 850, 2400, 'FURNITURE'));
  entities.push(rect(1650, 1700, 750, 1300, 'FURNITURE'));
  // Kitchen counter
  entities.push(rect(3900, 5000, 850, 3600, 'FURNITURE'));
  // Dining table
  entities.push(rect(2600, 6200, 900, 1600, 'FURNITURE'));
  // Bedroom bed (1800x2000)
  entities.push(rect(400, 11400, 1800, 2000, 'FURNITURE'));

  // Room labels
  entities.push(text(2600, 2300, 'PHÒNG KHÁCH', 260, 'TEXT', 'center'));
  entities.push(text(2600, 1950, '21.5 m²', 180, 'TEXT', 'center'));
  entities.push(text(3200, 7000, 'BẾP + ĂN', 240, 'TEXT', 'center'));
  entities.push(text(1300, 6200, 'CẦU THANG', 200, 'TEXT', 'center'));
  entities.push(text(1600, 12300, 'PHÒNG NGỦ 01', 240, 'TEXT', 'center'));
  entities.push(text(3950, 10350, 'WC', 220, 'TEXT', 'center'));
  entities.push(text(2500, -2500, 'MẶT BẰNG TẦNG 1 — NHÀ PHỐ 5×14m (Đơn vị: mm)', 280, 'TEXT', 'center'));

  // Dimensions (Dim tổng & Dim trục)
  entities.push(dimAligned(0, 0, 5000, 0, 2500, -750));
  entities.push(dimAligned(5000, 0, 5000, 4500, 5650, 2250));
  entities.push(dimAligned(5000, 4500, 5000, 9200, 5650, 6850));
  entities.push(dimAligned(5000, 9200, 5000, 14000, 5650, 11600));
  entities.push(dimAligned(5000, 0, 5000, 14000, 6450, 7000));
  entities.push(dimAligned(0, 14000, 5000, 14000, 2500, 14750));

  // Paper Space Layout1 (Khổ giấy A3 420×297mm + Khung tên + Viewport chiếu từ Model Space)
  const layoutEnts: CadEntity[] = [
    rect(0, 0, 420, 297, 'WALL'),
    rect(10, 10, 400, 277, 'WALL'),
    // Title block (Khung tên bên phải dưới)
    rect(260, 10, 150, 62, 'WALL'),
    line(260, 56, 410, 56, 'WALL'),
    line(260, 40, 410, 40, 'WALL'),
    line(260, 24, 410, 24, 'WALL'),
    line(335, 10, 335, 40, 'WALL'),
    text(335, 61, 'CÔNG TRÌNH: NHÀ PHỐ 5×14m', 4.5, 'TEXT', 'center'),
    text(335, 46, 'MẶT BẰNG KIẾN TRÚC TẦNG 1', 4.2, 'TEXT', 'center'),
    text(297, 30, 'TỶ LỆ: 1/75', 3.5, 'TEXT', 'center'),
    text(372, 30, 'KHỔ GIẤY: A3', 3.5, 'TEXT', 'center'),
    text(297, 15, 'HNL CAD PRO', 3.6, 'COLUMN', 'center'),
    text(372, 15, 'KÝ HIỆU: KT-01', 3.6, 'DIM', 'center'),
  ];

  const layouts: import('./types').CadLayout[] = [
    { name: 'Model', isModel: true, tabOrder: 0, entities, viewports: [] },
    {
      name: 'KT-01 (A3)',
      isModel: false,
      tabOrder: 1,
      entities: layoutEnts,
      viewports: [
        {
          id: createEntityId(),
          centerX: 140,
          centerY: 152,
          width: 240,
          height: 256,
          viewCenterX: 2400,
          viewCenterY: 6600,
          viewHeight: 19200,
          twistAngle: 0,
          layer: '0',
        },
      ],
    },
  ];

  return {
    name: 'Mat_Bang_Nha_Pho_5x14m.dxf',
    sourceFormat: 'dxf',
    version: 'AC1015',
    layers: [
      { name: '0', colorIndex: 7, visible: true, locked: false },
      { name: 'WALL', colorIndex: 7, visible: true, locked: false },
      { name: 'COLUMN', colorIndex: 1, visible: true, locked: false },
      { name: 'AXIS', colorIndex: 8, visible: true, locked: false, lineType: 'CENTER' },
      { name: 'DOOR', colorIndex: 4, visible: true, locked: false },
      { name: 'FURNITURE', colorIndex: 3, visible: true, locked: false },
      { name: 'DIM', colorIndex: 2, visible: true, locked: false },
      { name: 'TEXT', colorIndex: 4, visible: true, locked: false },
    ],
    entities,
    layouts,
    activeLayoutName: 'Model',
    fontEncoding: 'auto',
    dimSettings: {
      unit: 'mm',
      scaleFactor: 1,
      precision: 0,
      textHeight: 190,
      colorIndex: 2,
      arrowStyle: 'tick',
    },
  };
}

export function createSampleMechanicalPart(): CadDocument {
  const entities: CadEntity[] = [];
  // Flange outer Ø160, Pitch circle Ø120, Bore Ø50
  entities.push({ id: createEntityId(), type: 'CIRCLE', cx: 0, cy: 0, r: 80, layer: 'OUTLINE' });
  entities.push({ id: createEntityId(), type: 'CIRCLE', cx: 0, cy: 0, r: 60, layer: 'CENTER', lineType: 'CENTER' });
  entities.push({ id: createEntityId(), type: 'CIRCLE', cx: 0, cy: 0, r: 32, layer: 'OUTLINE' });
  entities.push({ id: createEntityId(), type: 'CIRCLE', cx: 0, cy: 0, r: 25, layer: 'OUTLINE' });

  // Centerlines
  entities.push(line(-95, 0, 95, 0, 'CENTER', 'CENTER'));
  entities.push(line(0, -95, 0, 95, 'CENTER', 'CENTER'));

  // 8 bolt holes Ø12 on pitch circle R60
  for (let i = 0; i < 8; i++) {
    const a = (i * Math.PI) / 4;
    const bx = Math.cos(a) * 60;
    const by = Math.sin(a) * 60;
    entities.push({ id: createEntityId(), type: 'CIRCLE', cx: bx, cy: by, r: 6, layer: 'OUTLINE' });
    entities.push(line(bx - 10, by, bx + 10, by, 'CENTER', 'CENTER'));
    entities.push(line(bx, by - 10, bx, by + 10, 'CENTER', 'CENTER'));
  }

  // Keyway slot on top of bore
  entities.push(rect(-6, 22, 12, 8, 'OUTLINE'));

  // Dimensions
  entities.push({
    id: createEntityId(),
    type: 'DIMENSION',
    dimType: 'diameter',
    layer: 'DIM',
    p1: { x: 0, y: 0 },
    p2: { x: 80 * Math.cos(Math.PI / 6), y: 80 * Math.sin(Math.PI / 6) },
    textPos: { x: 96, y: 58 },
    value: 160,
  });
  entities.push({
    id: createEntityId(),
    type: 'DIMENSION',
    dimType: 'radius',
    layer: 'DIM',
    p1: { x: 0, y: 0 },
    p2: { x: -60 * Math.cos(Math.PI / 4), y: 60 * Math.sin(Math.PI / 4) },
    textPos: { x: -78, y: 68 },
    value: 60,
  });
  entities.push(dimAligned(-25, 0, 25, 0, 0, -98));
  entities.push(text(0, -118, 'MẶT BÍCH CƠ KHÍ Ø160 — 8×Ø12 PCD 120', 8, 'TEXT', 'center'));

  return {
    name: 'Mat_Bich_Co_Khi_D160.dxf',
    sourceFormat: 'dxf',
    version: 'AC1015',
    layers: [
      { name: '0', colorIndex: 7, visible: true, locked: false },
      { name: 'OUTLINE', colorIndex: 7, visible: true, locked: false },
      { name: 'CENTER', colorIndex: 1, visible: true, locked: false, lineType: 'CENTER' },
      { name: 'DIM', colorIndex: 4, visible: true, locked: false },
      { name: 'TEXT', colorIndex: 3, visible: true, locked: false },
    ],
    entities,
    dimSettings: {
      unit: 'mm',
      scaleFactor: 1,
      precision: 1,
      textHeight: 6,
      colorIndex: 4,
      arrowStyle: 'arrow',
    },
  };
}

export function createBlankDocument(): CadDocument {
  return {
    name: `Ban_Ve_Moi_${new Date().toISOString().slice(0, 10)}.dxf`,
    sourceFormat: 'new',
    version: 'AC1015',
    layers: [
      { name: '0', colorIndex: 7, visible: true, locked: false },
      { name: 'NET_CHINH', colorIndex: 7, visible: true, locked: false },
      { name: 'DIM', colorIndex: 2, visible: true, locked: false },
      { name: 'GHI_CHU', colorIndex: 4, visible: true, locked: false },
      { name: 'TRUC', colorIndex: 1, visible: true, locked: false, lineType: 'CENTER' },
    ],
    entities: [],
    dimSettings: {
      unit: 'mm',
      scaleFactor: 1,
      precision: 1,
      textHeight: 0,
      colorIndex: 2,
      arrowStyle: 'tick',
    },
  };
}
