export interface IncomingFile {
  name: string;
  bytes: Uint8Array;
  size: number;
}

export interface RecentFileEntry {
  id: string;
  name: string;
  ext: string;
  size: number;
  openedAt: number;
  kind: '2d' | '3d' | 'pdf' | 'office' | 'archive';
}

declare global {
  interface Window {
    AndroidBridge?: {
      getAppVersionName?: () => string;
      copyPdfText?: (text: string) => boolean;
      openFilePicker: () => void;
      saveFileBase64: (filename: string, mimeType: string, base64Data: string) => void;
      extractArchiveFolder?: (archiveName: string, payloadJson: string) => void;
      shareFileBase64: (filename: string, mimeType: string, base64Data: string) => void;
      showToast: (msg: string) => void;
      checkPendingIntentFile: () => boolean | void;
      exitApp?: () => void;
    };
    __onAndroidFileUrl?: (name: string, url: string) => void;
    __onAndroidFileSelected?: (name: string, base64Data: string) => void;
    __onAndroidFileChunk?: (
      name: string,
      chunkIndex: number,
      totalChunks: number,
      chunkBase64: string,
      transferId?: string
    ) => void;
    __onAndroidBackPressed?: () => boolean;
  }
}

function base64ToBytes(b64: string): Uint8Array {
  const bin = atob(b64);
  const out = new Uint8Array(bin.length);
  for (let i = 0; i < bin.length; i++) {
    out[i] = bin.charCodeAt(i);
  }
  return out;
}

export function bytesToBase64(bytes: Uint8Array): string {
  const CHUNK = 0x8000;
  let binary = '';
  for (let i = 0; i < bytes.length; i += CHUNK) {
    binary += String.fromCharCode(...bytes.subarray(i, i + CHUNK));
  }
  return btoa(binary);
}

export const isAndroidNative = () => typeof window.AndroidBridge !== 'undefined';

let fileCallback: ((file: IncomingFile) => void) | null = null;
const chunkBuffers = new Map<string, { total: number; parts: string[]; received: number }>();

const backHandlers: (() => boolean)[] = [];

export function registerAndroidBackHandler(handler: () => boolean): () => void {
  backHandlers.push(handler);
  window.__onAndroidBackPressed = () => {
    for (let i = backHandlers.length - 1; i >= 0; i--) {
      if (backHandlers[i]()) return true;
    }
    return false;
  };
  return () => {
    const idx = backHandlers.indexOf(handler);
    if (idx >= 0) backHandlers.splice(idx, 1);
  };
}

export function registerNativeFileReceiver(cb: (file: IncomingFile) => void, onStart: () => void = () => {}) {
  fileCallback = cb;

  // Zero-copy binary streaming directly from Android ContentResolver InputStream
  window.__onAndroidFileUrl = async (name: string, url: string) => {
    onStart();
    try {
      const resp = await fetch(url, { cache: 'no-store' });
      if (!resp.ok) throw new Error(`HTTP ${resp.status}`);
      const ab = await resp.arrayBuffer();
      const bytes = new Uint8Array(ab);
      fileCallback?.({ name, bytes, size: bytes.length });
    } catch (err) {
      console.error('Failed streaming Android file:', err);
      notifyUser(`Không thể nạp tệp ${name}`);
    }
  };

  window.__onAndroidFileSelected = (name: string, base64Data: string) => {
    try {
      const bytes = base64ToBytes(base64Data);
      fileCallback?.({ name, bytes, size: bytes.length });
    } catch (err) {
      console.error('Failed decoding Android file:', err);
    }
  };

  window.__onAndroidFileChunk = (
    name: string,
    chunkIndex: number,
    totalChunks: number,
    chunkBase64: string,
    transferId?: string
  ) => {
    const key = transferId || name;
    let entry = chunkBuffers.get(key);
    if (!entry || entry.total !== totalChunks || chunkIndex === 0) {
      if (!entry || entry.total !== totalChunks) {
        entry = { total: totalChunks, parts: new Array(totalChunks).fill(''), received: 0 };
        chunkBuffers.set(key, entry);
      }
    }
    if (!entry.parts[chunkIndex]) {
      entry.received++;
    }
    entry.parts[chunkIndex] = chunkBase64;
    if (entry.received >= totalChunks) {
      const fullB64 = entry.parts.join('');
      chunkBuffers.delete(key);
      try {
        const bytes = base64ToBytes(fullB64);
        fileCallback?.({ name, bytes, size: bytes.length });
      } catch (err) {
        console.error('Failed assembling chunked Android file:', err);
      }
    }
  };

  try { return window.AndroidBridge?.checkPendingIntentFile?.() === true; }
  catch { return false; }
}

export function triggerNativeFileOpen(fallbackInput?: HTMLInputElement | null) {
  if (window.AndroidBridge?.openFilePicker) {
    window.AndroidBridge.openFilePicker();
  } else {
    fallbackInput?.click();
  }
}

export function saveOrDownloadFile(filename: string, bytes: Uint8Array, mimeType: string) {
  if (window.AndroidBridge?.saveFileBase64) {
    window.AndroidBridge.saveFileBase64(filename, mimeType, bytesToBase64(bytes));
    return;
  }
  const ab = bytes.buffer.slice(bytes.byteOffset, bytes.byteOffset + bytes.byteLength) as ArrayBuffer;
  const blob = new Blob([ab], { type: mimeType });
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = filename;
  document.body.appendChild(a);
  a.click();
  document.body.removeChild(a);
  setTimeout(() => URL.revokeObjectURL(url), 1500);
}

