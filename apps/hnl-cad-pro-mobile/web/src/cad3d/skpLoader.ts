import * as THREE from 'three';
import { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js';
import { buildScene, createVff, toDXF, toGLB } from 'openskp';

import { mergeGeometries } from 'three/examples/jsm/utils/BufferGeometryUtils.js';

export interface SkpLoadResult {
  group: THREE.Group;
  version: string;
  layerNames: string[];
  materialCount: number;
  faceCount: number;
  glbBytes: Uint8Array;
}

function parseSkpToGlbOffThread(
  bytes: Uint8Array,
  onProgress?: (percent: number, label: string) => void
): Promise<{ glbBytes: Uint8Array; version: string; materialCount: number }> {
  if (typeof Worker === 'undefined') {
    onProgress?.(20, 'Đang mở mô hình SketchUp...');
    const scene = buildScene(bytes);
    onProgress?.(75, 'Đang tối ưu hình học 3D...');
    const glbBytes = toGLB(scene);
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    const sAny = scene as any;
    return Promise.resolve({
      glbBytes,
      version: sAny?.version || 'SketchUp',
      materialCount: Array.isArray(sAny?.materials) ? sAny.materials.length : sAny?.materials?.size || 0,
    });
  }

  return new Promise((resolve, reject) => {
    let worker: Worker;
    try {
      worker = new Worker(new URL('./skpParser.worker.ts', import.meta.url), { type: 'module' });
    } catch {
      const scene = buildScene(bytes);
      const glbBytes = toGLB(scene);
      resolve({ glbBytes, version: 'SketchUp', materialCount: 0 });
      return;
    }

    const reqId = Date.now();
    const transfer = bytes.slice().buffer;

    worker.onmessage = (ev) => {
      const data = ev.data;
      if (!data || data.id !== reqId) return;
      if (data.type === 'progress') {
        onProgress?.(data.percent, data.label);
        return;
      }
      worker.terminate();
      if (data.ok && data.glbBuffer) {
        resolve({
          glbBytes: new Uint8Array(data.glbBuffer),
          version: data.version || 'SketchUp',
          materialCount: data.materialCount || 0,
        });
      } else {
        reject(new Error(data.error || 'Lỗi giải mã SketchUp'));
      }
    };

    worker.onerror = () => {
      worker.terminate();
      try {
        const scene = buildScene(bytes);
        resolve({ glbBytes: toGLB(scene), version: 'SketchUp', materialCount: 0 });
      } catch (e) {
        reject(e);
      }
    };

    worker.postMessage({ id: reqId, buffer: transfer }, [transfer]);
  });
}

/**
 * SketchUp models frequently contain thousands of small component/group meshes.
 * Merging static geometries sharing the same material reduces WebGL draw calls from ~5,000 to ~15
 * for dramatic FPS improvement on Android phones.
 */
function batchMeshesByMaterial(root: THREE.Object3D): THREE.Group | null {
  root.updateMatrixWorld(true);
  const buckets = new Map<THREE.Material, { name: string; geos: THREE.BufferGeometry[] }>();
  let totalMeshes = 0;

  root.traverse((obj) => {
    if (!(obj as THREE.Mesh).isMesh) return;
    const mesh = obj as THREE.Mesh;
    if (Array.isArray(mesh.material) || !mesh.material || !mesh.geometry?.attributes?.position) return;
    totalMeshes++;
    const mat = mesh.material;
    let bucket = buckets.get(mat);
    if (!bucket) {
      bucket = { name: mat.name || mesh.name || `Material_${buckets.size + 1}`, geos: [] };
      buckets.set(mat, bucket);
    }
    const cloned = mesh.geometry.index ? mesh.geometry.toNonIndexed() : mesh.geometry.clone();
    cloned.applyMatrix4(mesh.matrixWorld);
    // Keep only position + normal + uv (matching attributes required by mergeGeometries)
    for (const attrName of Object.keys(cloned.attributes)) {
      if (attrName !== 'position' && attrName !== 'normal' && attrName !== 'uv') {
        cloned.deleteAttribute(attrName);
      }
    }
    if (!cloned.attributes.normal) cloned.computeVertexNormals();
    bucket.geos.push(cloned);
  });

  if (totalMeshes < 16) {
    // Cleanup temporary clones when tiny model doesn't need batching
    for (const b of buckets.values()) b.geos.forEach((g) => g.dispose());
    return null;
  }

  const mergedGroup = new THREE.Group();
  mergedGroup.name = 'SketchUp_Batched';
  for (const [mat, bucket] of buckets) {
    if (bucket.geos.length === 0) continue;
    const allHaveUv = bucket.geos.every((g) => !!g.attributes.uv);
    if (!allHaveUv) {
      for (const g of bucket.geos) if (g.attributes.uv) g.deleteAttribute('uv');
    }
    const merged = mergeGeometries(bucket.geos, false);
    bucket.geos.forEach((g) => g.dispose());
    if (!merged) continue;
    // Use lightweight Lambert material (3-4x faster fragment shader than PBR Standard on Android GPUs!)
    const std = mat as THREE.MeshStandardMaterial;
    const fastMat = new THREE.MeshLambertMaterial({
      color: std.color ? std.color.clone() : new THREE.Color(0xd8dde6),
      map: std.map || null,
      transparent: !!std.transparent || (std.opacity !== undefined && std.opacity < 0.99),
      opacity: std.opacity ?? 1,
      side: THREE.DoubleSide,
    });
    const m = new THREE.Mesh(merged, fastMat);
    m.name = bucket.name;
    mergedGroup.add(m);
  }
  return mergedGroup.children.length > 0 ? mergedGroup : null;
}

export async function loadSkpIntoThree(
  bytes: Uint8Array,
  onProgress?: (percent: number, label: string) => void
): Promise<SkpLoadResult> {
  const { glbBytes, version, materialCount } = await parseSkpToGlbOffThread(bytes, onProgress);

  onProgress?.(92, 'Đang nạp cảnh 3D...');
  const loader = new GLTFLoader();
  const ab = glbBytes.buffer.slice(glbBytes.byteOffset, glbBytes.byteOffset + glbBytes.byteLength) as ArrayBuffer;
  const gltf = await loader.parseAsync(ab, '');

  const batched = batchMeshesByMaterial(gltf.scene);
  const group = new THREE.Group();
  group.name = 'SketchUp_Model';
  group.add(batched || gltf.scene);

  let faceCount = 0;
  group.traverse((obj) => {
    if ((obj as THREE.Mesh).isMesh) {
      const mesh = obj as THREE.Mesh;
      const geo = mesh.geometry;
      if (geo.index) faceCount += geo.index.count / 3;
      else if (geo.attributes.position) faceCount += geo.attributes.position.count / 3;
      // Convert any remaining unbatched PBR materials to fast Lambert for mobile GPU speed
      if (!Array.isArray(mesh.material) && (mesh.material as THREE.MeshStandardMaterial)?.isMeshStandardMaterial) {
        const std = mesh.material as THREE.MeshStandardMaterial;
        mesh.material = new THREE.MeshLambertMaterial({
          color: std.color ? std.color.clone() : new THREE.Color(0xd8dde6),
          map: std.map || null,
          transparent: !!std.transparent || (std.opacity !== undefined && std.opacity < 0.99),
          opacity: std.opacity ?? 1,
          side: THREE.DoubleSide,
        });
      } else if (Array.isArray(mesh.material)) {
        mesh.material.forEach((m) => {
          m.side = THREE.DoubleSide;
        });
      } else if (mesh.material) {
        mesh.material.side = THREE.DoubleSide;
      }
    }
  });

  return {
    group,
    version,
    layerNames: [],
    materialCount,
    faceCount: Math.round(faceCount),
    glbBytes,
  };
}

export function convertSkpBytesToDxf(bytes: Uint8Array): Uint8Array {
  const scene = buildScene(bytes);
  const dxfText = toDXF(scene);
  return new TextEncoder().encode(dxfText);
}

/**
 * Generates a real valid SketchUp 2021+ (.skp) 3D modern house model using openskp's VFF writer,
 * so the user can test real .skp parsing & viewing immediately upon installing the APK!
 */
export function generateSampleSkpBytes(): Uint8Array {
  const doc = createVff();
  const mm = (v: number) => v / 25.4;

  const matWall = doc.addMaterial('Tuong_Trang', [242, 240, 234, 255]);
  const matRoof = doc.addMaterial('Mai_Ngoi', [168, 72, 54, 255]);
  const matGlass = doc.addMaterial('Kinh_Cuong_Luc', [110, 195, 235, 160]);
  const matWood = doc.addMaterial('Go_Oc_Cho', [138, 90, 52, 255]);
  const matSlab = doc.addMaterial('San_Be_Tong', [180, 184, 190, 255]);

  const addBox = (
    xMm: number,
    yMm: number,
    zMm: number,
    wMm: number,
    dMm: number,
    hMm: number,
    mat: number
  ) => {
    const x = mm(xMm);
    const y = mm(yMm);
    const z = mm(zMm);
    const x2 = mm(xMm + wMm);
    const y2 = mm(yMm + dMm);
    const z2 = mm(zMm + hMm);
    // Bottom
    doc.addFace(
      [
        [x, y, z],
        [x, y2, z],
        [x2, y2, z],
        [x2, y, z],
      ],
      { material: mat }
    );
    // Top
    doc.addFace(
      [
        [x, y, z2],
        [x2, y, z2],
        [x2, y2, z2],
        [x, y2, z2],
      ],
      { material: mat }
    );
    // Front
    doc.addFace(
      [
        [x, y, z],
        [x2, y, z],
        [x2, y, z2],
        [x, y, z2],
      ],
      { material: mat }
    );
    // Back
    doc.addFace(
      [
        [x2, y2, z],
        [x, y2, z],
        [x, y2, z2],
        [x2, y2, z2],
      ],
      { material: mat }
    );
    // Left
    doc.addFace(
      [
        [x, y2, z],
        [x, y, z],
        [x, y, z2],
        [x, y2, z2],
      ],
      { material: mat }
    );
    // Right
    doc.addFace(
      [
        [x2, y, z],
        [x2, y2, z],
        [x2, y2, z2],
        [x2, y, z2],
      ],
      { material: mat }
    );
  };

  // Ground foundation slab (8m x 10m)
  addBox(0, 0, 0, 8000, 10000, 300, matSlab);
  // First floor main volume
  addBox(500, 1000, 300, 7000, 8000, 3400, matWall);
  // Large living room glass facade
  addBox(1200, 960, 700, 3200, 80, 2400, matGlass);
  // Wooden front entry door
  addBox(5200, 960, 300, 1300, 100, 2400, matWood);
  // Second floor cantilevered modern box
  addBox(200, 400, 3700, 7600, 7200, 3100, matWall);
  // Balcony floor & glass railing
  addBox(200, 7600, 3700, 7600, 1800, 220, matSlab);
  addBox(250, 9300, 3920, 7500, 60, 1050, matGlass);
  // Second floor wide window
  addBox(1000, 360, 4400, 5600, 80, 1800, matGlass);
  // Roof parapet slab
  addBox(0, 200, 6800, 8000, 7600, 350, matRoof);
  // Front decorative wooden louvers
  for (let i = 0; i < 6; i++) {
    addBox(6850, 300 + i * 240, 3800, 120, 90, 2900, matWood);
  }
  // Entry steps
  addBox(4900, 200, 0, 1900, 800, 150, matSlab);

  return doc.toBytes();
}
