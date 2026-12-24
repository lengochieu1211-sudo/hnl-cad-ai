export interface Point2D {
  x: number;
  y: number;
}

export interface PolyVertex {
  x: number;
  y: number;
  bulge?: number;
}

export interface ClipRegion {
  polygon: Point2D[];
  inverted?: boolean;
}

export interface CadLayer {
  name: string;
  handle?: string;
  colorIndex: number; // ACI 1..255 (7 = white/black)
  hexColor?: string;
  visible: boolean;
  off?: boolean; // Layer On/Off state (separate from Freeze)
  frozen?: boolean; // Global Freeze state
  locked: boolean;
  lineType?: string;
  dashPattern?: number[];
  lineWidth?: number; // Layer lineweight in px (mapped from AutoCAD 1/100mm)
  alpha?: number; // Layer transparency opacity (0..1)
}

export interface BaseEntity {
  id: string;
  type: string;
  layer: string;
  colorIndex?: number; // undefined or 256 => ByLayer
  hexColor?: string;
  lineType?: 'CONTINUOUS' | 'DASHED' | 'CENTER' | 'DOT' | string;
  dashPattern?: number[];
  lineWidth?: number; // screen line weight override (mm or px)
  alpha?: number; // Entity transparency opacity (0..1)
  clipRegions?: ClipRegion[]; // Active XCLIP (SPATIAL_FILTER) clip polygons
  blockGroupId?: string; // Groups expanded INSERT or DIMENSION entities so tapping selects the whole Block/Dim
  blockName?: string; // Original AutoCAD Block name
  insertLayers?: string[]; // Ancestor INSERT layer names so Freeze/VP-Freeze/Off on an INSERT layer hides the whole block
  dimGroupMeta?: { value: number; text?: string; dimType?: string };
  isConstructionLine?: boolean; // RAY/XLINE excluded from Zoom Fit bounds
}

export interface LineEntity extends BaseEntity {
  type: 'LINE';
  x1: number;
  y1: number;
  x2: number;
  y2: number;
}

export interface PolylineEntity extends BaseEntity {
  type: 'LWPOLYLINE';
  points: PolyVertex[];
  closed: boolean;
  imageRef?: { definitionHandle?: string; fileName?: string };
  constantWidth?: number; // AutoCAD world-unit polyline width (thick walls/arrows)
}

export interface CircleEntity extends BaseEntity {
  type: 'CIRCLE';
  cx: number;
  cy: number;
  r: number;
}

export interface ArcEntity extends BaseEntity {
  type: 'ARC';
  cx: number;
  cy: number;
  r: number;
  startAngle: number; // radians
  endAngle: number; // radians
}

export interface EllipseEntity extends BaseEntity {
  type: 'ELLIPSE';
  cx: number;
  cy: number;
  rx: number;
  ry: number;
  rotation: number; // radians
  startAngle: number;
  endAngle: number;
}

export interface SplineEntity extends BaseEntity {
  type: 'SPLINE';
  points: Point2D[];
  closed?: boolean;
}

export interface TextEntity extends BaseEntity {
  type: 'TEXT';
  x: number;
  y: number;
  text: string;
  rawText?: string;
  fontName?: string;
  styleName?: string;
  fontFamily?: 'sans' | 'serif' | 'mono';
  bold?: boolean;
  italic?: boolean;
  height: number;
  rotation: number; // radians
  align?: 'left' | 'center' | 'right';
  attrBaseline?: 'top' | 'middle' | 'bottom';
  annotationLayout?: { attachment: number; width?: number; spacing?: number };
}

export type DimensionKind = 'aligned' | 'linear' | 'radius' | 'diameter' | 'angular';

export interface DimensionEntity extends BaseEntity {
  type: 'DIMENSION';
  dimType: DimensionKind;
  p1: Point2D; // First measurement point (or center for radius/diameter/angular)
  p2: Point2D; // Second measurement point (or point on circle / arm1)
  p3?: Point2D; // Third point for angular dim (arm2)
  textPos: Point2D; // Position of dimension line / text
  orientation?: 'horizontal' | 'vertical' | 'aligned';
  value: number; // raw drawing units (or degrees for angular)
  overrideText?: string;
  rawOverrideText?: string;
  textHeight?: number;
}

