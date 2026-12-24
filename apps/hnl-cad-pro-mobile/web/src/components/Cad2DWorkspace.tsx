import { cameraForSourceView } from '../cad2d/sourceModelView';
import { readViewerState, resumeNumber, useViewerCheckpoint } from '../bridge/viewerResume';
import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import {
  ArrowLeft,
  Check,
  Circle,
  Cloud,
  Copy,
  Crosshair,
  Download,
  Eye,
  EyeOff,
  FileCode2,
  FlipHorizontal2,
  Grid,
  Hand,
  Image as ImageIcon,
  Layers,
  LayoutGrid,
  Magnet,
  Maximize2,
  Minus,
  Moon,
  MousePointer2,
  Move,
  Pencil,
  PenTool,
  Redo2,
  RotateCw,
  Ruler,
  Save,
  Scaling,
  Scissors,
  Search,
  Settings,
  Share2,
  SlidersHorizontal,
  Spline,
  Square,
  Sun,
  Trash2,
  Type,
  Undo2,
  X,
  ZoomIn,
} from 'lucide-react';
import { notifyUser, registerAndroidBackHandler, saveOrDownloadFile, shareFileNative } from '../bridge/androidBridge';
import { initialHideHatches } from '../cad2d/hatchVisibility';
import { canWriteDxfHatch, exportDocumentToDxf } from '../cad2d/dxfWriter';
import {
  applyOrtho,
  buildLayerMap,
  dist2D,
  documentBounds,
  entityBounds,
  findHitEntity,
  findSnapPoint,
  formatDimValue,
  isEntityVisibleOnLayers,
  isLayerLocked,
  mirrorEntity,
  offsetEntity,
  parsePrecisionInput,
  polygonAreaAndPerimeter,
  rotateEntity,
  scaleEntity,
  translateEntity,
  trimLineEntity,
} from '../cad2d/geometry';
import { Camera2D, computeNiceGridStep, renderCad2D, screenToWorld, worldToScreen } from '../cad2d/renderer';
import {
  CadDocument,
  CadEntity,
  CadLayer,
  createEntityId,
  DimSettings,
  Point2D,
  SnapResult,
  TextEntity,
  ToolId,
} from '../cad2d/types';
import { decodeCadText, FontEncodingMode } from '../cad2d/vietnameseFonts';
import { Lang, STRINGS } from '../i18n/strings';
import { DimSettingsModal } from './DimSettingsModal';
import { FindTextModal } from './FindTextModal';
import { LayerModal } from './LayerModal';
import { PropertiesSheet } from './PropertiesSheet';

type BottomTab = 'view' | 'draw' | 'dim' | 'modify';

interface Cad2DWorkspaceProps {
  initialDoc: CadDocument;
  lang: Lang;
  onBack: () => void;
  resumeId?: string;
}

function circleFrom3Points(a: Point2D, b: Point2D, c: Point2D) {
  const d = 2 * (a.x * (b.y - c.y) + b.x * (c.y - a.y) + c.x * (a.y - b.y));
  if (Math.abs(d) < 1e-8) return null;
  const a2 = a.x * a.x + a.y * a.y;
  const b2 = b.x * b.x + b.y * b.y;
  const c2 = c.x * c.x + c.y * c.y;
  const ux = (a2 * (b.y - c.y) + b2 * (c.y - a.y) + c2 * (a.y - b.y)) / d;
  const uy = (a2 * (c.x - b.x) + b2 * (a.x - c.x) + c2 * (b.x - a.x)) / d;
  const r = Math.hypot(a.x - ux, a.y - uy);
  return { cx: ux, cy: uy, r };
}

function redecodeEntities(entities: CadEntity[], mode: FontEncodingMode): CadEntity[] {
  return entities.map((e) => {
    if (e.type === 'TEXT' && e.rawText) {
      const dec = decodeCadText(e.rawText, { fontName: e.fontName, styleName: e.styleName, mode });
      return { ...e, text: dec.text, fontFamily: dec.fontFamily, bold: dec.bold, italic: dec.italic };
    }
    if (e.type === 'DIMENSION' && e.rawOverrideText) {
      const dec = decodeCadText(e.rawOverrideText, { mode });
      return { ...e, overrideText: dec.text };
    }
    return e;
  });
}

