import { readViewerState, useViewerCheckpoint } from '../bridge/viewerResume';
import React, { useEffect, useMemo, useRef, useState } from 'react';
import * as THREE from 'three';
import { OrbitControls } from 'three/examples/jsm/controls/OrbitControls.js';
import {
  ArrowLeft,
  Box,
  Download,
  Eye,
  EyeOff,
  FileCode2,
  Layers,
  Maximize2,
  Ruler,
  Scissors,
  Search,
  Sliders,
  Sparkles,
  Sun,
  Moon,
  X,
} from 'lucide-react';
import { Lang, STRINGS } from '../i18n/strings';
import { notifyUser, registerAndroidBackHandler, saveOrDownloadFile } from '../bridge/androidBridge';
import { Loaded3DModel } from './modelLoaders';
import { convertSkpBytesToDxf } from './skpLoader';

type VisualStyle = 'shaded' | 'edges' | 'wireframe' | 'xray';

interface Viewer3DProps {
  model: Loaded3DModel;
  lang: Lang;
  onBack: () => void;
  resumeId?: string;
}

interface MeshNodeItem {
  uuid: string;
  name: string;
  type: string;
  globalId?: string;
  visible: boolean;
}

export const Viewer3D: React.FC<Viewer3DProps> = ({ model, lang, onBack, resumeId }) => {
  const [saved] = useState(() => readViewerState(resumeId, '3d'));
  const t = STRINGS[lang];
  const mountRef = useRef<HTMLDivElement | null>(null);
  const [visualStyle, setVisualStyle] = useState<VisualStyle>('edges');
  const [lightBg, setLightBg] = useState(false);
  const [sectionEnabled, setSectionEnabled] = useState(false);
  const [sectionAxis, setSectionAxis] = useState<'y' | 'x' | 'z'>('y');
  const [sectionRatio, setSectionRatio] = useState(1); // 0..1
  const [explodeFactor, setExplodeFactor] = useState(0);
  const [measureMode, setMeasureMode] = useState(false);
  const [measurePts, setMeasurePts] = useState<THREE.Vector3[]>([]);
  const [measureUnit, setMeasureUnit] = useState<'m' | 'mm' | 'cm'>('m');
  const [treeOpen, setTreeOpen] = useState(false);
  const [treeQuery, setTreeQuery] = useState('');
  const [activePanel, setActivePanel] = useState<'none' | 'section' | 'explode' | 'style'>('none');
  const [selectedInfo, setSelectedInfo] = useState<{ name: string; type: string; globalId?: string } | null>(null);
  const [nodes, setNodes] = useState<MeshNodeItem[]>([]);

  useEffect(() => {
    return registerAndroidBackHandler(() => {
      if (treeOpen) {
        setTreeOpen(false);
        return true;
      }
      if (activePanel !== 'none') {
        setActivePanel('none');
        return true;
      }
      if (measureMode) {
        setMeasureMode(false);
        setMeasurePts([]);
        return true;
      }
      onBack();
      return true;
    });
  }, [treeOpen, activePanel, measureMode, onBack]);

  const sceneRef = useRef<{
    scene: THREE.Scene;
    camera: THREE.PerspectiveCamera;
    renderer: THREE.WebGLRenderer;
    controls: OrbitControls;
    modelGroup: THREE.Group;
    center: THREE.Vector3;
    radius: number;
    bbox: THREE.Box3;
    clipPlane: THREE.Plane;
    origPositions: Map<string, THREE.Vector3>;
    origMaterials: Map<string, THREE.Material | THREE.Material[]>;
    edgeOverlays: THREE.LineSegments[];
    measureGroup: THREE.Group;
  } | null>(null);

  const measureModeRef = useRef(measureMode);
  measureModeRef.current = measureMode;

  useViewerCheckpoint(resumeId, '3d', () => {
    const scene = sceneRef.current;
    return scene ? { position: scene.camera.position.toArray(), target: scene.controls.target.toArray() } : undefined;
  });

  useEffect(() => {
    if (!model.group || !mountRef.current) return;
    const container = mountRef.current;

    const scene = new THREE.Scene();
    scene.background = new THREE.Color(0x0f141b);

    const width = container.clientWidth || window.innerWidth;
    const height = container.clientHeight || window.innerHeight;
    const camera = new THREE.PerspectiveCamera(45, width / height, 0.05, 50000);

    const renderer = new THREE.WebGLRenderer({
      antialias: false,
      powerPreference: 'high-performance',
      preserveDrawingBuffer: false,
    });
    const restingDpr = Math.min(window.devicePixelRatio || 1, 1.35);
    renderer.setPixelRatio(restingDpr);
    renderer.setSize(width, height);
    renderer.localClippingEnabled = true;
    renderer.toneMapping = THREE.NoToneMapping;
    container.innerHTML = '';
    container.appendChild(renderer.domElement);

    const controls = new OrbitControls(camera, renderer.domElement);
    controls.enableDamping = true;
    controls.dampingFactor = 0.08;
    controls.rotateSpeed = 0.75;
    controls.panSpeed = 0.8;

    // Lighting rig
    const hemi = new THREE.HemisphereLight(0xf8fafc, 0x334155, 1.05);
    scene.add(hemi);
    const dir1 = new THREE.DirectionalLight(0xffffff, 1.15);
    dir1.position.set(1, 1.8, 1.2);
    scene.add(dir1);
    const dir2 = new THREE.DirectionalLight(0x93c5fd, 0.45);
    dir2.position.set(-1.5, -0.5, -1.2);
    scene.add(dir2);

    // Clone or attach model group centered nicely at origin
    const rootGroup = new THREE.Group();
    rootGroup.add(model.group);
    scene.add(rootGroup);

    const bbox = new THREE.Box3().setFromObject(rootGroup);
    const size = bbox.getSize(new THREE.Vector3());
    const center = bbox.getCenter(new THREE.Vector3());
    const maxDim = Math.max(size.x, size.y, size.z, 1);
    void maxDim;

    // Re-center horizontally, rest on y=0
    rootGroup.position.set(-center.x, -bbox.min.y, -center.z);
    rootGroup.updateMatrixWorld(true);

    const normBox = new THREE.Box3().setFromObject(rootGroup);
    const normCenter = normBox.getCenter(new THREE.Vector3());
    const sphere = normBox.getBoundingSphere(new THREE.Sphere());
    const radius = Math.max(sphere.radius, 0.5);

    // Reference ground grid
    const gridSize = Math.max(radius * 3.5, 4);
    const grid = new THREE.GridHelper(gridSize, 24, 0x334155, 0x1e293b);
    grid.position.y = -0.002 * radius;
    scene.add(grid);

    // Axes helper
    const axes = new THREE.AxesHelper(radius * 0.45);
    scene.add(axes);

    // Position camera iso view (account for narrow portrait aspect ratio)
    const aspectScale = width < height ? Math.min(2.2, height / Math.max(width, 1)) : 1.1;
    camera.near = Math.max(radius * 0.001, 0.01);
    camera.far = Math.max(radius * 80, 1000);
    camera.position.set(
      normCenter.x + radius * 1.65 * aspectScale,
      normCenter.y + radius * 1.2 * aspectScale,
      normCenter.z + radius * 1.75 * aspectScale
    );
    camera.updateProjectionMatrix();
    controls.target.copy(normCenter);
    const validVector = (point: unknown): point is [number, number, number] =>
      Array.isArray(point) && point.length === 3 && point.every(v => typeof v === 'number' && Number.isFinite(v) && Math.abs(v) < 1e10);
    if (validVector(saved?.position) && validVector(saved?.target)) {
      camera.position.set(...saved.position);
      controls.target.set(...saved.target);
    }
    controls.update();

    const clipPlane = new THREE.Plane(new THREE.Vector3(0, -1, 0), normBox.max.y + radius);
    const origPositions = new Map<string, THREE.Vector3>();
    const origMaterials = new Map<string, THREE.Material | THREE.Material[]>();
    const edgeOverlays: THREE.LineSegments[] = [];
    const discoveredNodes: MeshNodeItem[] = [];

    const bimByUuid = new Map<string, { name: string; type: string; globalId?: string }>();
    if (model.bimElements) {
      for (const el of model.bimElements) {
        for (const u of el.meshUuids) {
          bimByUuid.set(u, { name: el.name, type: el.type, globalId: el.globalId });
        }
      }
    }

    // Shared edge material + strict vertex budget so dense SketchUp models stay silky 60 FPS on phones
    const sharedEdgeMat = new THREE.LineBasicMaterial({
      color: 0x0f172a,
      transparent: true,
      opacity: 0.42,
    });
    let meshIdx = 0;
    let totalVertices = 0;
    let edgeVertexBudget = 45000;
    rootGroup.traverse((obj) => {
      if ((obj as THREE.Mesh).isMesh) {
        const mesh = obj as THREE.Mesh;
        meshIdx++;
        origPositions.set(mesh.uuid, mesh.position.clone());
        origMaterials.set(mesh.uuid, mesh.material);
        const saveMatDefaults = (m: THREE.Material) => {
          const std = m as THREE.MeshStandardMaterial;
          if (std.userData.origOpacity === undefined) {
            std.userData.origOpacity = std.opacity ?? 1;
            std.userData.origTransparent = !!std.transparent;
          }
        };
        if (Array.isArray(mesh.material)) mesh.material.forEach(saveMatDefaults);
        else if (mesh.material) saveMatDefaults(mesh.material);

        const vCount = mesh.geometry.attributes.position?.count || 0;
        totalVertices += vCount;
        // Edge lines overlay for CAD crispness within mobile GPU vertex budget
        if (meshIdx <= 120 && vCount > 0 && vCount <= 8000 && edgeVertexBudget - vCount >= 0) {
          edgeVertexBudget -= vCount;
          const edgesGeo = new THREE.EdgesGeometry(mesh.geometry, 28);
          const lines = new THREE.LineSegments(edgesGeo, sharedEdgeMat);
          mesh.add(lines);
          edgeOverlays.push(lines);
        }

        const bim = bimByUuid.get(mesh.uuid);
        discoveredNodes.push({
          uuid: mesh.uuid,
          name: bim?.name || mesh.name || `Part #${meshIdx}`,
          type: bim?.type || 'Mesh',
          globalId: bim?.globalId,
          visible: true,
        });
      }
    });
    setNodes(discoveredNodes);

    // Adaptive resolution + temporary edge hide during active touch-orbit so SketchUp rotates smoothly at 60 FPS
    const isHeavy3D = totalVertices > 12000;
    let settleTimer: number | null = null;
    if (isHeavy3D) {
      controls.addEventListener('start', () => {
        if (settleTimer) {
          clearTimeout(settleTimer);
          settleTimer = null;
        }
        renderer.setPixelRatio(Math.min(0.85, restingDpr));
        for (let i = 0; i < edgeOverlays.length; i++) edgeOverlays[i].visible = false;
      });
      controls.addEventListener('end', () => {
        settleTimer = window.setTimeout(() => {
          renderer.setPixelRatio(restingDpr);
          for (let i = 0; i < edgeOverlays.length; i++) edgeOverlays[i].visible = true;
          (sceneRef.current as unknown as { requestRender?: () => void })?.requestRender?.();
        }, 90);
      });
    }

    const measureGroup = new THREE.Group();
    scene.add(measureGroup);

    sceneRef.current = {
      scene,
      camera,
      renderer,
      controls,
      modelGroup: rootGroup,
      center: normCenter,
      radius,
      bbox: normBox,
      clipPlane,
      origPositions,
      origMaterials,
      edgeOverlays,
      measureGroup,
    };

    // Raycaster for tap-to-inspect & 3D measure
    const raycaster = new THREE.Raycaster();
    let pointerDownPos = { x: 0, y: 0 };

    const onPointerDown = (e: PointerEvent) => {
      pointerDownPos = { x: e.clientX, y: e.clientY };
    };

    const onPointerUp = (e: PointerEvent) => {
      if (Math.hypot(e.clientX - pointerDownPos.x, e.clientY - pointerDownPos.y) > 8) return;
      const rect = renderer.domElement.getBoundingClientRect();
      const ndc = new THREE.Vector2(
        ((e.clientX - rect.left) / rect.width) * 2 - 1,
        -((e.clientY - rect.top) / rect.height) * 2 + 1
      );
      raycaster.setFromCamera(ndc, camera);
      const meshes: THREE.Object3D[] = [];
      rootGroup.traverse((o) => {
        if ((o as THREE.Mesh).isMesh && o.visible) meshes.push(o);
      });
      const hits = raycaster.intersectObjects(meshes, false);
      if (hits.length === 0) return;

      const hit = hits[0];
      if (measureModeRef.current) {
        setMeasurePts((prev) => {
          const next = prev.length >= 2 ? [hit.point.clone()] : [...prev, hit.point.clone()];
          return next;
        });
      } else {
        const hitMesh = hit.object as THREE.Mesh;
        const bim = bimByUuid.get(hitMesh.uuid);
        setSelectedInfo({
          name: bim?.name || hitMesh.name || '3D Object',
          type: bim?.type || model.format,
          globalId: bim?.globalId,
        });
      }
    };

    renderer.domElement.addEventListener('pointerdown', onPointerDown);
    renderer.domElement.addEventListener('pointerup', onPointerUp);

    let raf = 0;
    let needsRender = true;
    let dampingFrames = 0;

    const requestRender = () => {
      needsRender = true;
      dampingFrames = 18;
      if (!raf) {
        raf = requestAnimationFrame(tick);
      }
    };

    const tick = () => {
      raf = 0;
      const moved = controls.update();
      if (needsRender || moved || dampingFrames > 0) {
        needsRender = false;
        if (dampingFrames > 0) dampingFrames--;
        renderer.render(scene, camera);
        if (moved || dampingFrames > 0) {
          raf = requestAnimationFrame(tick);
        }
      }
    };

    controls.addEventListener('change', requestRender);
    // Attach requestRender on sceneRef so style/section/explode/measure effects trigger a single frame
    (sceneRef.current as unknown as { requestRender?: () => void }).requestRender = requestRender;
    requestRender();

    const onResize = () => {
      if (!container) return;
      const w = container.clientWidth || window.innerWidth;
      const h = container.clientHeight || window.innerHeight;
      camera.aspect = w / h;
      camera.updateProjectionMatrix();
      renderer.setSize(w, h);
      requestRender();
    };
    window.addEventListener('resize', onResize);

    return () => {
      if (raf) cancelAnimationFrame(raf);
      controls.removeEventListener('change', requestRender);
      window.removeEventListener('resize', onResize);
      renderer.domElement.removeEventListener('pointerdown', onPointerDown);
      renderer.domElement.removeEventListener('pointerup', onPointerUp);
      controls.dispose();
      renderer.dispose();
    };
  }, [model]);

  // Apply background color
  useEffect(() => {
    if (!sceneRef.current) return;
    sceneRef.current.scene.background = new THREE.Color(lightBg ? 0xeef2f7 : 0x0f141b);
    (sceneRef.current as unknown as { requestRender?: () => void }).requestRender?.();
  }, [lightBg]);

  // Apply visual styles & clipping plane
  useEffect(() => {
    const s = sceneRef.current;
    if (!s) return;

    const minV = s.bbox.min[sectionAxis];
    const maxV = s.bbox.max[sectionAxis];
    const cutVal = minV + (maxV - minV) * sectionRatio;
    const normal = new THREE.Vector3(
      sectionAxis === 'x' ? -1 : 0,
      sectionAxis === 'y' ? -1 : 0,
      sectionAxis === 'z' ? -1 : 0
    );
    s.clipPlane.set(normal, cutVal);
    const activeClips = sectionEnabled ? [s.clipPlane] : [];

    for (const line of s.edgeOverlays) {
      line.visible = visualStyle === 'edges';
      (line.material as THREE.LineBasicMaterial).clippingPlanes = activeClips;
    }

    s.modelGroup.traverse((obj) => {
      if (!(obj as THREE.Mesh).isMesh) return;
      const mesh = obj as THREE.Mesh;
      const orig = s.origMaterials.get(mesh.uuid);
      if (!orig) return;

      const applyToMat = (m: THREE.Material) => {
        const std = m as THREE.MeshStandardMaterial;
        std.clippingPlanes = activeClips;
        std.wireframe = visualStyle === 'wireframe';
        if (visualStyle === 'xray') {
          std.transparent = true;
          std.opacity = 0.28;
          std.depthWrite = false;
        } else {
          std.opacity = std.userData?.origOpacity ?? 1;
          std.transparent = std.userData?.origTransparent ?? std.opacity < 0.99;
          std.depthWrite = !std.transparent;
        }
        std.needsUpdate = true;
      };

      if (Array.isArray(orig)) orig.forEach(applyToMat);
      else applyToMat(orig);
    });
    (s as unknown as { requestRender?: () => void }).requestRender?.();
  }, [visualStyle, sectionEnabled, sectionAxis, sectionRatio]);

  // Apply explode view
  useEffect(() => {
    const s = sceneRef.current;
    if (!s) return;
    s.modelGroup.traverse((obj) => {
      if (!(obj as THREE.Mesh).isMesh) return;
      const mesh = obj as THREE.Mesh;
      const origPos = s.origPositions.get(mesh.uuid);
      if (!origPos) return;
      if (explodeFactor <= 0.001) {
        mesh.position.copy(origPos);
        return;
      }
      mesh.geometry.computeBoundingBox();
      const b = mesh.geometry.boundingBox;
      const localCenter = b ? b.getCenter(new THREE.Vector3()) : new THREE.Vector3();
      const dir = localCenter.clone().sub(s.center);
      if (dir.lengthSq() < 1e-6) dir.set(0, 1, 0);
      dir.normalize();
      mesh.position.copy(origPos).addScaledVector(dir, explodeFactor * s.radius * 0.8);
    });
    (s as unknown as { requestRender?: () => void }).requestRender?.();
  }, [explodeFactor]);

  // Render 3D measurement markers & line
  useEffect(() => {
    const s = sceneRef.current;
    if (!s) return;
    while (s.measureGroup.children.length > 0) {
      s.measureGroup.remove(s.measureGroup.children[0]);
    }
    const markerGeo = new THREE.SphereGeometry(s.radius * 0.022, 16, 16);
    const markerMat = new THREE.MeshBasicMaterial({ color: 0x10b981, depthTest: false });
    for (const p of measurePts) {
      const m = new THREE.Mesh(markerGeo, markerMat);
      m.position.copy(p);
      m.renderOrder = 999;
      s.measureGroup.add(m);
    }
    if (measurePts.length === 2) {
      const lineGeo = new THREE.BufferGeometry().setFromPoints(measurePts);
      const lineMat = new THREE.LineBasicMaterial({ color: 0x34d399, depthTest: false });
      const line = new THREE.Line(lineGeo, lineMat);
      line.renderOrder = 998;
      s.measureGroup.add(line);
    }
    (s as unknown as { requestRender?: () => void }).requestRender?.();
  }, [measurePts]);

  const measureDistance = useMemo(() => {
    if (measurePts.length < 2) return null;
    return measurePts[0].distanceTo(measurePts[1]);
  }, [measurePts]);

  const setPresetView = (view: 'iso' | 'top' | 'front' | 'right' | 'back') => {
    const s = sceneRef.current;
    if (!s) return;
    const aspectBoost = s.camera.aspect < 1 ? Math.min(2.0, 1 / Math.max(s.camera.aspect, 0.45)) : 1;
    const d = s.radius * 2.2 * aspectBoost;
    const c = s.center;
    if (view === 'iso') s.camera.position.set(c.x + d * 0.75, c.y + d * 0.6, c.z + d * 0.8);
    else if (view === 'top') s.camera.position.set(c.x, c.y + d * 1.15, c.z + 0.001);
    else if (view === 'front') s.camera.position.set(c.x, c.y, c.z + d);
    else if (view === 'back') s.camera.position.set(c.x, c.y, c.z - d);
    else if (view === 'right') s.camera.position.set(c.x + d, c.y, c.z);
    s.controls.target.copy(c);
    s.controls.update();
    (s as unknown as { requestRender?: () => void }).requestRender?.();
  };

  const toggleNodeVisibility = (uuid: string) => {
    const s = sceneRef.current;
    if (!s) return;
    setNodes((prev) =>
      prev.map((n) => {
        if (n.uuid !== uuid) return n;
        const nextVis = !n.visible;
        const obj = s.modelGroup.getObjectByProperty('uuid', uuid);
        if (obj) obj.visible = nextVis;
        return { ...n, visible: nextVis };
      })
    );
    (s as unknown as { requestRender?: () => void }).requestRender?.();
  };

  const handleExportGlb = () => {
    if (!model.glbBytes) return;
    const outName = model.fileName.replace(/\.skp$/i, '') + '.glb';
    saveOrDownloadFile(outName, model.glbBytes, 'model/gltf-binary');
    notifyUser(`Đã xuất ${outName}`);
  };

  const handleExportDxf = () => {
    if (!model.rawSkpBytes) return;
    try {
      const dxfBytes = convertSkpBytesToDxf(model.rawSkpBytes);
      const outName = model.fileName.replace(/\.skp$/i, '') + '.dxf';
      saveOrDownloadFile(outName, dxfBytes, 'application/dxf');
      notifyUser(`Đã xuất ${outName}`);
    } catch (err) {
      console.error(err);
      notifyUser('Không thể chuyển đổi DXF cho mô hình này');
    }
  };

  // Special native Revit .rvt Metadata & Preview Card
  if (model.rvtMetadata) {
    const m = model.rvtMetadata;
    return (
      <div className="flex flex-col h-full w-full bg-[#0f141b] text-slate-100 safe-top safe-bottom">
        <div className="flex items-center gap-3 px-3 py-2.5 bg-[#151c26] border-b border-slate-800">
          <button onClick={onBack} className="p-2 rounded-lg bg-slate-800/80 active:bg-slate-700">
            <ArrowLeft className="w-5 h-5" />
          </button>
          <div className="flex-1 min-w-0">
            <div className="font-semibold text-sm truncate">{model.fileName}</div>
            <div className="text-xs text-amber-400">Autodesk Revit (.{model.format})</div>
          </div>
        </div>

        <div className="flex-1 overflow-y-auto p-4 space-y-4">
          <div className="rounded-xl bg-amber-500/10 border border-amber-500/30 p-4">
            <h2 className="text-base font-semibold text-amber-300 mb-1.5">{t.rvtNoticeTitle}</h2>
            <p className="text-xs leading-relaxed text-slate-300">{t.rvtNoticeDesc}</p>
          </div>

          {m.thumbnailDataUrl && (
            <div className="rounded-xl bg-[#151c26] border border-slate-800 p-3">
              <div className="text-xs font-medium text-slate-400 mb-2">Ảnh xem trước nhúng trong file .RVT</div>
              <img
                src={m.thumbnailDataUrl}
                alt="Revit Preview"
                className="w-full max-h-64 object-contain rounded-lg bg-white"
              />
            </div>
          )}

          <div className="rounded-xl bg-[#151c26] border border-slate-800 p-4 space-y-2 text-xs">
            <div className="font-semibold text-slate-200 mb-2">Thông tin dự án (BasicFileInfo)</div>
            <div className="flex justify-between py-1 border-b border-slate-800/80">
              <span className="text-slate-400">Định dạng OLE2</span>
              <span className="text-emerald-400">{m.isValidOle2 ? 'Hợp lệ' : 'Không xác định'}</span>
            </div>
            <div className="flex justify-between py-1 border-b border-slate-800/80">
              <span className="text-slate-400">Dung lượng</span>
              <span>{(m.fileSize / (1024 * 1024)).toFixed(2)} MB</span>
            </div>
            {m.format && (
              <div className="flex justify-between py-1 border-b border-slate-800/80">
                <span className="text-slate-400">Phiên bản Revit</span>
                <span className="font-mono text-sky-300">{m.format}</span>
              </div>
            )}
            {m.build && (
              <div className="flex justify-between py-1 border-b border-slate-800/80">
                <span className="text-slate-400">Build</span>
                <span className="font-mono">{m.build}</span>
              </div>
            )}
            {m.worksharing && (
              <div className="flex justify-between py-1 border-b border-slate-800/80">
                <span className="text-slate-400">Worksharing</span>
                <span>{m.worksharing}</span>
              </div>
            )}
            {m.username && (
              <div className="flex justify-between py-1 border-b border-slate-800/80">
                <span className="text-slate-400">Người tạo / Lưu cuối</span>
                <span>{m.username}</span>
              </div>
            )}
            {m.centralPath && (
              <div className="py-1">
                <div className="text-slate-400">Central Path</div>
                <div className="font-mono text-[11px] text-slate-300 break-all mt-0.5">{m.centralPath}</div>
              </div>
            )}
          </div>

          <div className="rounded-xl bg-[#151c26] border border-slate-800 p-4 text-xs space-y-1.5 text-slate-300">
            <div className="font-semibold text-sky-300">Cách mở toàn bộ 3D Revit trên CADFast Pro:</div>
            <div>1. Trong Autodesk Revit, chọn <b>File → Export → IFC (.ifc)</b> để giữ đầy đủ mô hình 3D & thuộc tính BIM.</div>
            <div>2. Hoặc chọn <b>File → Export → CAD Formats → DWG / DXF</b> để xem, đo Dim và chỉnh sửa bản vẽ mặt bằng 2D.</div>
            <div>3. Mở file `.ifc` hoặc `.dwg` trực tiếp trong CADFast Pro — hoạt động 100% offline!</div>
          </div>
        </div>
      </div>
    );
  }

  return (
    <div className="relative flex flex-col h-full w-full bg-[#0f141b] text-slate-100 safe-top safe-bottom">
      {/* Top Bar */}
      <div className="z-20 flex items-center gap-2 px-2.5 py-2 bg-[#141b24]/95 backdrop-blur border-b border-slate-800">
        <button onClick={onBack} className="p-2 rounded-lg bg-slate-800/90 active:bg-slate-700">
          <ArrowLeft className="w-4 h-4" />
        </button>
        <div className="flex-1 min-w-0">
          <div className="flex items-center gap-1.5">
            <span className="px-1.5 py-0.5 text-[10px] font-bold rounded bg-sky-500/20 text-sky-300">
              {model.format}
            </span>
            <span className="text-sm font-semibold truncate">{model.fileName}</span>
          </div>
          <div className="text-[11px] text-slate-400 truncate">{model.infoSummary}</div>
        </div>
        <button
          onClick={() => setLightBg((v) => !v)}
          className="p-2 rounded-lg bg-slate-800/90 text-slate-200 active:bg-slate-700"
          title={t.themeToggle}
        >
          {lightBg ? <Moon className="w-4 h-4" /> : <Sun className="w-4 h-4" />}
        </button>
        <button
          onClick={() => setTreeOpen(true)}
          className="p-2 rounded-lg bg-slate-800/90 text-slate-200 active:bg-slate-700"
          title={t.modelTree}
        >
          <Layers className="w-4 h-4" />
        </button>
      </div>

      {/* Quick View Presets Strip */}
      <div className="z-10 flex items-center gap-1.5 px-2.5 py-1.5 bg-[#111720]/90 border-b border-slate-800/80 overflow-x-auto no-scrollbar">
        {(['iso', 'top', 'front', 'right', 'back'] as const).map((v) => (
          <button
            key={v}
            onClick={() => setPresetView(v)}
            className="px-2.5 py-1 rounded-md text-[11px] font-semibold bg-slate-800/90 text-slate-200 active:bg-sky-600 uppercase shrink-0"
          >
            {v}
          </button>
        ))}
        {model.glbBytes && (
          <button
            onClick={handleExportGlb}
            className="ml-auto px-2.5 py-1 rounded-md text-[11px] font-semibold bg-emerald-600/90 text-white flex items-center gap-1 shrink-0"
          >
            <Download className="w-3.5 h-3.5" /> {t.exportGlb}
          </button>
        )}
        {model.rawSkpBytes && (
          <button
            onClick={handleExportDxf}
            className="px-2.5 py-1 rounded-md text-[11px] font-semibold bg-sky-600/90 text-white flex items-center gap-1 shrink-0"
          >
            <FileCode2 className="w-3.5 h-3.5" /> {t.exportDxf}
          </button>
        )}
      </div>

      {/* 3D Canvas */}
      <div className="relative flex-1 overflow-hidden">
        <div ref={mountRef} className="w-full h-full" />

        {/* 3D Measurement HUD */}
        {measureMode && (
          <div className="absolute top-3 left-3 right-3 z-20 flex items-center justify-between gap-2 px-3 py-2 rounded-xl bg-emerald-950/92 border border-emerald-500/40 backdrop-blur text-xs">
            <div className="min-w-0">
              <div className="flex items-center gap-2">
                <span className="font-semibold text-emerald-300">{t.measure3d}</span>
                <div className="flex gap-1">
                  {(['m', 'cm', 'mm'] as const).map((u) => (
                    <button
                      key={u}
                      onClick={() => setMeasureUnit(u)}
                      className={`px-1.5 py-0.5 rounded text-[10px] font-bold ${
                        measureUnit === u ? 'bg-emerald-500 text-slate-950' : 'bg-emerald-900/70 text-emerald-200'
                      }`}
                    >
                      {u}
                    </button>
                  ))}
                </div>
              </div>
              <div className="text-slate-200 mt-0.5 font-mono">
                {measurePts.length === 0
                  ? 'Chạm điểm thứ 1 trên mô hình 3D'
                  : measurePts.length === 1
                    ? 'Chạm điểm thứ 2 để đo khoảng cách'
                    : measureUnit === 'mm'
                      ? `D = ${((measureDistance || 0) * 1000).toFixed(1)} mm`
                      : measureUnit === 'cm'
                        ? `D = ${((measureDistance || 0) * 100).toFixed(2)} cm`
                        : `D = ${(measureDistance || 0).toFixed(3)} m`}
              </div>
            </div>
            <button
              onClick={() => setMeasurePts([])}
              className="px-2.5 py-1.5 rounded-lg bg-emerald-800/85 text-white font-medium shrink-0"
            >
              Đo lại
            </button>
          </div>
        )}

        {/* Selected BIM / Mesh Info Pill */}
        {selectedInfo && !measureMode && (
          <div className="absolute top-3 left-3 right-3 z-20 flex items-center justify-between px-3 py-2 rounded-xl bg-[#151c26]/92 border border-sky-500/40 backdrop-blur text-xs">
            <div className="min-w-0">
              <div className="font-semibold text-sky-300 truncate">{selectedInfo.name}</div>
              <div className="text-slate-400 truncate">
                {selectedInfo.type}
                {selectedInfo.globalId ? ` · GUID: ${selectedInfo.globalId}` : ''}
              </div>
            </div>
            <button onClick={() => setSelectedInfo(null)} className="p-1 text-slate-400">
              <X className="w-4 h-4" />
            </button>
          </div>
        )}

        {/* Expandable Control Drawers (Style / Section / Explode) */}
        {activePanel !== 'none' && (
          <div className="absolute bottom-3 left-3 right-3 z-20 rounded-2xl bg-[#151c26]/95 border border-slate-700/80 backdrop-blur p-3 space-y-2.5 shadow-2xl">
            <div className="flex items-center justify-between text-xs font-semibold text-slate-200">
              <span>
                {activePanel === 'style'
                  ? 'Chế độ hiển thị 3D'
                  : activePanel === 'section'
                    ? 'Mặt cắt 3D (Section Plane)'
                    : 'Bùng tách lắp ráp (Explode)'}
              </span>
              <button onClick={() => setActivePanel('none')} className="p-1 text-slate-400">
                <X className="w-4 h-4" />
              </button>
            </div>

            {activePanel === 'style' && (
              <div className="grid grid-cols-4 gap-1.5">
                {(
                  [
                    ['shaded', t.styleShaded],
                    ['edges', t.styleEdges],
                    ['wireframe', t.styleWire],
                    ['xray', t.styleXray],
                  ] as [VisualStyle, string][]
                ).map(([st, label]) => (
                  <button
                    key={st}
                    onClick={() => setVisualStyle(st)}
                    className={`py-2 px-1 rounded-lg text-[11px] font-semibold border ${
                      visualStyle === st
                        ? 'bg-sky-600 border-sky-400 text-white'
                        : 'bg-slate-800/80 border-slate-700 text-slate-300'
                    }`}
                  >
                    {label}
                  </button>
                ))}
              </div>
            )}

            {activePanel === 'section' && (
              <div className="space-y-2">
                <div className="flex items-center gap-2">
                  <button
                    onClick={() => setSectionEnabled((v) => !v)}
                    className={`px-3 py-1.5 rounded-lg text-xs font-semibold ${
                      sectionEnabled ? 'bg-sky-600 text-white' : 'bg-slate-800 text-slate-300'
                    }`}
                  >
                    {sectionEnabled ? 'Đang bật' : 'Đang tắt'}
                  </button>
                  {(['y', 'x', 'z'] as const).map((ax) => (
                    <button
                      key={ax}
                      onClick={() => {
                        setSectionAxis(ax);
                        setSectionEnabled(true);
                      }}
                      className={`px-3 py-1.5 rounded-lg text-xs font-bold uppercase ${
                        sectionAxis === ax ? 'bg-amber-500 text-slate-950' : 'bg-slate-800 text-slate-300'
                      }`}
                    >
                      Trục {ax}
                    </button>
                  ))}
                </div>
                <input
                  type="range"
                  min={0.05}
                  max={1}
                  step={0.01}
                  value={sectionRatio}
                  onChange={(e) => {
                    setSectionEnabled(true);
                    setSectionRatio(parseFloat(e.target.value));
                  }}
                  className="w-full accent-sky-500"
                />
              </div>
            )}

            {activePanel === 'explode' && (
              <div className="space-y-1.5">
                <div className="flex items-center justify-between text-xs text-slate-400">
                  <span>Mức độ tách chi tiết</span>
                  <div className="flex items-center gap-2">
                    <span className="font-mono text-sky-300">{Math.round(explodeFactor * 100)}%</span>
                    {explodeFactor > 0 && (
                      <button
                        onClick={() => setExplodeFactor(0)}
                        className="px-2 py-0.5 rounded bg-slate-800 text-[11px] text-slate-200"
                      >
                        Đặt lại
                      </button>
                    )}
                  </div>
                </div>
                <input
                  type="range"
                  min={0}
                  max={1}
                  step={0.02}
                  value={explodeFactor}
                  onChange={(e) => setExplodeFactor(parseFloat(e.target.value))}
                  className="w-full accent-sky-500"
                />
              </div>
            )}
          </div>
        )}
      </div>

      {/* Bottom 3D Toolbar */}
      <div className="z-20 grid grid-cols-5 gap-1 px-2 py-2 bg-[#141b24] border-t border-slate-800">
        <button
          onClick={() => setPresetView('iso')}
          className="flex flex-col items-center gap-0.5 py-1.5 rounded-xl text-[10px] font-medium text-slate-300 active:bg-slate-800"
        >
          <Maximize2 className="w-4 h-4" />
          <span>{t.zoomFit}</span>
        </button>
        <button
          onClick={() => setActivePanel((p) => (p === 'style' ? 'none' : 'style'))}
          className={`flex flex-col items-center gap-0.5 py-1.5 rounded-xl text-[10px] font-medium ${
            activePanel === 'style' ? 'bg-sky-600/25 text-sky-300' : 'text-slate-300'
          }`}
        >
          <Box className="w-4 h-4" />
          <span>Hiển thị</span>
        </button>
        <button
          onClick={() => setActivePanel((p) => (p === 'section' ? 'none' : 'section'))}
          className={`flex flex-col items-center gap-0.5 py-1.5 rounded-xl text-[10px] font-medium ${
            activePanel === 'section' || sectionEnabled ? 'bg-sky-600/25 text-sky-300' : 'text-slate-300'
          }`}
        >
          <Scissors className="w-4 h-4" />
          <span>{t.sectionPlane}</span>
        </button>
        <button
          onClick={() => setActivePanel((p) => (p === 'explode' ? 'none' : 'explode'))}
          className={`flex flex-col items-center gap-0.5 py-1.5 rounded-xl text-[10px] font-medium ${
            activePanel === 'explode' || explodeFactor > 0 ? 'bg-sky-600/25 text-sky-300' : 'text-slate-300'
          }`}
        >
          <Sparkles className="w-4 h-4" />
          <span>{t.explode}</span>
        </button>
        <button
          onClick={() => {
            setMeasureMode((v) => !v);
            setMeasurePts([]);
            setActivePanel('none');
          }}
          className={`flex flex-col items-center gap-0.5 py-1.5 rounded-xl text-[10px] font-medium ${
            measureMode ? 'bg-emerald-600/30 text-emerald-300' : 'text-slate-300'
          }`}
        >
          <Ruler className="w-4 h-4" />
          <span>{t.measure3d}</span>
        </button>
      </div>

      {/* Model / BIM Tree Drawer */}
      {treeOpen && (
        <div className="fixed inset-0 z-50 flex justify-end bg-black/60 backdrop-blur-xs">
          <div className="w-80 max-w-[85vw] h-full bg-[#141b24] border-l border-slate-800 flex flex-col safe-top safe-bottom">
            <div className="flex items-center justify-between px-4 py-3 border-b border-slate-800">
              <div className="flex items-center gap-2 font-semibold text-sm">
                <Sliders className="w-4 h-4 text-sky-400" />
                <span>{t.modelTree} ({nodes.length})</span>
              </div>
              <button onClick={() => setTreeOpen(false)} className="p-1 text-slate-400">
                <X className="w-5 h-5" />
              </button>
            </div>
            <div className="px-3 py-2 border-b border-slate-800 space-y-2 bg-[#10161e]">
              <div className="flex items-center gap-2 px-2.5 py-1.5 rounded-lg bg-slate-900 border border-slate-700">
                <Search className="w-3.5 h-3.5 text-slate-400 shrink-0" />
                <input
                  value={treeQuery}
                  onChange={(e) => setTreeQuery(e.target.value)}
                  placeholder="Tìm phần tử / tường / cửa..."
                  className="flex-1 bg-transparent text-xs text-slate-100 outline-none placeholder:text-slate-500"
                />
              </div>
              <div className="flex gap-1.5">
                <button
                  onClick={() => {
                    const s = sceneRef.current;
                    if (!s) return;
                    setNodes((prev) =>
                      prev.map((n) => {
                        const obj = s.modelGroup.getObjectByProperty('uuid', n.uuid);
                        if (obj) obj.visible = true;
                        return { ...n, visible: true };
                      })
                    );
                  }}
                  className="flex-1 py-1 rounded-lg bg-slate-800 text-[11px] font-medium text-sky-300"
                >
                  Hiện tất cả
                </button>
                <button
                  onClick={() => {
                    const s = sceneRef.current;
                    if (!s) return;
                    setNodes((prev) =>
                      prev.map((n) => {
                        const obj = s.modelGroup.getObjectByProperty('uuid', n.uuid);
                        if (obj) obj.visible = false;
                        return { ...n, visible: false };
                      })
                    );
                  }}
                  className="flex-1 py-1 rounded-lg bg-slate-800 text-[11px] font-medium text-slate-300"
                >
                  Ẩn tất cả
                </button>
              </div>
            </div>
            <div className="flex-1 overflow-y-auto divide-y divide-slate-800/60">
              {nodes
                .filter((n) => {
                  const q = treeQuery.trim().toLowerCase();
                  if (!q) return true;
                  return n.name.toLowerCase().includes(q) || n.type.toLowerCase().includes(q);
                })
                .slice(0, 250)
                .map((n) => (
                  <div key={n.uuid} className="flex items-center justify-between px-3.5 py-2.5 text-xs">
                    <div className="min-w-0 pr-2">
                      <div className="font-medium text-slate-200 truncate">{n.name}</div>
                      <div className="text-[10px] text-slate-400 truncate">{n.type}</div>
                    </div>
                    <button
                      onClick={() => toggleNodeVisibility(n.uuid)}
                      className={`p-1.5 rounded-lg ${n.visible ? 'text-sky-400 bg-sky-500/15' : 'text-slate-500 bg-slate-800'}`}
                    >
                      {n.visible ? <Eye className="w-4 h-4" /> : <EyeOff className="w-4 h-4" />}
                    </button>
                  </div>
                ))}
            </div>
          </div>
        </div>
      )}
    </div>
  );
};
