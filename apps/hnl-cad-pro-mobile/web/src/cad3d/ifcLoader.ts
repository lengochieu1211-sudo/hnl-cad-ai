import * as THREE from 'three';
import { IfcAPI } from 'web-ifc';

export interface BimElementInfo {
  expressId: number;
  name: string;
  type: string;
  globalId?: string;
  objectType?: string;
  meshUuids: string[];
}

export interface IfcLoadResult {
  group: THREE.Group;
  elements: BimElementInfo[];
  schema: string;
  meshCount: number;
}

function getWasmBaseUrl(): string {
  return new URL('./wasm/', window.location.href).href;
}

export async function loadIfcIntoThree(bytes: Uint8Array): Promise<IfcLoadResult> {
  const ifcApi = new IfcAPI();
  ifcApi.SetWasmPath(getWasmBaseUrl(), true);
  await ifcApi.Init();

  const modelID = ifcApi.OpenModel(bytes, { COORDINATE_TO_ORIGIN: true });
  const schema = ifcApi.GetModelSchema(modelID) || 'IFC';

  const group = new THREE.Group();
  group.name = 'IFC_BIM_Model';

  const elementMap = new Map<number, BimElementInfo>();
  const matCache = new Map<string, THREE.MeshStandardMaterial>();
  let meshCount = 0;

  try {
    ifcApi.StreamAllMeshes(modelID, (flatMesh) => {
      const expressId = flatMesh.expressID;
      const placedGeometries = flatMesh.geometries;
      const meshUuids: string[] = [];

      for (let i = 0; i < placedGeometries.size(); i++) {
        const placed = placedGeometries.get(i);
        const geom = ifcApi.GetGeometry(modelID, placed.geometryExpressID);
        const verts = ifcApi.GetVertexArray(geom.GetVertexData(), geom.GetVertexDataSize());
        const indices = ifcApi.GetIndexArray(geom.GetIndexData(), geom.GetIndexDataSize());

        if (verts.length > 0 && indices.length > 0) {
          const pos = new Float32Array(verts.length / 2);
          const norm = new Float32Array(verts.length / 2);
          for (let j = 0, k = 0; j < verts.length; j += 6, k += 3) {
            pos[k] = verts[j];
            pos[k + 1] = verts[j + 1];
            pos[k + 2] = verts[j + 2];
            norm[k] = verts[j + 3];
            norm[k + 1] = verts[j + 4];
            norm[k + 2] = verts[j + 5];
          }

          const bufferGeo = new THREE.BufferGeometry();
          bufferGeo.setAttribute('position', new THREE.BufferAttribute(pos, 3));
          bufferGeo.setAttribute('normal', new THREE.BufferAttribute(norm, 3));
          bufferGeo.setIndex(new THREE.BufferAttribute(new Uint32Array(indices), 1));

          const c = placed.color;
          const colorKey = `${c.x.toFixed(2)}_${c.y.toFixed(2)}_${c.z.toFixed(2)}_${c.w.toFixed(2)}`;
          let mat = matCache.get(colorKey);
          if (!mat) {
            mat = new THREE.MeshStandardMaterial({
              color: new THREE.Color(c.x, c.y, c.z),
              opacity: c.w,
              transparent: c.w < 0.99,
              roughness: 0.65,
              metalness: 0.08,
              side: THREE.DoubleSide,
            });
            matCache.set(colorKey, mat);
          }

          const mesh = new THREE.Mesh(bufferGeo, mat);
          const matrix = new THREE.Matrix4();
          matrix.fromArray(placed.flatTransformation);
          mesh.applyMatrix4(matrix);
          mesh.userData = { expressId };
          mesh.name = `IFC_${expressId}`;
          group.add(mesh);
          meshUuids.push(mesh.uuid);
          meshCount++;
        }
        geom.delete();
      }

      if (meshUuids.length > 0) {
        let name = `Element #${expressId}`;
        let type = 'IfcProduct';
        let globalId: string | undefined;
        let objectType: string | undefined;
        try {
          const line = ifcApi.GetLine(modelID, expressId);
          if (line?.Name?.value) name = String(line.Name.value);
          if (line?.GlobalId?.value) globalId = String(line.GlobalId.value);
          if (line?.ObjectType?.value) objectType = String(line.ObjectType.value);
          type = ifcApi.GetNameFromTypeCode(line?.type) || type;
        } catch {
          // ignore metadata read errors
        }
        elementMap.set(expressId, { expressId, name, type, globalId, objectType, meshUuids });
      }
    });
  } finally {
    ifcApi.CloseModel(modelID);
  }

  return {
    group,
    elements: Array.from(elementMap.values()),
    schema,
    meshCount,
  };
}
