import type * as THREE from 'three';
import type { BimElementInfo } from './ifcLoader';
import type { RvtMetadata } from './rvtInspector';

export interface Loaded3DModel {
  fileName: string;
  format: string;
  group: THREE.Group | null;
  infoSummary: string;
  bimElements?: BimElementInfo[];
  rvtMetadata?: RvtMetadata;
  rawSkpBytes?: Uint8Array;
  glbBytes?: Uint8Array;
}

export const SUPPORTED_3D_EXTENSIONS = ['skp', 'ifc', 'rvt', 'rfa', 'glb', 'gltf', 'obj', 'stl', 'ply', 'dae'];

export async function load3DModelBytes(
  bytes: Uint8Array,
  fileName: string,
  onProgress?: (percent: number, label: string) => void
): Promise<Loaded3DModel> {
  const ext = (fileName.split('.').pop() || '').toLowerCase();
  const ab = bytes.buffer.slice(bytes.byteOffset, bytes.byteOffset + bytes.byteLength) as ArrayBuffer;

  if (ext === 'rvt' || ext === 'rfa') {
    onProgress?.(40, 'Đang đọc thông tin Revit...');
    const { inspectRvtBytes } = await import('./rvtInspector');
    const rvtMetadata = inspectRvtBytes(bytes, fileName);
    return {
      fileName,
      format: ext.toUpperCase(),
      group: null,
      infoSummary: rvtMetadata.format ? `Revit ${rvtMetadata.format}` : 'Autodesk Revit',
      rvtMetadata,
    };
  }

  if (ext === 'skp') {
    const { loadSkpIntoThree } = await import('./skpLoader');
    const res = await loadSkpIntoThree(bytes, onProgress);
    return {
      fileName,
      format: 'SKP',
      group: res.group,
      infoSummary: `SketchUp ${res.version} · ${res.faceCount.toLocaleString()} faces · ${res.materialCount} materials`,
      rawSkpBytes: bytes,
      glbBytes: res.glbBytes,
    };
  }

  if (ext === 'ifc') {
    const { loadIfcIntoThree } = await import('./ifcLoader');
    const res = await loadIfcIntoThree(bytes);
    return {
      fileName,
      format: 'IFC',
      group: res.group,
      infoSummary: `${res.schema} BIM · ${res.elements.length} phần tử · ${res.meshCount} meshes`,
      bimElements: res.elements,
    };
  }

  const THREE = await import('three');

  if (ext === 'glb' || ext === 'gltf') {
    const { GLTFLoader } = await import('three/examples/jsm/loaders/GLTFLoader.js');
    const loader = new GLTFLoader();
    const gltf = await loader.parseAsync(ab, '');
    const group = new THREE.Group();
    group.name = fileName;
    group.add(gltf.scene);
    return {
      fileName,
      format: ext.toUpperCase(),
      group,
      infoSummary: `glTF/GLB 3D Model`,
    };
  }

  if (ext === 'obj') {
    const { OBJLoader } = await import('three/examples/jsm/loaders/OBJLoader.js');
    const text = new TextDecoder().decode(bytes);
    const loader = new OBJLoader();
    const obj = loader.parse(text);
    const defaultMat = new THREE.MeshStandardMaterial({
      color: 0xcbd5e1,
      roughness: 0.55,
      metalness: 0.1,
      side: THREE.DoubleSide,
    });
    obj.traverse((c) => {
      if ((c as THREE.Mesh).isMesh) {
        const m = c as THREE.Mesh;
        if (!m.material) m.material = defaultMat;
      }
    });
    return {
      fileName,
      format: 'OBJ',
      group: obj,
      infoSummary: 'Wavefront OBJ 3D Model',
    };
  }

  if (ext === 'stl') {
    const { STLLoader } = await import('three/examples/jsm/loaders/STLLoader.js');
    const loader = new STLLoader();
    const geo = loader.parse(ab);
    geo.computeVertexNormals();
    const mat = new THREE.MeshStandardMaterial({
      color: 0x38bdf8,
      roughness: 0.45,
      metalness: 0.2,
      side: THREE.DoubleSide,
    });
    const mesh = new THREE.Mesh(geo, mat);
    mesh.name = fileName;
    const group = new THREE.Group();
    group.add(mesh);
    return {
      fileName,
      format: 'STL',
      group,
      infoSummary: `STL Mesh · ${(geo.attributes.position.count / 3).toLocaleString()} triangles`,
    };
  }

  if (ext === 'ply') {
    const { PLYLoader } = await import('three/examples/jsm/loaders/PLYLoader.js');
    const loader = new PLYLoader();
    const geo = loader.parse(ab);
    geo.computeVertexNormals();
    const hasColors = !!geo.attributes.color;
    const mat = new THREE.MeshStandardMaterial({
      color: hasColors ? 0xffffff : 0x94a3b8,
      vertexColors: hasColors,
      roughness: 0.55,
      side: THREE.DoubleSide,
    });
    const mesh = new THREE.Mesh(geo, mat);
    const group = new THREE.Group();
    group.add(mesh);
    return {
      fileName,
      format: 'PLY',
      group,
      infoSummary: 'PLY 3D Mesh',
    };
  }

  if (ext === 'dae') {
    const { ColladaLoader } = await import('three/examples/jsm/loaders/ColladaLoader.js');
    const text = new TextDecoder().decode(bytes);
    const loader = new ColladaLoader();
    const dae = loader.parse(text, '');
    const group = new THREE.Group();
    if (dae?.scene) group.add(dae.scene);
    return {
      fileName,
      format: 'DAE',
      group,
      infoSummary: 'COLLADA 3D Model',
    };
  }

  throw new Error(`Chưa hỗ trợ định dạng 3D: .${ext}`);
}