export interface RevCloudEntity extends BaseEntity {
  type: 'REVCLOUD';
  points: Point2D[];
  closed?: boolean;
}

export interface SketchEntity extends BaseEntity {
  type: 'SKETCH';
  points: Point2D[];
}

export interface SolidEntity extends BaseEntity {
  type: 'SOLID';
  leaderArrowhead?: true;
  points: Point2D[];
}

export interface HatchPatternLine {
  base: Point2D;
  direction: Point2D;
  offset: Point2D;
  dashes: number[];
}

export interface HatchEntity extends BaseEntity {
  type: 'HATCH';
  loops: Point2D[][];
  solid?: boolean;
  patternName?: string;
  patternLines?: HatchPatternLine[];
  opacity?: number;
}

export interface WipeoutEntity extends BaseEntity {
  type: 'WIPEOUT';
  points: Point2D[];
}

export interface PointEntity extends BaseEntity {
  type: 'POINT';
  x: number;
  y: number;
}

export type CadEntity =
  | LineEntity
  | PolylineEntity
  | CircleEntity
  | ArcEntity
  | EllipseEntity
  | SplineEntity
  | TextEntity
  | DimensionEntity
  | RevCloudEntity
  | SketchEntity
  | SolidEntity
  | HatchEntity
  | WipeoutEntity
  | PointEntity;

export type UnitType = 'mm' | 'cm' | 'm' | 'in' | 'ft';

export interface DimSettings {
  unit: UnitType;
  scaleFactor: number; // multiplies raw drawing units into display unit
  precision: number; // 0..4
  textHeight: number; // in drawing units (0 = auto)
  colorIndex: number; // default 2 (yellow) or 4 (cyan)
  arrowStyle: 'tick' | 'arrow';
}

export interface CadViewport {
  id: string;
  centerX: number;
  centerY: number;
  width: number;
  height: number;
  viewCenterX: number;
  viewCenterY: number;
  viewHeight: number;
  twistAngle: number; // radians
  layer: string;
  frozenLayers?: string[]; // Layers frozen specifically inside this Viewport (VP Freeze)
  clipPolygon?: Point2D[]; // Optional polygonal clip boundary in Paper Space
}

export interface CadLayout {
  name: string;
  isModel: boolean;
  tabOrder: number;
  entities: CadEntity[];
  viewports: CadViewport[];
}

export interface CadDocument {
  name: string;
  sourceFormat: 'dxf' | 'dwg' | 'new';
  /** ASCII DXF OLE records detected but not rendered or opened. Includes definitions. */
  unsupportedOleFrames?: number;
  version?: string;
  layers: CadLayer[];
  entities: CadEntity[];
  layouts?: CadLayout[];
  activeLayoutName?: string;
  /** Authored 2D model camera; never changes the drawing or Zoom Extents. */
  sourceModelView?: import('./sourceModelView').ModelView;
  fontEncoding?: 'auto' | 'unicode' | 'tcvn3' | 'vni';
  dimSettings: DimSettings;
}

export type ToolId =
  | 'pan'
  | 'select'
  | 'zoom_window'
  | 'line'
  | 'polyline'
  | 'rect'
  | 'circle'
  | 'arc'
  | 'ellipse'
  | 'text'
  | 'revcloud'
  | 'sketch'
  | 'dim_aligned'
  | 'dim_linear'
  | 'dim_radius'
  | 'dim_diameter'
  | 'dim_angle'
  | 'measure_dist'
  | 'measure_area'
  | 'measure_coord'
  | 'move'
  | 'copy'
  | 'rotate'
  | 'scale'
  | 'mirror'
  | 'offset'
  | 'trim';

export type SnapType = 'end' | 'mid' | 'center' | 'quad' | 'int' | 'perp' | 'near' | 'grid';

export interface SnapResult {
  point: Point2D;
  type: SnapType;
  entityId?: string;
}

export interface Bounds2D {
  minX: number;
  minY: number;
  maxX: number;
  maxY: number;
}

let _nextEntitySeq = 1;
export function createEntityId(): string {
  return 'e' + (_nextEntitySeq++).toString(36);
}