export const Cad2DWorkspace: React.FC<Cad2DWorkspaceProps> = ({ initialDoc, lang, onBack, resumeId }) => {
  const [saved] = useState(() => readViewerState(resumeId, '2d'));
  const t = STRINGS[lang];
  const canvasRef = useRef<HTMLCanvasElement | null>(null);

  const [doc, setDoc] = useState<CadDocument>(() => {
    const layout = initialDoc.layouts?.find(l => l.name === saved?.layout);
    const visibility = new Map<string, boolean>();
    if (Array.isArray(saved?.layerOverrides)) for (const item of saved.layerOverrides) {
      if (Array.isArray(item) && typeof item[0] === 'string' && typeof item[1] === 'boolean') visibility.set(item[0], item[1]);
    }
    return {
      ...initialDoc,
      layers: visibility.size ? initialDoc.layers.map(l => visibility.has(l.name)
        ? { ...l, visible: visibility.get(l.name)! } : l) : initialDoc.layers,
      ...(layout ? { activeLayoutName: layout.name, entities: layout.entities } : {}),
    };
  });
  const [undoStack, setUndoStack] = useState<CadEntity[][]>([]);
  const [redoStack, setRedoStack] = useState<CadEntity[][]>([]);

  const [activeTab, setActiveTab] = useState<BottomTab>('view');
  const [activeTool, setActiveTool] = useState<ToolId>('pan');
  const [activeLayer, setActiveLayer] = useState<string>(initialDoc.layers[0]?.name || '0');
  const [selectedIds, setSelectedIds] = useState<Set<string>>(new Set());

  // CAD drafting toggles
  const [lightTheme, setLightTheme] = useState(saved?.lightTheme === true);
  const [showGrid, setShowGrid] = useState(saved?.showGrid !== false);
  const [hideHatches, setHideHatches] = useState(() => initialHideHatches(initialDoc, saved?.hideHatches));
  const [osnap, setOsnap] = useState(true);
  const [ortho, setOrtho] = useState(false);
  const [showLoupe, setShowLoupe] = useState(true);

  // Interactive committed states (draft/measure points & glide-parked snap target)
  const [draftPoints, setDraftPoints] = useState<Point2D[]>([]);
  const [measurePoints, setMeasurePoints] = useState<Point2D[]>([]);
  const [highlightEntityId, setHighlightEntityId] = useState<string | null>(null);
  const [parkedTarget, setParkedTarget] = useState<{ pt: Point2D; snapType?: string } | null>(null);

  // Inputs & Modals
  const [precisionText, setPrecisionText] = useState('');
  const [offsetDistance, setOffsetDistance] = useState('200');
  const [offsetTargetId, setOffsetTargetId] = useState<string | null>(null);
  const [showLayers, setShowLayers] = useState(false);
  const [showDimSettings, setShowDimSettings] = useState(false);
  const [showFindText, setShowFindText] = useState(false);
  const [showExportMenu, setShowExportMenu] = useState(false);
  const [exportRisk, setExportRisk] = useState<{ format: 'DXF' | 'SVG'; share: boolean; warnings: string[] } | null>(null);
  const [pendingTextPos, setPendingTextPos] = useState<Point2D | null>(null);
  const [textDraftValue, setTextDraftValue] = useState('');
  const [textDraftHeight, setTextDraftHeight] = useState('200');
  const [statusBanner, setStatusBanner] = useState<string | null>(null);

  // =========================================================================
  // ZERO-REACT-RERENDER 60FPS IMPERATIVE RENDER PIPELINE
  // All high-frequency touch coordinates, camera transforms, loupe positions,
  // OSNAP targets, and marquee boxes live in refs and flush via a single rAF!
  // =========================================================================
  const cameraRef = useRef<Camera2D>({ offsetX: 180, offsetY: 360, zoom: 0.05 });
  const canvasSizeRef = useRef<{ width: number; height: number }>({ width: 0, height: 0 });
  const initialViewReady = useRef(false);
  useViewerCheckpoint(resumeId, '2d', () => {
    const { width, height } = canvasSizeRef.current;
    if (!initialViewReady.current || !width || !height) return;
    const { zoom, offsetX, offsetY } = cameraRef.current;
    const originalVisibility = new Map(initialDoc.layers.map(l => [l.name, l.visible]));
    const layerOverrides = doc.layers.filter(l => originalVisibility.has(l.name) && originalVisibility.get(l.name) !== l.visible)
      .slice(0, 256).map(l => [l.name, l.visible]);
    return { zoom, worldX: (width / 2 - offsetX) / zoom, worldY: (offsetY - height / 2) / zoom,
      layout: doc.activeLayoutName, layerOverrides, lightTheme, showGrid, hideHatches };
  });
  const cursorWorldRef = useRef<Point2D | null>(null);
  const touchScreenRef = useRef<Point2D | null>(null);
  const snapRef = useRef<SnapResult | null>(null);
  const parkedCrosshairRef = useRef(false);
  const parkedTargetRef = useRef<{ pt: Point2D; snapType?: string } | null>(null);
  const glideStartRef = useRef<{ screen: Point2D; moved: boolean; pointerType: string } | null>(null);
  const marqueeRef = useRef<{ start: Point2D; end: Point2D } | null>(null);
  const liveSketchRef = useRef<Point2D[] | null>(null);
  const isInteractingRef = useRef(false);
  const interactEndTimerRef = useRef<number | null>(null);
  const rafPendingRef = useRef(false);

  const docRef = useRef(doc);
  docRef.current = doc;
  const selectedIdsRef = useRef(selectedIds);
  selectedIdsRef.current = selectedIds;
  const activeToolRef = useRef(activeTool);
  activeToolRef.current = activeTool;
  const draftPointsRef = useRef(draftPoints);
  draftPointsRef.current = draftPoints;
  const measurePointsRef = useRef(measurePoints);
  measurePointsRef.current = measurePoints;
  const lightThemeRef = useRef(lightTheme);
  lightThemeRef.current = lightTheme;
  const showGridRef = useRef(showGrid);
  showGridRef.current = showGrid;
  const hideHatchesRef = useRef(hideHatches);
  hideHatchesRef.current = hideHatches;
  const showLoupeRef = useRef(showLoupe);
  showLoupeRef.current = showLoupe;
  const highlightRef = useRef(highlightEntityId);
  highlightRef.current = highlightEntityId;

  const snapLabelMap = useMemo(
    () => ({
      end: t.snapEnd,
      mid: t.snapMid,
      center: t.snapCenter,
      quad: t.snapQuad,
      int: t.snapInt,
      perp: t.snapPerp,
      near: t.snapNear,
      grid: t.snapGrid,
    }),
    [t]
  );
  const snapLabelMapRef = useRef(snapLabelMap);
  snapLabelMapRef.current = snapLabelMap;

  const flushRender = useCallback(() => {
    rafPendingRef.current = false;
    const canvas = canvasRef.current;
    if (!canvas) return;
    renderCad2D(canvas, docRef.current, cameraRef.current, {
      selectedIds: selectedIdsRef.current,
      activeTool: activeToolRef.current,
      draftPoints: liveSketchRef.current || draftPointsRef.current,
      cursorWorld: cursorWorldRef.current,
      snap: snapRef.current,
      parkedCrosshair: parkedCrosshairRef.current,
      lightTheme: lightThemeRef.current,
      showGrid: showGridRef.current,
      hideHatches: hideHatchesRef.current,
      showLoupe: showLoupeRef.current,
      touchScreenPos: touchScreenRef.current,
      measurePoints: measurePointsRef.current,
      marqueeBox: marqueeRef.current,
      highlightEntityId: highlightRef.current,
      snapLabelMap: snapLabelMapRef.current,
      isInteracting: isInteractingRef.current,
      canvasWidth: canvasSizeRef.current.width,
      canvasHeight: canvasSizeRef.current.height,
    });
  }, []);

  const scheduleDraw = useCallback(() => {
    if (rafPendingRef.current) return;
    rafPendingRef.current = true;
    requestAnimationFrame(flushRender);
  }, [flushRender]);

  const markInteracting = useCallback((pointerHeld = false) => {
    isInteractingRef.current = true;
    if (interactEndTimerRef.current !== null) {
      window.clearTimeout(interactEndTimerRef.current);
      interactEndTimerRef.current = null;
    }
    // A held pointer may pause between moves. Only wheel zoom should settle by
    // timeout; pan/pinch settle on pointerup or pointercancel.
    if (pointerHeld) return;
    interactEndTimerRef.current = window.setTimeout(() => {
      isInteractingRef.current = false;
      interactEndTimerRef.current = null;
      scheduleDraw();
    }, 120);
  }, [scheduleDraw]);

  // Observe canvas resize cleanly without per-frame getBoundingClientRect()
  useEffect(() => {
    const canvas = canvasRef.current;
    if (!canvas) return;
    const updateSize = () => {
      const rect = canvas.getBoundingClientRect();
      canvasSizeRef.current = {
        width: Math.max(1, Math.floor(rect.width)),
        height: Math.max(1, Math.floor(rect.height)),
      };
      scheduleDraw();
    };
    updateSize();
    const ro = new ResizeObserver(updateSize);
    ro.observe(canvas);
    return () => {
      ro.disconnect();
      if (interactEndTimerRef.current !== null) window.clearTimeout(interactEndTimerRef.current);
    };
  }, [scheduleDraw]);

  // Trigger a redraw when committed React states change (doc, selection, theme, grid, draftPoints, etc.)
  useEffect(() => {
    scheduleDraw();
  }, [doc, selectedIds, activeTool, draftPoints, measurePoints, lightTheme, showGrid, hideHatches, showLoupe, highlightEntityId, scheduleDraw]);

  // Re-render once custom bundled Vietnamese TTF fonts finish loading
  useEffect(() => {
    if (document.fonts?.ready) {
      document.fonts.ready.then(() => scheduleDraw());
    }
  }, [scheduleDraw]);

  // Multi-touch pointer tracking
  const pointersRef = useRef<Map<number, Point2D>>(new Map());
  const pinchStartRef = useRef<{ dist: number; center: Point2D; cam: Camera2D } | null>(null);
  const panStartRef = useRef<{ screen: Point2D; cam: Camera2D; moved: boolean } | null>(null);
  const isDrawingSketchRef = useRef(false);
  const lastPanTapRef = useRef<{ time: number; pt: Point2D } | null>(null);

  const clearParkedTarget = useCallback(() => {
    parkedCrosshairRef.current = false;
    parkedTargetRef.current = null;
    glideStartRef.current = null;
    snapRef.current = null;
    cursorWorldRef.current = null;
    touchScreenRef.current = null;
    setParkedTarget(null);
  }, []);

  // Android hardware Back button hierarchy
  useEffect(() => {
    return registerAndroidBackHandler(() => {
      if (pendingTextPos) {
        setPendingTextPos(null);
        return true;
      }
      if (exportRisk) { setExportRisk(null); return true; }
      if (showExportMenu) {
        setShowExportMenu(false);
        return true;
      }
      if (showLayers) {
        setShowLayers(false);
        return true;
      }
      if (showDimSettings) {
        setShowDimSettings(false);
        return true;
      }
      if (showFindText) {
        setShowFindText(false);
        return true;
      }
      if (parkedTargetRef.current) {
        clearParkedTarget();
        scheduleDraw();
        return true;
      }
      if (draftPoints.length > 0 || measurePoints.length > 0 || offsetTargetId) {
        setDraftPoints([]);
        setMeasurePoints([]);
        setOffsetTargetId(null);
        return true;
      }
      if (selectedIds.size > 0) {
        setSelectedIds(new Set());
        return true;
      }
      onBack();
      return true;
    });
  }, [
    pendingTextPos,
    showExportMenu,
    exportRisk,
    showLayers,
    showDimSettings,
    showFindText,
    draftPoints.length,
    measurePoints.length,
    offsetTargetId,
    selectedIds.size,
    onBack,
    clearParkedTarget,
    scheduleDraw,
  ]);

  // Commit entities with undo history (and keep active layout synchronized!)
  const commitEntities = useCallback((updater: (prev: CadEntity[]) => CadEntity[]) => {
    setDoc((prevDoc) => {
      const nextEntities = updater(prevDoc.entities);
      setUndoStack((u) => [...u.slice(-49), prevDoc.entities]);
      setRedoStack([]);
      const nextLayouts = prevDoc.layouts?.map((l) =>
        l.name === prevDoc.activeLayoutName ? { ...l, entities: nextEntities } : l
      );
      return { ...prevDoc, entities: nextEntities, layouts: nextLayouts };
    });
  }, []);

  const handleUndo = () => {
    setUndoStack((prev) => {
      if (prev.length === 0) return prev;
      const last = prev[prev.length - 1];
      setDoc((d) => {
        setRedoStack((r) => [...r.slice(-49), d.entities]);
        const nextLayouts = d.layouts?.map((l) => (l.name === d.activeLayoutName ? { ...l, entities: last } : l));
        return { ...d, entities: last, layouts: nextLayouts };
      });
      return prev.slice(0, -1);
    });
  };

  const handleRedo = () => {
    setRedoStack((prev) => {
      if (prev.length === 0) return prev;
      const next = prev[prev.length - 1];
      setDoc((d) => {
        setUndoStack((u) => [...u.slice(-49), d.entities]);
        const nextLayouts = d.layouts?.map((l) => (l.name === d.activeLayoutName ? { ...l, entities: next } : l));
        return { ...d, entities: next, layouts: nextLayouts };
      });
      return prev.slice(0, -1);
    });
  };

  // Zoom extents / fit drawing to screen
  const zoomExtents = useCallback(
    (targetDoc?: CadDocument) => {
      const canvas = canvasRef.current;
      if (!canvas) return;
      const w = canvasSizeRef.current.width || canvas.getBoundingClientRect().width || 360;
      const h = canvasSizeRef.current.height || canvas.getBoundingClientRect().height || 640;
      const b = documentBounds(targetDoc || docRef.current);
      const bw = Math.max(b.maxX - b.minX, 10);
      const bh = Math.max(b.maxY - b.minY, 10);
      const pad = 0.84;
      const zoom = Math.min((w * pad) / bw, (h * pad) / bh);
      const cx = (b.minX + b.maxX) / 2;
      const cy = (b.minY + b.maxY) / 2;
      cameraRef.current = {
        zoom,
        offsetX: w / 2 - cx * zoom,
        offsetY: h / 2 + cy * zoom,
      };
      scheduleDraw();
    },
    [scheduleDraw]
  );

  useEffect(() => {
    const id = setTimeout(() => {
      const { width, height } = canvasSizeRef.current;
      const zoom = resumeNumber(saved?.zoom, 1e-10, 1e8, 0);
      if (zoom > 0 && width && height && typeof saved?.worldX === 'number' && typeof saved?.worldY === 'number') {
        cameraRef.current = { zoom, offsetX: width / 2 - saved.worldX * zoom, offsetY: height / 2 + saved.worldY * zoom };
        scheduleDraw();
      } else {
        const current=docRef.current;
        const model=!current.activeLayoutName||current.layouts?.some(l=>l.name===current.activeLayoutName&&l.isModel);
        const authored=model?cameraForSourceView(current.sourceModelView,width,height):undefined;
        if(authored){cameraRef.current=authored;scheduleDraw();}
        else zoomExtents();
      }
      initialViewReady.current = true;
    }, 40);
    return () => clearTimeout(id);
  }, [initialDoc, saved, scheduleDraw, zoomExtents]);

  // Switch Named Layout (Model <-> Layout1 / KT-01 / ...)
  const handleSwitchLayout = (layoutName: string) => {
    const target = doc.layouts?.find((l) => l.name === layoutName);
    if (!target) return;
    const nextDoc: CadDocument = {
      ...doc,
      activeLayoutName: target.name,
      entities: target.entities,
    };
    setDoc(nextDoc);
    docRef.current = nextDoc;
    setSelectedIds(new Set());
    setDraftPoints([]);
    setMeasurePoints([]);
    clearParkedTarget();
    setUndoStack([]);
    setRedoStack([]);
    setTimeout(() => zoomExtents(nextDoc), 20);
  };

  // Live switch Vietnamese font encoding across entire drawing & all layouts!
  const handleChangeFontEncoding = (mode: FontEncodingMode) => {
    setDoc((prev) => {
      const nextEntities = redecodeEntities(prev.entities, mode);
      const nextLayouts = prev.layouts?.map((l) => ({
        ...l,
        entities: l.name === prev.activeLayoutName ? nextEntities : redecodeEntities(l.entities, mode),
      }));
      return { ...prev, fontEncoding: mode, entities: nextEntities, layouts: nextLayouts };
    });
  };

  const switchTool = (tool: ToolId) => {
    setActiveTool(tool);
    setDraftPoints([]);
    setMeasurePoints([]);
    setOffsetTargetId(null);
    marqueeRef.current = null;
    clearParkedTarget();
    setStatusBanner(null);
    if (tool !== 'select' && !['move', 'copy', 'rotate', 'scale', 'mirror'].includes(tool)) {
      setSelectedIds(new Set());
    }
    scheduleDraw();
  };

  const ensureDimLayer = useCallback((): string => {
    const existing = docRef.current.layers.find((l) => l.name.toUpperCase() === 'DIM');
    if (existing) return existing.name;
    setDoc((prev) => ({
      ...prev,
      layers: [...prev.layers, { name: 'DIM', colorIndex: prev.dimSettings.colorIndex, visible: true, locked: false }],
    }));
    return 'DIM';
  }, []);

  const resolvePoint = useCallback(
    (screenPt: Point2D, anchor: Point2D | null): { pt: Point2D; snapRes: SnapResult | null } => {
      const cam = cameraRef.current;
      let wpt = screenToWorld(screenPt, cam);
      // Generous 28px magnetic mobile OSNAP tolerance so gliding near any vertex or line locks smoothly
      const tolWorld = 28 / Math.max(cam.zoom, 1e-6);
      const gridStep = computeNiceGridStep(cam.zoom);
      const snapRes = findSnapPoint(docRef.current, wpt, tolWorld, {
        osnap,
        gridSnap: showGrid && osnap,
        hideHatches: hideHatchesRef.current,
        gridStep,
        anchor,
      });
      if (snapRes) {
        wpt = snapRes.point;
      } else if (ortho && anchor) {
        wpt = applyOrtho(anchor, wpt);
      }
      return { pt: wpt, snapRes };
    },
    [osnap, ortho, showGrid]
  );

  const handlePointAction = useCallback(
    (pt: Point2D) => {
      const curDoc = docRef.current;
      const tolWorld = 16 / Math.max(cameraRef.current.zoom, 1e-6);

      if (activeTool === 'line') {
        if (draftPoints.length === 0) {
          setDraftPoints([pt]);
        } else {
          const p1 = draftPoints[0];
          if (dist2D(p1, pt) > 1e-6) {
            commitEntities((prev) => [
              ...prev,
              { id: createEntityId(), type: 'LINE', layer: activeLayer, x1: p1.x, y1: p1.y, x2: pt.x, y2: pt.y },
            ]);
          }
          setDraftPoints([pt]);
        }
        return;
      }

      if (activeTool === 'polyline' || activeTool === 'revcloud') {
        setDraftPoints((prev) => [...prev, pt]);
        return;
      }

      if (activeTool === 'rect') {
        if (draftPoints.length === 0) {
          setDraftPoints([pt]);
        } else {
          const a = draftPoints[0];
          commitEntities((prev) => [
            ...prev,
            {
              id: createEntityId(),
              type: 'LWPOLYLINE',
              layer: activeLayer,
              closed: true,
              points: [
                { x: a.x, y: a.y },
                { x: pt.x, y: a.y },
                { x: pt.x, y: pt.y },
                { x: a.x, y: pt.y },
              ],
            },
          ]);
          setDraftPoints([]);
        }
        return;
      }

      if (activeTool === 'circle') {
        if (draftPoints.length === 0) {
          setDraftPoints([pt]);
        } else {
          const c = draftPoints[0];
          const r = dist2D(c, pt);
          if (r > 1e-5) {
            commitEntities((prev) => [
              ...prev,
              { id: createEntityId(), type: 'CIRCLE', layer: activeLayer, cx: c.x, cy: c.y, r },
            ]);
          }
          setDraftPoints([]);
        }
        return;
      }

      if (activeTool === 'ellipse') {
        if (draftPoints.length === 0) {
          setDraftPoints([pt]);
        } else {
          const c = draftPoints[0];
          const rx = Math.max(1, Math.abs(pt.x - c.x));
          const ry = Math.max(1, Math.abs(pt.y - c.y));
          commitEntities((prev) => [
            ...prev,
            {
              id: createEntityId(),
              type: 'ELLIPSE',
              layer: activeLayer,
              cx: c.x,
              cy: c.y,
              rx,
              ry,
              rotation: 0,
              startAngle: 0,
              endAngle: Math.PI * 2,
            },
          ]);
          setDraftPoints([]);
        }
        return;
      }

      if (activeTool === 'arc') {
        if (draftPoints.length < 2) {
          setDraftPoints((prev) => [...prev, pt]);
        } else {
          const arcDef = circleFrom3Points(draftPoints[0], draftPoints[1], pt);
          if (arcDef && arcDef.r > 1e-4) {
            const a1 = Math.atan2(draftPoints[0].y - arcDef.cy, draftPoints[0].x - arcDef.cx);
            const a2 = Math.atan2(draftPoints[1].y - arcDef.cy, draftPoints[1].x - arcDef.cx);
            const a3 = Math.atan2(pt.y - arcDef.cy, pt.x - arcDef.cx);
            const norm = (ang: number) => ((ang % (Math.PI * 2)) + Math.PI * 2) % (Math.PI * 2);
            const ccwSweep = norm(norm(a2) - norm(a1)) < norm(norm(a3) - norm(a1));
            commitEntities((prev) => [
              ...prev,
              {
                id: createEntityId(),
                type: 'ARC',
                layer: activeLayer,
                cx: arcDef.cx,
                cy: arcDef.cy,
                r: arcDef.r,
                startAngle: ccwSweep ? a1 : a3,
                endAngle: ccwSweep ? a3 : a1,
              },
            ]);
          }
          setDraftPoints([]);
        }
        return;
      }

      if (activeTool === 'text') {
        const autoH = Math.max(10, Math.round(24 / Math.max(cameraRef.current.zoom, 0.001)));
        setTextDraftHeight(String(autoH));
        setTextDraftValue('');
        setPendingTextPos(pt);
        return;
      }

      if (activeTool === 'dim_aligned' || activeTool === 'dim_linear') {
        if (draftPoints.length < 2) {
          setDraftPoints((prev) => [...prev, pt]);
        } else {
          const p1 = draftPoints[0];
          const p2 = draftPoints[1];
          const isLinear = activeTool === 'dim_linear';
          const orient =
            Math.abs(pt.y - (p1.y + p2.y) / 2) >= Math.abs(pt.x - (p1.x + p2.x) / 2)
              ? 'horizontal'
              : 'vertical';
          const val = isLinear
            ? orient === 'horizontal'
              ? Math.abs(p2.x - p1.x)
              : Math.abs(p2.y - p1.y)
            : dist2D(p1, p2);
          const dimLayer = ensureDimLayer();
          commitEntities((prev) => [
            ...prev,
            {
              id: createEntityId(),
              type: 'DIMENSION',
              dimType: isLinear ? 'linear' : 'aligned',
              orientation: isLinear ? orient : 'aligned',
              layer: dimLayer,
              colorIndex: curDoc.dimSettings.colorIndex,
              p1,
              p2,
              textPos: pt,
              value: val,
            },
          ]);
          setDraftPoints([]);
        }
        return;
      }

      if (activeTool === 'dim_radius' || activeTool === 'dim_diameter') {
        const hit = findHitEntity(curDoc, pt, tolWorld * 1.4, hideHatchesRef.current);
        if (hit && (hit.type === 'CIRCLE' || hit.type === 'ARC')) {
          const c = { x: hit.cx, y: hit.cy };
          const ang = Math.atan2(pt.y - c.y, pt.x - c.x);
          const edgePt = { x: c.x + Math.cos(ang) * hit.r, y: c.y + Math.sin(ang) * hit.r };
          const textPos = { x: c.x + Math.cos(ang) * hit.r * 1.35, y: c.y + Math.sin(ang) * hit.r * 1.35 };
          const dimLayer = ensureDimLayer();
          commitEntities((prev) => [
            ...prev,
            {
              id: createEntityId(),
              type: 'DIMENSION',
              dimType: activeTool === 'dim_radius' ? 'radius' : 'diameter',
              layer: dimLayer,
              colorIndex: curDoc.dimSettings.colorIndex,
              p1: c,
              p2: edgePt,
              textPos,
              value: activeTool === 'dim_radius' ? hit.r : hit.r * 2,
            },
          ]);
        } else {
          setStatusBanner('Chạm vào một Đường tròn hoặc Cung tròn để ghi Dim R / Ø');
        }
        return;
      }

      if (activeTool === 'dim_angle') {
        if (draftPoints.length < 2) {
          setDraftPoints((prev) => [...prev, pt]);
        } else {
          const vertex = draftPoints[0];
          const arm1 = draftPoints[1];
          const arm2 = pt;
          const a1 = Math.atan2(arm1.y - vertex.y, arm1.x - vertex.x);
          const a2 = Math.atan2(arm2.y - vertex.y, arm2.x - vertex.x);
          let deg = (Math.abs(a2 - a1) * 180) / Math.PI;
          if (deg > 180) deg = 360 - deg;
          const midA = (a1 + a2) / 2;
          const dist = Math.max(dist2D(vertex, arm1), dist2D(vertex, arm2)) * 0.55;
          const dimLayer = ensureDimLayer();
          commitEntities((prev) => [
            ...prev,
            {
              id: createEntityId(),
              type: 'DIMENSION',
              dimType: 'angular',
              layer: dimLayer,
              colorIndex: curDoc.dimSettings.colorIndex,
              p1: vertex,
              p2: arm1,
              p3: arm2,
              textPos: { x: vertex.x + Math.cos(midA) * dist, y: vertex.y + Math.sin(midA) * dist },
              value: deg,
            },
          ]);
          setDraftPoints([]);
        }
        return;
      }

      if (activeTool === 'measure_dist') {
        setMeasurePoints((prev) => (prev.length >= 2 ? [pt] : [...prev, pt]));
        return;
      }
      if (activeTool === 'measure_area') {
        setMeasurePoints((prev) => [...prev, pt]);
        return;
      }
      if (activeTool === 'measure_coord') {
        setMeasurePoints([pt]);
        return;
      }

      if (activeTool === 'trim') {
        const hit = findHitEntity(curDoc, pt, tolWorld * 1.4, hideHatchesRef.current);
        if (hit && !isLayerLocked(curDoc.layers, hit.layer)) {
          const pieces = trimLineEntity(curDoc, hit, pt);
          if (pieces) {
            commitEntities((prev) => [...prev.filter((e) => e.id !== hit.id), ...pieces]);
          } else {
            setStatusBanner('Đoạn thẳng cần giao cắt với đối tượng khác để Trim');
          }
        }
        return;
      }

      if (activeTool === 'offset') {
        if (!offsetTargetId) {
          const hit = findHitEntity(curDoc, pt, tolWorld * 1.4, hideHatchesRef.current);
          if (hit) {
            setOffsetTargetId(hit.id);
            setSelectedIds(new Set([hit.id]));
          }
        } else {
          const target = curDoc.entities.find((e) => e.id === offsetTargetId);
          const d = parseFloat(offsetDistance) || 100;
          if (target) {
            const created = offsetEntity(target, pt, d);
            if (created) commitEntities((prev) => [...prev, created]);
          }
          setOffsetTargetId(null);
          setSelectedIds(new Set());
        }
        return;
      }

      if (['move', 'copy', 'rotate', 'scale', 'mirror'].includes(activeTool)) {
        if (selectedIds.size === 0) {
          const hit = findHitEntity(curDoc, pt, tolWorld * 1.4, hideHatchesRef.current);
          if (hit && !isLayerLocked(curDoc.layers, hit.layer)) {
            setSelectedIds(new Set([hit.id]));
          } else {
            setStatusBanner('Chạm vào đối tượng cần chỉnh sửa trước');
          }
          return;
        }
        if (draftPoints.length === 0) {
          setDraftPoints([pt]);
        } else {
          const base = draftPoints[0];
          const sel = selectedIds;
          if (activeTool === 'move') {
            const dx = pt.x - base.x;
            const dy = pt.y - base.y;
            commitEntities((prev) => prev.map((e) => (sel.has(e.id) ? translateEntity(e, dx, dy, false) : e)));
          } else if (activeTool === 'copy') {
            const dx = pt.x - base.x;
            const dy = pt.y - base.y;
            commitEntities((prev) => [
              ...prev,
              ...prev.filter((e) => sel.has(e.id)).map((e) => translateEntity(e, dx, dy, true)),
            ]);
          } else if (activeTool === 'rotate') {
            const angle = Math.atan2(pt.y - base.y, pt.x - base.x);
            commitEntities((prev) => prev.map((e) => (sel.has(e.id) ? rotateEntity(e, base, angle) : e)));
          } else if (activeTool === 'scale') {
            const d = dist2D(base, pt);
            const refLen = Math.max(10, 80 / Math.max(cameraRef.current.zoom, 0.001));
            const factor = Math.max(0.1, d / refLen);
            commitEntities((prev) => prev.map((e) => (sel.has(e.id) ? scaleEntity(e, base, factor) : e)));
          } else if (activeTool === 'mirror') {
            commitEntities((prev) => [
              ...prev,
              ...prev.filter((e) => sel.has(e.id)).map((e) => mirrorEntity(e, base, pt)),
            ]);
          }
          setDraftPoints([]);
        }
      }
    },
    [activeLayer, activeTool, commitEntities, draftPoints, ensureDimLayer, offsetDistance, offsetTargetId, selectedIds]
  );

  const finishPolyline = (closed = false) => {
    if (draftPoints.length >= 2) {
      if (activeTool === 'revcloud') {
        commitEntities((prev) => [
          ...prev,
          { id: createEntityId(), type: 'REVCLOUD', layer: activeLayer, colorIndex: 1, points: draftPoints, closed },
        ]);
      } else if (activeTool === 'polyline') {
        commitEntities((prev) => [
          ...prev,
          { id: createEntityId(), type: 'LWPOLYLINE', layer: activeLayer, points: draftPoints, closed },
        ]);
      }
    }
    setDraftPoints([]);
  };

  const handlePrecisionSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    const anchor = draftPoints.length > 0 ? draftPoints[draftPoints.length - 1] : null;
    const parsed = parsePrecisionInput(precisionText, anchor, cursorWorldRef.current);
    if (parsed) {
      handlePointAction(parsed);
      setPrecisionText('');
    } else {
      setStatusBanner('Nhập số (VD: 2500), @dx,dy (VD: @1000,500) hoặc @L<góc (VD: @2000<45)');
    }
  };

  const handlePlaceText = () => {
    if (!pendingTextPos || !textDraftValue.trim()) {
      setPendingTextPos(null);
      return;
    }
    const h = Math.max(1, parseFloat(textDraftHeight) || 150);
    commitEntities((prev) => [
      ...prev,
      {
        id: createEntityId(),
        type: 'TEXT',
        layer: activeLayer,
        x: pendingTextPos.x,
        y: pendingTextPos.y,
        text: textDraftValue.trim(),
        height: h,
        rotation: 0,
        align: 'left',
      },
    ]);
    setPendingTextPos(null);
  };

  const confirmParkedTarget = useCallback(() => {
    const parked = parkedTargetRef.current;
    if (!parked) return;
    const pt = parked.pt;
    clearParkedTarget();
    scheduleDraw();
    handlePointAction(pt);
  }, [clearParkedTarget, handlePointAction, scheduleDraw]);

  // Offset finger aim slightly above fingertip while gliding on touch screens so thumb doesn't obscure the snap
  const getAimScreenPt = (sp: Point2D, pointerType: string, isGliding: boolean): Point2D => {
    if (pointerType === 'touch' && isGliding) {
      return { x: sp.x, y: Math.max(8, sp.y - 32) };
    }
    return sp;
  };

  // Pointer & Multi-touch handlers (100% ref-driven during move -> ZERO React re-renders!)
  const getLocalPt = (e: React.PointerEvent<HTMLCanvasElement>): Point2D => {
    const rect = e.currentTarget.getBoundingClientRect();
    return { x: e.clientX - rect.left, y: e.clientY - rect.top };
  };

  const onPointerDown = (e: React.PointerEvent<HTMLCanvasElement>) => {
    if (showExportMenu) setShowExportMenu(false);
    e.currentTarget.setPointerCapture(e.pointerId);
    const sp = getLocalPt(e);
    pointersRef.current.set(e.pointerId, sp);

    if (pointersRef.current.size === 2) {
      const [p1, p2] = Array.from(pointersRef.current.values());
      pinchStartRef.current = {
        dist: Math.max(1, dist2D(p1, p2)),
        center: { x: (p1.x + p2.x) / 2, y: (p1.y + p2.y) / 2 },
        cam: { ...cameraRef.current },
      };
      panStartRef.current = null;
      glideStartRef.current = null;
      touchScreenRef.current = null;
      marqueeRef.current = null;
      isDrawingSketchRef.current = false;
      liveSketchRef.current = null;
      markInteracting(true);
      scheduleDraw();
      return;
    }

    if (pointersRef.current.size === 1) {
      const tool = activeToolRef.current;
      if (tool === 'pan') {
        panStartRef.current = { screen: sp, cam: { ...cameraRef.current }, moved: false };
      } else if (tool === 'select' || tool === 'zoom_window') {
        const wp = screenToWorld(sp, cameraRef.current);
        panStartRef.current = { screen: sp, cam: { ...cameraRef.current }, moved: false };
        marqueeRef.current = { start: wp, end: wp };
        scheduleDraw();
      } else if (tool === 'sketch') {
        const wp = screenToWorld(sp, cameraRef.current);
        isDrawingSketchRef.current = true;
        liveSketchRef.current = [wp];
        scheduleDraw();
      } else {
        glideStartRef.current = { screen: sp, moved: false, pointerType: e.pointerType };
        // If user taps near an already-parked snap marker, keep it locked until pointerup
        if (parkedTargetRef.current) {
          const parkedSc = worldToScreen(parkedTargetRef.current.pt, cameraRef.current);
          if (dist2D(sp, parkedSc) <= 44) {
            return;
          }
        }
        const pts = draftPointsRef.current;
        const anchor = pts.length > 0 ? pts[pts.length - 1] : null;
        const { pt, snapRes } = resolvePoint(sp, anchor);
        touchScreenRef.current = sp;
        cursorWorldRef.current = pt;
        snapRef.current = snapRes;
        parkedCrosshairRef.current = true;
        scheduleDraw();
      }
    }
  };

  const onPointerMove = (e: React.PointerEvent<HTMLCanvasElement>) => {
    const sp = getLocalPt(e);
    if (pointersRef.current.has(e.pointerId)) {
      pointersRef.current.set(e.pointerId, sp);
    }

    if (pointersRef.current.size === 2 && pinchStartRef.current) {
      const [p1, p2] = Array.from(pointersRef.current.values());
      const curDist = Math.max(1, dist2D(p1, p2));
      const curCenter = { x: (p1.x + p2.x) / 2, y: (p1.y + p2.y) / 2 };
      const init = pinchStartRef.current;
      const scale = curDist / init.dist;
      const newZoom = Math.max(1e-5, Math.min(1000, init.cam.zoom * scale));
      const worldCenterX = (init.center.x - init.cam.offsetX) / init.cam.zoom;
      const worldCenterY = (init.cam.offsetY - init.center.y) / init.cam.zoom;
      cameraRef.current = {
        zoom: newZoom,
        offsetX: curCenter.x - worldCenterX * newZoom,
        offsetY: curCenter.y + worldCenterY * newZoom,
      };
      markInteracting(true);
      scheduleDraw();
      return;
    }

    const tool = activeToolRef.current;
    if (pointersRef.current.size === 1) {
      if (tool === 'pan' && panStartRef.current) {
        const dx = sp.x - panStartRef.current.screen.x;
        const dy = sp.y - panStartRef.current.screen.y;
        if (Math.hypot(dx, dy) > 5) panStartRef.current.moved = true;
        cameraRef.current = {
          ...panStartRef.current.cam,
          offsetX: panStartRef.current.cam.offsetX + dx,
          offsetY: panStartRef.current.cam.offsetY + dy,
        };
        markInteracting(true);
        scheduleDraw();
        return;
      }
      if ((tool === 'select' || tool === 'zoom_window') && panStartRef.current) {
        if (dist2D(sp, panStartRef.current.screen) > 6) panStartRef.current.moved = true;
        const wp = screenToWorld(sp, cameraRef.current);
        if (marqueeRef.current) marqueeRef.current = { ...marqueeRef.current, end: wp };
        scheduleDraw();
        return;
      }
      if (tool === 'sketch' && isDrawingSketchRef.current && liveSketchRef.current) {
        const wp = screenToWorld(sp, cameraRef.current);
        const last = liveSketchRef.current[liveSketchRef.current.length - 1];
        if (!last || dist2D(last, wp) * cameraRef.current.zoom > 4) {
          liveSketchRef.current.push(wp);
          scheduleDraw();
        }
        return;
      }
      if (tool !== 'pan' && tool !== 'select' && tool !== 'zoom_window') {
        const g = glideStartRef.current;
        if (g && !g.moved && dist2D(sp, g.screen) >= 8) {
          g.moved = true;
        }
        const isGliding = !!g?.moved;
        const aimPt = getAimScreenPt(sp, g?.pointerType || e.pointerType, isGliding);
        const pts = draftPointsRef.current;
        const anchor = pts.length > 0 ? pts[pts.length - 1] : null;
        const { pt, snapRes } = resolvePoint(aimPt, anchor);
        touchScreenRef.current = aimPt;
        cursorWorldRef.current = pt;
        snapRef.current = snapRes;
        parkedCrosshairRef.current = true;
        scheduleDraw();
      }
    } else if (e.pointerType === 'mouse' && tool !== 'pan' && tool !== 'select' && tool !== 'zoom_window') {
      const pts = draftPointsRef.current;
      const anchor = pts.length > 0 ? pts[pts.length - 1] : null;
      const { pt, snapRes } = resolvePoint(sp, anchor);
      cursorWorldRef.current = pt;
      snapRef.current = snapRes;
      parkedCrosshairRef.current = true;
      scheduleDraw();
    }
  };

  const onPointerUp = (e: React.PointerEvent<HTMLCanvasElement>) => {
    const sp = getLocalPt(e);
    const wasTwoFinger = pinchStartRef.current !== null;
    pointersRef.current.delete(e.pointerId);

    if (pointersRef.current.size < 2) {
      pinchStartRef.current = null;
    }
    if (wasTwoFinger) {
      panStartRef.current = null;
      glideStartRef.current = null;
      touchScreenRef.current = null;
      isInteractingRef.current = false;
      scheduleDraw();
      return;
    }

    const tool = activeToolRef.current;

    if (tool === 'pan' && panStartRef.current) {
      const moved = panStartRef.current.moved;
      panStartRef.current = null;
      isInteractingRef.current = false;
      if (!moved) {
        const now = Date.now();
        const prevTap = lastPanTapRef.current;
        if (prevTap && now - prevTap.time < 320 && dist2D(prevTap.pt, sp) < 28) {
          lastPanTapRef.current = null;
          zoomExtents();
          return;
        }
        lastPanTapRef.current = { time: now, pt: sp };
        const wp = screenToWorld(sp, cameraRef.current);
        const hit = findHitEntity(docRef.current, wp, 14 / Math.max(cameraRef.current.zoom, 1e-6), hideHatchesRef.current);
        if (hit?.blockGroupId) {
          const grp = docRef.current.entities.filter((e) => e.blockGroupId === hit.blockGroupId).map((e) => e.id);
          setSelectedIds(new Set(grp));
        } else {
          setSelectedIds(hit ? new Set([hit.id]) : new Set());
        }
      } else {
        scheduleDraw();
      }
      return;
    }

    if (tool === 'zoom_window') {
      const moved = panStartRef.current?.moved;
      panStartRef.current = null;
      const mbox = marqueeRef.current;
      marqueeRef.current = null;
      if (moved && mbox) {
        const bw = Math.abs(mbox.end.x - mbox.start.x);
        const bh = Math.abs(mbox.end.y - mbox.start.y);
        if (bw > 1e-4 && bh > 1e-4) {
          const w = canvasSizeRef.current.width || 360;
          const h = canvasSizeRef.current.height || 640;
          const newZoom = Math.min(1000, Math.max(1e-5, Math.min((w * 0.9) / bw, (h * 0.9) / bh)));
          const cx = (mbox.start.x + mbox.end.x) / 2;
          const cy = (mbox.start.y + mbox.end.y) / 2;
          cameraRef.current = {
            zoom: newZoom,
            offsetX: w / 2 - cx * newZoom,
            offsetY: h / 2 + cy * newZoom,
          };
          setActiveTool('pan');
        }
      }
      scheduleDraw();
      return;
    }

    if (tool === 'select') {
      const moved = panStartRef.current?.moved;
      panStartRef.current = null;
      const mbox = marqueeRef.current;
      marqueeRef.current = null;
      if (moved && mbox) {
        const minX = Math.min(mbox.start.x, mbox.end.x);
        const maxX = Math.max(mbox.start.x, mbox.end.x);
        const minY = Math.min(mbox.start.y, mbox.end.y);
        const maxY = Math.max(mbox.start.y, mbox.end.y);
        const crossing = mbox.end.x < mbox.start.x;
        const layerMap = buildLayerMap(docRef.current.layers);
        const nextSel = new Set<string>();
        const hitBlockGroups = new Set<string>();
        for (const ent of docRef.current.entities) {
          if ((hideHatchesRef.current && ent.type === 'HATCH') || !isEntityVisibleOnLayers(ent, layerMap)) continue;
          const b = entityBounds(ent);
          const inside = b.minX >= minX && b.maxX <= maxX && b.minY >= minY && b.maxY <= maxY;
          const overlaps = b.maxX >= minX && b.minX <= maxX && b.maxY >= minY && b.minY <= maxY;
          if (crossing ? overlaps : inside) {
            nextSel.add(ent.id);
            if (crossing && ent.blockGroupId) hitBlockGroups.add(ent.blockGroupId);
          }
        }
        if (hitBlockGroups.size > 0) {
          for (const ent of docRef.current.entities) {
            if (ent.blockGroupId && hitBlockGroups.has(ent.blockGroupId)) nextSel.add(ent.id);
          }
        }
        setSelectedIds(nextSel);
      } else {
        const wp = screenToWorld(sp, cameraRef.current);
        const hit = findHitEntity(docRef.current, wp, 14 / Math.max(cameraRef.current.zoom, 1e-6), hideHatchesRef.current);
        if (hit) {
          const targetIds = hit.blockGroupId
            ? docRef.current.entities.filter((e) => e.blockGroupId === hit.blockGroupId).map((e) => e.id)
            : [hit.id];
          setSelectedIds((prev) => {
            const next = new Set(prev);
            const alreadySelected = targetIds.every((id) => next.has(id));
            if (alreadySelected) {
              targetIds.forEach((id) => next.delete(id));
            } else {
              targetIds.forEach((id) => next.add(id));
            }
            return next;
          });
        } else {
          setSelectedIds(new Set());
        }
      }
      scheduleDraw();
      return;
    }

    if (tool === 'sketch' && isDrawingSketchRef.current) {
      isDrawingSketchRef.current = false;
      const pts = liveSketchRef.current;
      liveSketchRef.current = null;
      if (pts && pts.length >= 2) {
        commitEntities((prev) => [
          ...prev,
          { id: createEntityId(), type: 'SKETCH', layer: activeLayer, colorIndex: 1, points: [...pts] },
        ]);
      }
      scheduleDraw();
      return;
    }

    const g = glideStartRef.current;
    glideStartRef.current = null;
    const pts = draftPointsRef.current;
    const anchor = pts.length > 0 ? pts[pts.length - 1] : null;

    // GLIDE-TO-SNAP MODE: If user dragged/glided to aim at a point or line,
    // park the crosshair cleanly on the exact snapped point and show the Confirm button
    // (or let them tap directly on the parked snap marker) — zero finger-lift miss!
    if (g && g.moved) {
      const aimPt = getAimScreenPt(sp, g.pointerType, true);
      const { pt, snapRes } = resolvePoint(aimPt, anchor);
      touchScreenRef.current = null;
      cursorWorldRef.current = pt;
      snapRef.current = snapRes;
      parkedCrosshairRef.current = true;
      const nextParked = { pt, snapType: snapRes?.type };
      parkedTargetRef.current = nextParked;
      setParkedTarget(nextParked);
      scheduleDraw();
      return;
    }

    // QUICK TAP MODE: If tapping near a parked snap marker, confirm that exact snapped point!
    if (parkedTargetRef.current) {
      const parkedSc = worldToScreen(parkedTargetRef.current.pt, cameraRef.current);
      if (dist2D(sp, parkedSc) <= 44) {
        const committedPt = parkedTargetRef.current.pt;
        clearParkedTarget();
        scheduleDraw();
        handlePointAction(committedPt);
        return;
      }
    }

    // Otherwise quick-tap commits immediately with generous magnetic snap!
    const { pt } = resolvePoint(sp, anchor);
    clearParkedTarget();
    scheduleDraw();
    handlePointAction(pt);
  };

  const onWheel = (e: React.WheelEvent<HTMLCanvasElement>) => {
    const rect = e.currentTarget.getBoundingClientRect();
    const sx = e.clientX - rect.left;
    const sy = e.clientY - rect.top;
    const cam = cameraRef.current;
    const factor = e.deltaY < 0 ? 1.15 : 1 / 1.15;
    const newZoom = Math.max(1e-5, Math.min(1000, cam.zoom * factor));
    const wx = (sx - cam.offsetX) / cam.zoom;
    const wy = (cam.offsetY - sy) / cam.zoom;
    cameraRef.current = {
      zoom: newZoom,
      offsetX: sx - wx * newZoom,
      offsetY: sy + wy * newZoom,
    };
    markInteracting();
    scheduleDraw();
  };

  // Export actions
  const handleSaveDxf = (share = false, approved = false) => {
    const warnings: string[] = [];
    if (doc.entities.some(e => e.type === 'HATCH' && !canWriteDxfHatch(e))) warnings.push('Hatch thiếu mẫu hoặc đường bao hợp lệ sẽ không có trong DXF.');
    if (doc.entities.some(e => e.type === 'WIPEOUT')) warnings.push('Bản DXF xuất ra không giữ WIPEOUT.');
    if (doc.entities.some(e => e.clipRegions?.length)) warnings.push('Đường cắt XCLIP không được lưu trong bản DXF giản lược.');
    if (doc.sourceFormat === 'dwg' || (doc.layouts?.length ?? 0) > 1) warnings.push('Chỉ xuất hình 2D ở bố cục đang xem; không giữ đầy đủ cấu trúc bản gốc.');
    if (doc.entities.some(e => e.type === 'SPLINE' || e.type === 'TEXT' && /[\r\n]/.test(e.text))) warnings.push('Spline có thể thành đường gấp khúc; chữ nhiều dòng bị gộp.');
    if (!approved && warnings.length) {
      setShowExportMenu(false);
      setExportRisk({ format: 'DXF', share, warnings });
      return;
    }
    const dxfContent = exportDocumentToDxf(doc);
    const bytes = new TextEncoder().encode(dxfContent);
    const outName = doc.name.replace(/\.(dwg|dxf)$/i, '') + '_export.dxf';
    if (share) shareFileNative(outName, bytes, 'application/dxf');
    else saveOrDownloadFile(outName, bytes, 'application/dxf');

    setShowExportMenu(false);
  };

  const handleExportPng = () => {
    const canvas = canvasRef.current;
    if (!canvas) return;
    canvas.toBlob((blob) => {
      if (!blob) return;
      blob.arrayBuffer().then((ab) => {
        const outName = doc.name.replace(/\.(dwg|dxf)$/i, '') + '.png';
        saveOrDownloadFile(outName, new Uint8Array(ab), 'image/png');

      });
    }, 'image/png');
    setShowExportMenu(false);
  };

  const handleExportSvg = async (approved = false) => {
    setShowExportMenu(false);
    const { exportDocumentToSvg } = await import('../cad2d/svgExporter');
    const svg = exportDocumentToSvg(doc, lightTheme);
    if (!approved && /data-(?:hatch|clip)-preview=/.test(svg)) {
      setExportRisk({ format: 'SVG', share: false,
        warnings: ['Một số hatch quá dày, thiếu mẫu hoặc đường bao, hoặc có clip không hợp lệ. Bản SVG sẽ hiển thị giản lược.'] });
      return;
    }
    const bytes = new TextEncoder().encode(svg);
    const outName = doc.name.replace(/\.(dwg|dxf)$/i, '') + '.svg';
    saveOrDownloadFile(outName, bytes, 'image/svg+xml');

  };

  const handleIsolateLayer = (layerName: string) => {
    setDoc((prev) => ({
      ...prev,
      layers: prev.layers.map((l) => ({ ...l, visible: l.name === layerName })),
    }));
    setSelectedIds(new Set());
    notifyUser(`Đã cô lập Layer "${layerName}"`);
  };

  const handleHideLayer = (layerName: string) => {
    setDoc((prev) => ({
      ...prev,
      layers: prev.layers.map((l) => (l.name === layerName ? { ...l, visible: false } : l)),
    }));
    setSelectedIds(new Set());
    notifyUser(`Đã ẩn Layer "${layerName}"`);
  };

  const handleShowAllLayers = () => {
    setDoc((prev) => ({
      ...prev,
      layers: prev.layers.map((l) => ({ ...l, visible: true })),
    }));
    notifyUser('Đã hiện lại tất cả Layer');
  };

  const hiddenLayerCount = useMemo(
    () => doc.layers.filter((l) => !l.visible).length,
    [doc.layers]
  );

  const selectedEntities = useMemo(
    () => doc.entities.filter((e) => selectedIds.has(e.id)),
    [doc.entities, selectedIds]
  );

  const handleDeleteSelected = () => {
    if (selectedIds.size === 0) return;
    const lockedSet = new Set(doc.layers.filter((l) => l.locked).map((l) => l.name));
    commitEntities((prev) => prev.filter((e) => !selectedIds.has(e.id) || lockedSet.has(e.layer)));
    setSelectedIds(new Set());
  };

  const handleJumpToText = (ent: TextEntity) => {
    const w = canvasSizeRef.current.width || 360;
    const h = canvasSizeRef.current.height || 640;
    const targetZoom = Math.max(cameraRef.current.zoom, 28 / Math.max(ent.height, 1));
    cameraRef.current = {
      zoom: targetZoom,
      offsetX: w / 2 - ent.x * targetZoom,
      offsetY: h / 2 + ent.y * targetZoom,
    };
    setHighlightEntityId(ent.id);
    scheduleDraw();
    setTimeout(() => setHighlightEntityId(null), 3000);
  };

  const toolHint = useMemo(() => {
    if (statusBanner) return statusBanner;
    switch (activeTool) {
      case 'zoom_window':
        return 'Kéo khoanh một khung chữ nhật để phóng to chính xác vào vùng đó';
      case 'line':
        return draftPoints.length === 0
          ? 'Rà tay bắt điểm đầu hoặc chạm trực tiếp'
          : 'Rà tay bắt điểm tiếp theo hoặc nhập độ dài bên dưới';
      case 'polyline':
        return `Đa tuyến (${draftPoints.length} điểm) — rà/chạm nối tiếp, nhấn Xong để kết thúc`;
      case 'rect':
        return draftPoints.length === 0
          ? 'Rà tay bắt góc thứ 1 hình chữ nhật'
          : 'Rà tay bắt góc đối diện (hoặc nhập @rộng,cao)';
      case 'circle':
        return draftPoints.length === 0
          ? 'Rà tay bắt tâm đường tròn'
          : 'Rà tay bắt điểm trên viền hoặc nhập bán kính R';
      case 'arc':
        return `Cung tròn 3 điểm (${draftPoints.length}/3) — rà hoặc chạm`;
      case 'ellipse':
        return draftPoints.length === 0 ? 'Rà/chạm tâm hình Elip' : 'Rà/chạm để xác định bán trục X, Y';
      case 'text':
        return 'Rà hoặc chạm vị trí muốn đặt chữ ghi chú';
      case 'revcloud':
        return `Mây RevCloud (${draftPoints.length} điểm) — nhấn Xong hoặc Khép kín`;
      case 'sketch':
        return 'Giữ và kéo ngón tay để vẽ tay đánh dấu';
      case 'dim_aligned':
      case 'dim_linear':
        return draftPoints.length === 0
          ? 'Dim: Rà tay bắt điểm đo 1 (hoặc chạm trực tiếp)'
          : draftPoints.length === 1
            ? 'Dim: Rà tay bắt điểm đo 2 (hoặc chạm trực tiếp)'
            : 'Dim: Rà hoặc chạm vị trí đặt đường kích thước';
      case 'dim_radius':
        return 'Chạm vào Đường tròn hoặc Cung tròn để ghi Dim Bán kính (R)';
      case 'dim_diameter':
        return 'Chạm vào Đường tròn để ghi Dim Đường kính (Ø)';
      case 'dim_angle':
        return draftPoints.length === 0
          ? 'Dim Góc: Rà/chạm đỉnh góc'
          : draftPoints.length === 1
            ? 'Dim Góc: Rà/chạm cạnh thứ 1'
            : 'Dim Góc: Rà/chạm cạnh thứ 2';
      case 'measure_dist':
        if (measurePoints.length >= 2) {
          const [a, b] = measurePoints;
          const d = dist2D(a, b);
          const dx = Math.abs(b.x - a.x);
          const dy = Math.abs(b.y - a.y);
          const ang = (Math.atan2(b.y - a.y, b.x - a.x) * 180) / Math.PI;
          return `D = ${formatDimValue(d, doc.dimSettings)} · ΔX = ${formatDimValue(dx, doc.dimSettings)} · ΔY = ${formatDimValue(dy, doc.dimSettings)} · ∠${ang.toFixed(1)}°`;
        }
        return measurePoints.length === 0 ? 'Đo khoảng cách: Rà/chạm điểm 1' : 'Đo khoảng cách: Rà/chạm điểm 2';
      case 'measure_area':
        if (measurePoints.length >= 3) {
          const { area, perimeter } = polygonAreaAndPerimeter(measurePoints);
          const sc = doc.dimSettings.scaleFactor;
          const sTxt =
            doc.dimSettings.unit === 'mm'
              ? `${((area * sc * sc) / 1_000_000).toFixed(2)} m²`
              : `${(area * sc * sc).toFixed(2)} ${doc.dimSettings.unit}²`;
          return `Diện tích: ${sTxt} · Chu vi: ${formatDimValue(perimeter, doc.dimSettings)}`;
        }
        return `Đo diện tích: Rà/chạm các đỉnh đa giác (${measurePoints.length} điểm)`;
      case 'measure_coord':
        if (measurePoints.length >= 1) {
          const p = measurePoints[0];
          return `Tọa độ: X = ${p.x.toFixed(2)}, Y = ${p.y.toFixed(2)}`;
        }
        return 'Rà hoặc chạm điểm bất kỳ để xem tọa độ (X, Y)';
      case 'offset':
        return offsetTargetId ? 'Chạm về phía muốn tạo nét song song' : 'Chạm đối tượng cần Offset (song song)';
      case 'trim':
        return 'Chạm phần đoạn thẳng cần cắt bỏ (giữa các giao điểm)';
      case 'move':
      case 'copy':
      case 'rotate':
      case 'scale':
      case 'mirror':
        return selectedIds.size === 0
          ? 'Chạm chọn đối tượng trước'
          : draftPoints.length === 0
            ? 'Rà/chạm điểm gốc (Base point)'
            : 'Rà/chạm điểm đích để hoàn tất';
      default:
        return null;
    }
  }, [activeTool, doc.dimSettings, draftPoints, measurePoints, offsetTargetId, selectedIds.size, statusBanner]);

  const showPrecisionBar = ['line', 'polyline', 'rect', 'circle', 'move', 'copy'].includes(activeTool);
  const layouts = doc.layouts || [];

  return (
    <div className="relative flex flex-col h-full w-full bg-[#0f141b] text-slate-100 safe-top safe-bottom overflow-hidden">
      {/* Top Toolbar (opaque dark background — avoids expensive Android WebView backdrop-blur readback) */}
      <header className="z-30 flex items-center gap-1.5 px-2 py-1.5 bg-[#141b24] border-b border-slate-800">
        <button onClick={onBack} className="p-2 rounded-lg bg-slate-800/90 active:bg-slate-700" title={t.back}>
          <ArrowLeft className="w-4 h-4" />
        </button>
        <div className="flex-1 min-w-0 px-1">
          <div className="flex items-center gap-1.5">
            <span className="px-1.5 py-0.5 rounded bg-sky-500/20 text-sky-300 text-[9px] font-bold uppercase shrink-0">
              {doc.sourceFormat}
            </span>
            <span className="text-xs font-semibold truncate">{doc.name}</span>
          </div>
          <div className="text-[10px] text-slate-400 truncate">
            {doc.entities.length} {t.entitiesCount} · Layer: <span className="text-sky-300">{activeLayer}</span>
          </div>
        </div>
        <button
          onClick={handleUndo}
          disabled={undoStack.length === 0}
          className="p-2 rounded-lg bg-slate-800/80 disabled:opacity-35 active:bg-slate-700"
          title={t.undo}
        >
          <Undo2 className="w-4 h-4" />
        </button>
        <button
          onClick={handleRedo}
          disabled={redoStack.length === 0}
          className="p-2 rounded-lg bg-slate-800/80 disabled:opacity-35 active:bg-slate-700"
          title={t.redo}
        >
          <Redo2 className="w-4 h-4" />
        </button>
        <button
          onClick={() => setShowLayers(true)}
          className="p-2 rounded-lg bg-slate-800/80 text-sky-300 active:bg-slate-700"
          title={t.layers}
        >
          <Layers className="w-4 h-4" />
        </button>
        <button
          onClick={() => setShowExportMenu((v) => !v)}
          className="p-2 rounded-lg bg-sky-600 text-white active:bg-sky-500"
          title={t.save}
        >
          <Save className="w-4 h-4" />
        </button>
      </header>
      {!!doc.unsupportedOleFrames && (
        <div role="status" data-testid="cad-unshown-ole" className="shrink-0 border-b border-amber-900/60 bg-amber-950/40 px-3 py-1.5 text-[11px] text-amber-200">
          {lang === 'vi'
            ? 'Có đối tượng OLE chưa hiển thị. Hãy giữ file gốc nếu cần nội dung nhúng.'
            : 'OLE objects are not displayed. Keep the original if you need embedded content.'}
        </div>
      )}


      {/* Multi-Layout Strip (Model / Layout1 / KT-01 / ...) — exact DWG FastView layout switcher */}
      {layouts.length > 1 && (
        <div className="z-20 flex items-center gap-1.5 px-2 py-1 bg-[#10161f] border-b border-slate-800/90 overflow-x-auto no-scrollbar">
          <LayoutGrid className="w-3.5 h-3.5 text-slate-400 shrink-0 ml-0.5" />
          {layouts.map((lo) => {
            const isAct = lo.name === (doc.activeLayoutName || 'Model');
            return (
              <button
                key={lo.name}
                onClick={() => handleSwitchLayout(lo.name)}
                className={`px-2.5 py-1 rounded-lg text-[11px] font-semibold shrink-0 border transition-colors ${
                  isAct
                    ? 'bg-sky-600 border-sky-400 text-white'
                    : 'bg-slate-800/80 border-slate-700/70 text-slate-300 active:bg-slate-700'
                }`}
              >
                {lo.name}
                {!lo.isModel && lo.viewports.length > 0 ? ` (${lo.viewports.length} VP)` : ''}
              </button>
            );
          })}
        </div>
      )}

      {exportRisk && (
        <div role="alertdialog" aria-labelledby="cad-export-warning" aria-modal="true" className="absolute inset-0 z-[80] flex items-center justify-center bg-black/60 p-4">
          <div className="w-full max-w-sm rounded-xl bg-[#161f2c] p-4 text-sm text-slate-100">
            <h2 id="cad-export-warning" className="font-semibold">Bản xuất {exportRisk.format} sẽ khác file gốc</h2>
            <ul className="mt-2 list-disc space-y-1 pl-4 text-xs text-slate-300">
              {exportRisk.warnings.map(warning => <li key={warning}>{warning}</li>)}
            </ul>
            <p className="mt-2 text-xs text-slate-300">Nếu cần đúng hình đang nhìn thấy, hãy chụp ảnh PNG.</p>
            <div className="mt-4 flex justify-end gap-2">
              <button autoFocus onClick={() => setExportRisk(null)} className="rounded-lg bg-slate-700 px-3 py-2 text-xs">Hủy</button>
              <button className="rounded-lg bg-sky-700 px-3 py-2 text-xs" onClick={() => {
                const current = exportRisk;
                setExportRisk(null);
                if (current.format === 'DXF') handleSaveDxf(current.share, true);
                else void handleExportSvg(true);
              }}>Xuất bản giản lược</button>
            </div>
          </div>
        </div>
      )}

      {/* Export dropdown */}
      {showExportMenu && (
        <div className="absolute top-12 right-2 z-50 w-52 rounded-xl bg-[#161f2c] border border-slate-700 shadow-2xl overflow-hidden text-xs">
          <button
            onClick={() => handleSaveDxf(false)}
            className="w-full px-3.5 py-2.5 flex items-center gap-2.5 hover:bg-slate-800 active:bg-sky-600/20"
          >
            <Download className="w-4 h-4 text-sky-400" /> {t.save} (.dxf)
          </button>
          <button
            onClick={() => void handleExportSvg()}
            className="w-full px-3.5 py-2.5 flex items-center gap-2.5 hover:bg-slate-800 active:bg-sky-600/20 border-t border-slate-800"
          >
            <FileCode2 className="w-4 h-4 text-violet-400" /> Xuất Vector (.svg)
          </button>
          <button
            onClick={handleExportPng}
            className="w-full px-3.5 py-2.5 flex items-center gap-2.5 hover:bg-slate-800 active:bg-sky-600/20 border-t border-slate-800"
          >
            <ImageIcon className="w-4 h-4 text-emerald-400" /> Chụp khung đang xem (.png)
          </button>
          <button
            onClick={() => handleSaveDxf(true)}
            className="w-full px-3.5 py-2.5 flex items-center gap-2.5 hover:bg-slate-800 active:bg-sky-600/20 border-t border-slate-800"
          >
            <Share2 className="w-4 h-4 text-amber-400" /> {t.share} (.dxf)
          </button>
        </div>
      )}

      {/* Main CAD Canvas Viewport */}
      <div className="relative flex-1 overflow-hidden">
        <canvas
          ref={canvasRef}
          className="w-full h-full block touch-none"
          onPointerDown={onPointerDown}
          onPointerMove={onPointerMove}
          onPointerUp={onPointerUp}
          onPointerCancel={onPointerUp}
          onWheel={onWheel}
        />

        {/* Independent viewer toggles; restoring Hatch does not alter layer visibility. */}
        {!toolHint && (
          <div className="absolute top-2.5 left-2.5 right-14 z-20 flex items-center flex-wrap gap-1.5 pointer-events-none">
            <button
              type="button"
              onClick={() => {
                setHideHatches(v => !v);
                setSelectedIds(new Set());
                snapRef.current = null;
                scheduleDraw();
              }}
              aria-pressed={!hideHatches}
              title={lang === 'vi' ? 'Chỉ thay đổi hiển thị Hatch, không thay đổi bản vẽ' : 'Only changes hatch visibility, not drawing data'}
              className={`pointer-events-auto inline-flex items-center gap-1.5 px-3 py-1.5 rounded-xl border text-[11px] font-medium shadow-md ${hideHatches ? 'bg-amber-500/95 border-amber-400 text-slate-950' : 'bg-[#141b24]/92 border-slate-700/80 text-slate-200'}`}
            >
              {hideHatches ? <EyeOff className="w-3.5 h-3.5" /> : <Eye className="w-3.5 h-3.5" />}
              {hideHatches ? (lang === 'vi' ? 'Hiện Hatch' : 'Show Hatch') : (lang === 'vi' ? 'Ẩn Hatch' : 'Hide Hatch')}
            </button>
            {hiddenLayerCount > 0 && (
              <button
                type="button"
                onClick={handleShowAllLayers}
                className="pointer-events-auto inline-flex items-center gap-1.5 px-3 py-1.5 rounded-xl bg-amber-500/95 active:bg-amber-400 text-slate-950 font-bold text-[11px] shadow-lg"
              >
                <Eye className="w-3.5 h-3.5" /> Hiện lại {hiddenLayerCount} Layer đã ẩn
              </button>
            )}
          </div>
        )}

        {/* Top Floating Status / Guidance Pill */}
        {toolHint && (
          <div className="absolute top-2.5 left-2.5 right-14 z-20 flex items-center justify-between gap-2 px-3 py-1.5 rounded-xl bg-[#141b24]/95 border border-sky-500/35 text-[11px] text-slate-100 shadow-lg">
            <span className="truncate font-medium">{toolHint}</span>
            <div className="flex items-center gap-1 shrink-0">
              {(activeTool === 'polyline' || activeTool === 'revcloud') && draftPoints.length >= 2 && (
                <>
                  <button
                    onClick={() => finishPolyline(false)}
                    className="px-2 py-0.5 rounded bg-sky-600 text-white font-semibold"
                  >
                    {t.finish}
                  </button>
                  {draftPoints.length >= 3 && (
                    <button
                      onClick={() => finishPolyline(true)}
                      className="px-2 py-0.5 rounded bg-emerald-600 text-white font-semibold"
                    >
                      {t.closePoly}
                    </button>
                  )}
                </>
              )}
              {(draftPoints.length > 0 || measurePoints.length > 0 || parkedTarget) && (
                <button
                  onClick={() => {
                    setDraftPoints([]);
                    setMeasurePoints([]);
                    setOffsetTargetId(null);
                    clearParkedTarget();
                    scheduleDraw();
                  }}
                  className="p-1 rounded bg-slate-800 text-slate-300"
                >
                  <X className="w-3.5 h-3.5" />
                </button>
              )}
            </div>
          </div>
        )}

        {/* Right Floating Quick CAD Toggles */}
        <div className="absolute top-2.5 right-2 z-20 flex flex-col gap-1.5">
          <button
            onClick={() => zoomExtents()}
            className="w-9 h-9 rounded-xl bg-[#141b24]/92 border border-slate-700/80 flex items-center justify-center text-slate-200 active:bg-sky-600 shadow-md"
            title={t.zoomFit}
          >
            <Maximize2 className="w-4 h-4" />
          </button>
          <button
            onClick={() => setOsnap((v) => !v)}
            className={`w-9 h-9 rounded-xl border flex items-center justify-center shadow-md ${
              osnap
                ? 'bg-emerald-600/95 border-emerald-400 text-white'
                : 'bg-[#141b24]/92 border-slate-700/80 text-slate-400'
            }`}
            title={t.osnap}
          >
            <Magnet className="w-4 h-4" />
          </button>
          <button
            onClick={() => setOrtho((v) => !v)}
            className={`w-9 h-9 rounded-xl border flex items-center justify-center text-[10px] font-bold shadow-md ${
              ortho
                ? 'bg-sky-600/95 border-sky-400 text-white'
                : 'bg-[#141b24]/92 border-slate-700/80 text-slate-400'
            }`}
            title={t.ortho}
          >
            90°
          </button>
          <button
            onClick={() => setShowLoupe((v) => !v)}
            className={`w-9 h-9 rounded-xl border flex items-center justify-center shadow-md ${
              showLoupe
                ? 'bg-sky-600/95 border-sky-400 text-white'
                : 'bg-[#141b24]/92 border-slate-700/80 text-slate-400'
            }`}
            title={t.loupe}
          >
            <Crosshair className="w-4 h-4" />
          </button>
          <button
            onClick={() => setShowGrid((v) => !v)}
            className={`w-9 h-9 rounded-xl border flex items-center justify-center shadow-md ${
              showGrid
                ? 'bg-slate-700/95 border-slate-500 text-sky-300'
                : 'bg-[#141b24]/92 border-slate-700/80 text-slate-500'
            }`}
            title={t.grid}
          >
            <Grid className="w-4 h-4" />
          </button>
          <button
            onClick={() => setLightTheme((v) => !v)}
            className="w-9 h-9 rounded-xl bg-[#141b24]/92 border border-slate-700/80 flex items-center justify-center text-slate-200 shadow-md"
            title={t.themeToggle}
          >
            {lightTheme ? <Moon className="w-4 h-4" /> : <Sun className="w-4 h-4" />}
          </button>
          <button
            onClick={() => setShowFindText(true)}
            className="w-9 h-9 rounded-xl bg-[#141b24]/92 border border-slate-700/80 flex items-center justify-center text-slate-200 shadow-md"
            title={t.findText}
          >
            <Search className="w-4 h-4" />
          </button>
        </div>

        {/* Glide-to-Snap Floating Confirm Pill (appears after gliding finger to lock onto a point or line) */}
        {parkedTarget && (
          <div
            className={`absolute left-2.5 right-2.5 z-30 flex items-center justify-center gap-2 pointer-events-none ${
              showPrecisionBar || activeTool === 'offset' ? 'bottom-14' : 'bottom-3'
            }`}
          >
            <button
              type="button"
              onClick={confirmParkedTarget}
              className="pointer-events-auto flex items-center gap-2 px-4 py-2.5 rounded-2xl bg-emerald-500 active:bg-emerald-400 text-slate-950 font-bold text-xs shadow-2xl shadow-emerald-950/60 border border-emerald-300"
            >
              <Check className="w-4 h-4 stroke-[2.8]" />
              <span>
                Kích chọn điểm
                {parkedTarget.snapType && snapLabelMap[parkedTarget.snapType as keyof typeof snapLabelMap]
                  ? ` — ${snapLabelMap[parkedTarget.snapType as keyof typeof snapLabelMap]}`
                  : ''}
              </span>
            </button>
            <button
              type="button"
              onClick={() => {
                clearParkedTarget();
                scheduleDraw();
              }}
              className="pointer-events-auto p-2.5 rounded-2xl bg-[#141b24]/95 active:bg-slate-700 text-slate-300 border border-slate-700 shadow-xl"
              title={t.cancel}
            >
              <X className="w-4 h-4" />
            </button>
          </div>
        )}

        {/* Offset Distance Floating Input */}
        {activeTool === 'offset' && (
          <div className="absolute bottom-2.5 left-2.5 right-2.5 z-20 max-w-xs mx-auto flex items-center gap-2 px-3 py-2 rounded-xl bg-[#141b24]/95 border border-sky-500/40 text-xs shadow-xl">
            <span className="text-slate-400 shrink-0">Khoảng cách Offset:</span>
            <input
              type="number"
              value={offsetDistance}
              onChange={(e) => setOffsetDistance(e.target.value)}
              className="w-24 bg-slate-900 border border-slate-700 rounded-lg px-2 py-1 font-mono text-slate-100 outline-none focus:border-sky-500"
            />
            <span className="text-slate-400">{doc.dimSettings.unit}</span>
          </div>
        )}

        {/* Precision Coordinate / Length Input Bar */}
        {showPrecisionBar && (
          <form
            onSubmit={handlePrecisionSubmit}
            className="absolute bottom-2.5 left-2.5 right-2.5 z-20 max-w-md mx-auto flex items-center gap-1.5 px-2.5 py-1.5 rounded-xl bg-[#141b24]/95 border border-slate-700/90 shadow-xl"
          >
            <input
              value={precisionText}
              onChange={(e) => setPrecisionText(e.target.value)}
              placeholder="Nhập kích thước (VD: 2500, @1000,500, @2000<45)"
              className="flex-1 bg-transparent text-xs font-mono text-slate-100 outline-none placeholder:text-slate-500"
            />
            <button
              type="submit"
              className="px-2.5 py-1 rounded-lg bg-sky-600 text-white text-xs font-semibold flex items-center gap-1"
            >
              <Check className="w-3.5 h-3.5" /> OK
            </button>
          </form>
        )}
      </div>

      {/* Selected Entity Properties Sheet */}
      {selectedEntities.length > 0 && (activeTool === 'pan' || activeTool === 'select') && (
        <PropertiesSheet
          entities={selectedEntities}
          layers={doc.layers}
          dimSettings={doc.dimSettings}
          lang={lang}
          onUpdateEntities={(patch) => {
            commitEntities((prev) => prev.map((e) => (selectedIds.has(e.id) ? ({ ...e, ...patch } as CadEntity) : e)));
          }}
          onUpdateTextValue={(val) => {
            if (selectedEntities.length !== 1) return;
            const id = selectedEntities[0].id;
            commitEntities((prev) =>
              prev.map((e) => {
                if (e.id !== id) return e;
                if (e.type === 'TEXT') return { ...e, text: val, rawText: undefined };
                if (e.type === 'DIMENSION') return { ...e, overrideText: val || undefined, rawOverrideText: undefined };
                return e;
              })
            );
          }}
          onIsolateLayer={handleIsolateLayer}
          onHideLayer={handleHideLayer}
          onDelete={handleDeleteSelected}
          onClose={() => setSelectedIds(new Set())}
        />
      )}

      {/* Bottom Tool Strip */}
      <div className="z-30 bg-[#141b24] border-t border-slate-800">
        <div className="flex items-center gap-1.5 px-2 py-1.5 overflow-x-auto no-scrollbar border-b border-slate-800/80">
          {activeTab === 'view' && (
            <>
              <ToolChip active={activeTool === 'pan'} icon={<Hand className="w-4 h-4" />} label={t.toolPan} onClick={() => switchTool('pan')} />
              <ToolChip active={activeTool === 'select'} icon={<MousePointer2 className="w-4 h-4" />} label={t.toolSelect} onClick={() => switchTool('select')} />
              <ToolChip active={activeTool === 'zoom_window'} icon={<ZoomIn className="w-4 h-4 text-amber-400" />} label="Zoom vùng" onClick={() => switchTool('zoom_window')} />
              <ToolChip active={false} icon={<Maximize2 className="w-4 h-4" />} label={t.zoomFit} onClick={() => zoomExtents()} />
              <ToolChip active={false} icon={<Layers className="w-4 h-4" />} label={t.layers} onClick={() => setShowLayers(true)} />
              <ToolChip active={false} icon={<Search className="w-4 h-4" />} label={t.findText} onClick={() => setShowFindText(true)} />
              <ToolChip active={false} icon={<Settings className="w-4 h-4 text-emerald-400" />} label="Font VN / Dim" onClick={() => setShowDimSettings(true)} />
            </>
          )}

          {activeTab === 'draw' && (
            <>
              <ToolChip active={activeTool === 'line'} icon={<Minus className="w-4 h-4 -rotate-45" />} label={t.toolLine} onClick={() => switchTool('line')} />
              <ToolChip active={activeTool === 'polyline'} icon={<Spline className="w-4 h-4" />} label={t.toolPolyline} onClick={() => switchTool('polyline')} />
              <ToolChip active={activeTool === 'rect'} icon={<Square className="w-4 h-4" />} label={t.toolRect} onClick={() => switchTool('rect')} />
              <ToolChip active={activeTool === 'circle'} icon={<Circle className="w-4 h-4" />} label={t.toolCircle} onClick={() => switchTool('circle')} />
              <ToolChip active={activeTool === 'arc'} icon={<PenTool className="w-4 h-4" />} label={t.toolArc} onClick={() => switchTool('arc')} />
              <ToolChip active={activeTool === 'ellipse'} icon={<Circle className="w-4 h-4 scale-x-125" />} label={t.toolEllipse} onClick={() => switchTool('ellipse')} />
              <ToolChip active={activeTool === 'text'} icon={<Type className="w-4 h-4" />} label={t.toolText} onClick={() => switchTool('text')} />
              <ToolChip active={activeTool === 'revcloud'} icon={<Cloud className="w-4 h-4" />} label={t.toolRevcloud} onClick={() => switchTool('revcloud')} />
              <ToolChip active={activeTool === 'sketch'} icon={<Pencil className="w-4 h-4" />} label={t.toolSketch} onClick={() => switchTool('sketch')} />
            </>
          )}

          {activeTab === 'dim' && (
            <>
              <ToolChip active={activeTool === 'dim_aligned'} icon={<Ruler className="w-4 h-4" />} label={t.toolDimAligned} onClick={() => switchTool('dim_aligned')} />
              <ToolChip active={activeTool === 'dim_linear'} icon={<SlidersHorizontal className="w-4 h-4" />} label={t.toolDimLinear} onClick={() => switchTool('dim_linear')} />
              <ToolChip active={activeTool === 'dim_radius'} icon={<Circle className="w-4 h-4" />} label={t.toolDimRadius} onClick={() => switchTool('dim_radius')} />
              <ToolChip active={activeTool === 'dim_diameter'} icon={<Circle className="w-4 h-4" />} label={t.toolDimDiameter} onClick={() => switchTool('dim_diameter')} />
              <ToolChip active={activeTool === 'dim_angle'} icon={<RotateCw className="w-4 h-4" />} label={t.toolDimAngle} onClick={() => switchTool('dim_angle')} />
              <ToolChip active={activeTool === 'measure_dist'} icon={<Ruler className="w-4 h-4 text-emerald-400" />} label={t.toolMeasureDist} onClick={() => switchTool('measure_dist')} />
              <ToolChip active={activeTool === 'measure_area'} icon={<Square className="w-4 h-4 text-emerald-400" />} label={t.toolMeasureArea} onClick={() => switchTool('measure_area')} />
              <ToolChip active={activeTool === 'measure_coord'} icon={<Crosshair className="w-4 h-4 text-emerald-400" />} label={t.toolMeasureCoord} onClick={() => switchTool('measure_coord')} />
              <ToolChip active={false} icon={<Settings className="w-4 h-4 text-amber-400" />} label="Đơn vị/Font" onClick={() => setShowDimSettings(true)} />
            </>
          )}

          {activeTab === 'modify' && (
            <>
              <ToolChip active={activeTool === 'select'} icon={<MousePointer2 className="w-4 h-4" />} label={t.toolSelect} onClick={() => switchTool('select')} />
              <ToolChip active={activeTool === 'move'} icon={<Move className="w-4 h-4" />} label={t.toolMove} onClick={() => switchTool('move')} />
              <ToolChip active={activeTool === 'copy'} icon={<Copy className="w-4 h-4" />} label={t.toolCopy} onClick={() => switchTool('copy')} />
              <ToolChip active={activeTool === 'rotate'} icon={<RotateCw className="w-4 h-4" />} label={t.toolRotate} onClick={() => switchTool('rotate')} />
              <ToolChip active={activeTool === 'scale'} icon={<Scaling className="w-4 h-4" />} label={t.toolScale} onClick={() => switchTool('scale')} />
              <ToolChip active={activeTool === 'mirror'} icon={<FlipHorizontal2 className="w-4 h-4" />} label={t.toolMirror} onClick={() => switchTool('mirror')} />
              <ToolChip active={activeTool === 'offset'} icon={<Layers className="w-4 h-4" />} label={t.toolOffset} onClick={() => switchTool('offset')} />
              <ToolChip active={activeTool === 'trim'} icon={<Scissors className="w-4 h-4" />} label={t.toolTrim} onClick={() => switchTool('trim')} />
              <ToolChip
                active={false}
                icon={<Trash2 className="w-4 h-4 text-rose-400" />}
                label={t.toolDelete}
                onClick={handleDeleteSelected}
              />
            </>
          )}
        </div>

        {/* Bottom 4-Tab Bar */}
        <nav className="grid grid-cols-4 px-1 py-1">
          {(
            [
              ['view', t.tabView, <Hand key="v" className="w-4 h-4" />],
              ['draw', t.tabDraw, <PenTool key="d" className="w-4 h-4" />],
              ['dim', t.tabDim, <Ruler key="m" className="w-4 h-4" />],
              ['modify', t.tabModify, <Scissors key="x" className="w-4 h-4" />],
            ] as [BottomTab, string, React.ReactNode][]
          ).map(([id, label, icon]) => {
            const isAct = activeTab === id;
            return (
              <button
                key={id}
                onClick={() => {
                  setActiveTab(id);
                  if (id === 'view') switchTool('pan');
                  else if (id === 'draw') switchTool('line');
                  else if (id === 'dim') switchTool('dim_aligned');
                  else if (id === 'modify') switchTool('select');
                }}
                className={`flex flex-col items-center gap-0.5 py-1.5 rounded-xl text-[11px] font-semibold transition-colors ${
                  isAct ? 'text-sky-400 bg-sky-500/10' : 'text-slate-400'
                }`}
              >
                {icon}
                <span>{label}</span>
              </button>
            );
          })}
        </nav>
      </div>

      {/* Text Creation Dialog */}
      {pendingTextPos && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/65 p-4">
          <div className="w-full max-w-sm rounded-2xl bg-[#141b24] border border-slate-700 p-4 space-y-3 shadow-2xl">
            <h3 className="text-sm font-semibold">{t.enterText}</h3>
            <input
              autoFocus
              value={textDraftValue}
              onChange={(e) => setTextDraftValue(e.target.value)}
              placeholder="VD: PHÒNG NGỦ 2, CỘT C1..."
              className="w-full bg-slate-900 border border-slate-700 rounded-lg px-3 py-2 text-sm text-slate-100 outline-none focus:border-sky-500"
            />
            <div className="flex items-center gap-2 text-xs">
              <span className="text-slate-400">{t.textHeight}:</span>
              <input
                type="number"
                value={textDraftHeight}
                onChange={(e) => setTextDraftHeight(e.target.value)}
                className="w-24 bg-slate-900 border border-slate-700 rounded-lg px-2.5 py-1.5 font-mono text-slate-100"
              />
            </div>
            <div className="flex justify-end gap-2 pt-1">
              <button
                onClick={() => setPendingTextPos(null)}
                className="px-3.5 py-2 rounded-lg bg-slate-800 text-xs font-semibold"
              >
                {t.cancel}
              </button>
              <button
                onClick={handlePlaceText}
                className="px-4 py-2 rounded-lg bg-sky-600 text-white text-xs font-semibold"
              >
                {t.apply}
              </button>
            </div>
          </div>
        </div>
      )}

      {/* Modals */}
      {showLayers && (
        <LayerModal
          layers={doc.layers}
          activeLayer={activeLayer}
          activeLayoutName={doc.activeLayoutName}
          isPaperLayout={Boolean(doc.layouts?.find((l) => l.name === doc.activeLayoutName && !l.isModel))}
          vpFrozenLayers={
            new Set(
              (doc.layouts?.find((l) => l.name === doc.activeLayoutName)?.viewports || []).flatMap(
                (v) => v.frozenLayers || []
              )
            )
          }
          lang={lang}
          onSelectActive={setActiveLayer}
          onUpdateLayers={(layers: CadLayer[]) => setDoc((d) => ({ ...d, layers }))}
          onToggleVpFreeze={(layerName: string) =>
            setDoc((d) => ({
              ...d,
              layouts: d.layouts?.map((lo) => {
                if (lo.name !== d.activeLayoutName) return lo;
                return {
                  ...lo,
                  viewports: lo.viewports.map((vp) => {
                    const cur = new Set(vp.frozenLayers || []);
                    if (cur.has(layerName)) cur.delete(layerName);
                    else cur.add(layerName);
                    return { ...vp, frozenLayers: Array.from(cur) };
                  }),
                };
              }),
            }))
          }
          onUnfreezeAllVp={() =>
            setDoc((d) => ({
              ...d,
              layouts: d.layouts?.map((lo) =>
                lo.name !== d.activeLayoutName
                  ? lo
                  : { ...lo, viewports: lo.viewports.map((vp) => ({ ...vp, frozenLayers: [] })) }
              ),
            }))
          }
          onClose={() => setShowLayers(false)}
        />
      )}

      {showDimSettings && (
        <DimSettingsModal
          settings={doc.dimSettings}
          fontEncoding={doc.fontEncoding || 'auto'}
          lang={lang}
          onChange={(dimSettings: DimSettings) => setDoc((d) => ({ ...d, dimSettings }))}
          onChangeFontEncoding={handleChangeFontEncoding}
          onClose={() => setShowDimSettings(false)}
        />
      )}

      {showFindText && (
        <FindTextModal
          entities={doc.entities}
          lang={lang}
          onJumpTo={handleJumpToText}
          onClose={() => setShowFindText(false)}
        />
      )}
    </div>
  );
};

const ToolChip: React.FC<{
  active: boolean;
  icon: React.ReactNode;
  label: string;
  onClick: () => void;
}> = ({ active, icon, label, onClick }) => (
  <button
    onClick={onClick}
    className={`flex items-center gap-1.5 px-3 py-1.5 rounded-xl text-[11px] font-semibold shrink-0 border transition-colors ${
      active
        ? 'bg-sky-600 border-sky-400 text-white shadow-sm shadow-sky-600/30'
        : 'bg-slate-800/85 border-slate-700/70 text-slate-200 active:bg-slate-700'
    }`}
  >
    {icon}
    <span>{label}</span>
  </button>
);