export function shareFileNative(filename: string, bytes: Uint8Array, mimeType: string) {
  if (window.AndroidBridge?.shareFileBase64) {
    window.AndroidBridge.shareFileBase64(filename, mimeType, bytesToBase64(bytes));
    return;
  }
  if (navigator.share && typeof File !== 'undefined') {
    const ab = bytes.buffer.slice(bytes.byteOffset, bytes.byteOffset + bytes.byteLength) as ArrayBuffer;
    const file = new File([ab], filename, { type: mimeType });
    navigator.share({ files: [file], title: filename }).catch(() => {
      saveOrDownloadFile(filename, bytes, mimeType);
    });
  } else {
    saveOrDownloadFile(filename, bytes, mimeType);
  }
}

export function notifyUser(msg: string) {
  if (window.AndroidBridge?.showToast) {
    window.AndroidBridge.showToast(msg);
  }
}

// IndexedDB cache for recent files so reopening works offline instantly
const DB_NAME = 'cadfast_recent_db';
const STORE_NAME = 'files';
const RECENT_META_KEY = 'cadfast_recent_meta_v1';

function openDb(): Promise<IDBDatabase> {
  return new Promise((resolve, reject) => {
    const req = indexedDB.open(DB_NAME, 1);
    req.onupgradeneeded = () => {
      if (!req.result.objectStoreNames.contains(STORE_NAME)) {
        req.result.createObjectStore(STORE_NAME);
      }
    };
    req.onsuccess = () => resolve(req.result);
    req.onerror = () => reject(req.error);
  });
}

export function getRecentFilesList(): RecentFileEntry[] {
  try {
    const raw = localStorage.getItem(RECENT_META_KEY);
    if (!raw) return [];
    return JSON.parse(raw) as RecentFileEntry[];
  } catch {
    return [];
  }
}

export async function recordRecentFile(name: string, bytes: Uint8Array, kind: '2d' | '3d' | 'pdf' | 'office' | 'archive', id = `${name}__${bytes.length}`): Promise<RecentFileEntry[]> {
  const ext = (name.split('.').pop() || '').toLowerCase();
  const entry: RecentFileEntry = {
    id,
    name,
    ext,
    size: bytes.length,
    openedAt: Date.now(),
    kind,
  };
  const existing = getRecentFilesList().filter((r) => r.id !== id);
  const next = [entry, ...existing].slice(0, 15);
  try {
    localStorage.setItem(RECENT_META_KEY, JSON.stringify(next));
    // Cache files up to 40MB in IndexedDB so background WebView recovery can restore them
    if (bytes.length <= 40 * 1024 * 1024) {
      const db = await openDb();
      await new Promise<void>((resolve, reject) => {
        const tx = db.transaction(STORE_NAME, 'readwrite');
        const store = tx.objectStore(STORE_NAME);
        store.put(bytes, id);
        for (const old of existing.slice(14)) store.delete(old.id);
        tx.oncomplete = () => { db.close(); resolve(); };
        tx.onabort = () => { db.close(); reject(tx.error); };
      });
    }
  } catch (e) {
    console.warn('Recent cache skipped:', e);
  }
  return next;
}

const ACTIVE_SESSION_KEY = 'hnl_active_session_v1';

export interface ActiveSessionMeta {
  id: string;
  name: string;
  kind: '2d' | '3d' | 'pdf' | 'office' | 'archive';
}

export function saveActiveSession(meta: ActiveSessionMeta) {
  try {
    localStorage.setItem(ACTIVE_SESSION_KEY, JSON.stringify(meta));
  } catch {
    // ignore
  }
}

export function getActiveSession(): ActiveSessionMeta | null {
  try {
    const raw = localStorage.getItem(ACTIVE_SESSION_KEY);
    if (!raw) return null;
    const parsed = JSON.parse(raw) as ActiveSessionMeta;
    return parsed && parsed.id && parsed.name ? parsed : null;
  } catch {
    return null;
  }
}

export function clearActiveSession() {
  try {
    localStorage.removeItem(ACTIVE_SESSION_KEY);
  } catch {
    // ignore
  }
}

export async function loadRecentFileBytes(id: string): Promise<Uint8Array | null> {
  try {
    const db = await openDb();
    return await new Promise<Uint8Array | null>((resolve, reject) => {
      const tx = db.transaction(STORE_NAME, 'readonly');
      const req = tx.objectStore(STORE_NAME).get(id);
      req.onsuccess = () => resolve((req.result as Uint8Array) || null);
      req.onerror = () => reject(req.error);
    });
  } catch {
    return null;
  }
}

export async function deleteRecentFile(id: string): Promise<RecentFileEntry[]> {
  const next = getRecentFilesList().filter((r) => r.id !== id);
  localStorage.setItem(RECENT_META_KEY, JSON.stringify(next));
  try {
    const db = await openDb();
    const tx = db.transaction(STORE_NAME, 'readwrite');
    tx.objectStore(STORE_NAME).delete(id);
  } catch {
    // ignore
  }
  return next;
}
