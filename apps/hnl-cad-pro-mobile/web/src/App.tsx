import React, { Suspense, useCallback, useEffect, useRef, useState } from 'react';
import { Loader2, AlertCircle, X } from 'lucide-react';
import {
  clearActiveSession,
  deleteRecentFile,
  getActiveSession,
  getRecentFilesList,
  loadRecentFileBytes,
  RecentFileEntry,
  recordRecentFile,
  registerNativeFileReceiver,
  saveActiveSession,
} from './bridge/androidBridge';
import { parseCadFileOffThread, prewarmCadWorker, terminateCadParserWorker } from './cad2d/cadParserClient';
import type { CadDocument } from './cad2d/types';
import type { Loaded3DModel } from './cad3d/modelLoaders';
import { HomeScreen } from './components/HomeScreen';
import { Lang, STRINGS } from './i18n/strings';

// Lazy-load workspaces & heavy WASM/Three.js/PDF/Office engines on demand for instant lightweight mobile startup
const Cad2DWorkspace = React.lazy(() =>
  import('./components/Cad2DWorkspace').then((m) => ({ default: m.Cad2DWorkspace }))
);
const Viewer3D = React.lazy(() =>
  import('./cad3d/Viewer3D').then((m) => ({ default: m.Viewer3D }))
);
const PdfViewerWorkspace = React.lazy(() =>
  import('./docs/PdfViewerWorkspace').then((m) => ({ default: m.PdfViewerWorkspace }))
);
const OfficeWorkspace = React.lazy(() =>
  import('./docs/OfficeWorkspace').then((m) => ({ default: m.OfficeWorkspace }))
);
const ArchiveWorkspace = React.lazy(() =>
  import('./docs/ArchiveWorkspace').then((m) => ({ default: m.ArchiveWorkspace }))
);

const SUPPORTED_3D_EXTS = new Set(['skp', 'ifc', 'rvt', 'rfa', 'glb', 'gltf', 'obj', 'stl', 'ply', 'dae']);
const SUPPORTED_OFFICE_EXTS = new Set([
  'docx',
  'doc',
  'odt',
  'rtf',
  'xlsx',
  'xls',
  'csv',
  'ods',
  'pptx',
  'odp',
  'txt',
  'md',
  'html',
  'htm',
  'json',
  'xml',
  'log',
]);
const SUPPORTED_ARCHIVE_EXTS = new Set(['zip', 'rar', '7z', 'tar', 'gz', 'tgz', 'bz2', 'xz', 'cab', 'iso', 'jar', 'epub']);

type ActiveScreen =
  | { kind: 'home' }
  | { kind: '2d'; sessionId: number; resumeId?: string; doc: CadDocument }
  | { kind: '3d'; sessionId: number; resumeId?: string; model: Loaded3DModel }
  | { kind: 'pdf'; sessionId: number; resumeId?: string; fileName: string; bytes: Uint8Array }
  | { kind: 'office'; sessionId: number; resumeId?: string; fileName: string; bytes: Uint8Array }
  | { kind: 'archive'; sessionId: number; resumeId?: string; fileName: string; bytes: Uint8Array };

interface LoadingProgress {
  percent: number;
  label: string;
  fileName?: string;
}

export const App: React.FC = () => {
  const [lang, setLang] = useState<Lang>('vi');
  const [screen, setScreen] = useState<ActiveScreen>({ kind: 'home' });
  const [recentFiles, setRecentFiles] = useState<RecentFileEntry[]>(() => getRecentFilesList());
  const [loading, setLoading] = useState<LoadingProgress | null>(null);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);
  const openAbortRef = useRef<AbortController | null>(null);
  const openTokenRef = useRef(0);

  const t = STRINGS[lang];

  // Quietly pre-warm LibreDWG WASM inside the background Web Worker once Home is idle
  useEffect(() => {
    const timer = window.setTimeout(() => {
      if (!document.hidden && openTokenRef.current === 0) prewarmCadWorker();
    }, 1200);
    const releaseIdleParser = () => {
      // Keep the drawing, canvas and camera. Only drop the idle DWG parser/WASM.
      if (!openAbortRef.current) terminateCadParserWorker();
    };
    const onVisibility = () => { if (document.hidden) releaseIdleParser(); };
    document.addEventListener('visibilitychange', onVisibility);
    window.addEventListener('hnl-native-background', releaseIdleParser);
    return () => {
      clearTimeout(timer);
      document.removeEventListener('visibilitychange', onVisibility);
      window.removeEventListener('hnl-native-background', releaseIdleParser);
    };
  }, []);

  const cancelPendingOpen = useCallback(() => {
    openAbortRef.current?.abort();
    openAbortRef.current = null;
    openTokenRef.current++;
    setLoading(null);
  }, []);

  const openBytes = useCallback(
    async (name: string, bytes: Uint8Array, saveToRecent = true, existingId?: string) => {
      openAbortRef.current?.abort();
      const ctrl = new AbortController();
      openAbortRef.current = ctrl;
      const myToken = ++openTokenRef.current;
      const resumeId = existingId || crypto.randomUUID();

      const ext = (name.split('.').pop() || '').toLowerCase();
      setErrorMsg(null);

      const updateProgress = (percent: number, label: string) => {
        if (myToken !== openTokenRef.current || ctrl.signal.aborted) return;
        setLoading({ percent: Math.max(0, Math.min(100, Math.round(percent))), label, fileName: name });
      };

      const saveRecentAsync = (kind: RecentFileEntry['kind']) => {
        saveActiveSession({ id: resumeId, name, kind });
        if (!saveToRecent) return;
        recordRecentFile(name, bytes, kind, resumeId)
          .then(() => setRecentFiles(getRecentFilesList()))
          .catch(() => {});
      };

      try {
        // Archives (ZIP, RAR, 7Z, TAR, GZ, ISO)
        if (SUPPORTED_ARCHIVE_EXTS.has(ext)) {
          updateProgress(100, 'Đang mở tệp nén...');
          setScreen({ kind: 'archive', sessionId: Date.now(), resumeId, fileName: name, bytes });
          saveRecentAsync('archive');
          return;
        }

        // PDF (CAD-optimized progressive viewer + OCG layers + markup)
        if (ext === 'pdf') {
          updateProgress(100, 'Đang mở PDF...');
          setScreen({ kind: 'pdf', sessionId: Date.now(), resumeId, fileName: name, bytes });
          saveRecentAsync('pdf');
          return;
        }

        // Office (Word, Excel, CSV, Text)
        if (SUPPORTED_OFFICE_EXTS.has(ext)) {
          updateProgress(100, 'Đang mở tài liệu...');
          setScreen({ kind: 'office', sessionId: Date.now(), resumeId, fileName: name, bytes });
          saveRecentAsync('office');
          return;
        }

        // 3D & BIM (SKP, IFC, RVT, GLB, OBJ, STL...)
        if (SUPPORTED_3D_EXTS.has(ext)) {
          updateProgress(12, ext === 'skp' ? t.loadingSkp : ext === 'ifc' ? t.loadingIfc : t.loadingFile);
          await new Promise((r) => setTimeout(r, 16));
          const { load3DModelBytes } = await import('./cad3d/modelLoaders');
          const model = await load3DModelBytes(bytes, name, updateProgress);
          if (ctrl.signal.aborted || myToken !== openTokenRef.current) return;
          updateProgress(100, 'Hoàn tất');
          setScreen({ kind: '3d', sessionId: Date.now(), resumeId, model });
          saveRecentAsync('3d');
          return;
        }

        // 2D CAD (DWG / Binary DXF / ASCII DXF) — decoded off main thread in Web Worker!
        const isDwg = ext === 'dwg';
        updateProgress(8, t.loadingFile);
        const doc = await parseCadFileOffThread(bytes, name, {
          forceDwg: isDwg,
          signal: ctrl.signal,
          onProgress: updateProgress,
        });
        if (ctrl.signal.aborted || myToken !== openTokenRef.current) return;
        setScreen({ kind: '2d', sessionId: Date.now(), resumeId, doc });
        // Cache to IndexedDB asynchronously AFTER displaying the drawing so opening feels instant!
        saveRecentAsync('2d');
      } catch (err) {
        if ((err instanceof DOMException && err.name === 'AbortError') || ctrl.signal.aborted) {
          return;
        }
        console.error('Failed opening file:', err);
        setErrorMsg(
          err instanceof Error
            ? err.message
            : `Không thể mở tệp "${name}". Vui lòng kiểm tra định dạng tệp.`
        );
      } finally {
        if (myToken === openTokenRef.current) {
          setLoading(null);
          openAbortRef.current = null;
        }
      }
    },
    [t]
  );

  // Hook Android native file picker & incoming ACTION_VIEW intents + auto-restore last active file if WebView was killed in background
  const restoredOnceRef = useRef(false);
  useEffect(() => {
    let incomingIntentReceived = false;
    const pending = registerNativeFileReceiver(({ name, bytes }) => {
      incomingIntentReceived = true;
      openBytes(name, bytes, true);
    }, () => { incomingIntentReceived = true; });
    incomingIntentReceived ||= pending;

    if (!restoredOnceRef.current) {
      restoredOnceRef.current = true;
      const saved = getActiveSession();
      const rendererCrashed = new URLSearchParams(window.location.search).get('viewer-recovery') === 'crash';
      if (rendererCrashed && saved && !incomingIntentReceived) {
        clearActiveSession();
        setErrorMsg('Trình xem vừa gặp lỗi. Mở lại tệp từ Tệp gần đây khi cần.');
      } else if (saved) {
        window.setTimeout(async () => {
          if (incomingIntentReceived || openTokenRef.current > 0) return;
          const cachedBytes = await loadRecentFileBytes(saved.id);
          if (cachedBytes && !incomingIntentReceived && openTokenRef.current === 0) {
            openBytes(saved.name, cachedBytes, false, saved.id);
          } else if (!cachedBytes && !incomingIntentReceived && openTokenRef.current === 0) {
            clearActiveSession();
            setErrorMsg('Không còn bản lưu cục bộ của tệp đang xem. Hãy mở lại tệp từ máy.');
          }
        }, 120);
      }
    }
  }, [openBytes]);

  const handleBackToHome = useCallback(() => {
    cancelPendingOpen();
    clearActiveSession();
    setScreen({ kind: 'home' });
  }, [cancelPendingOpen]);

  const handleBrowserFilePicked = async (file: File) => {
    const ab = await file.arrayBuffer();
    openBytes(file.name, new Uint8Array(ab), true);
  };

  const handleNewDrawing = async () => {
    cancelPendingOpen();
    clearActiveSession();
    const { createBlankDocument } = await import('./cad2d/samples');
    setScreen({ kind: '2d', sessionId: Date.now(), doc: createBlankDocument() });
  };

  const handleOpenSample = async (sampleId: 'house_dxf' | 'mech_dxf' | 'villa_skp') => {
    cancelPendingOpen();
    clearActiveSession();
    if (sampleId === 'house_dxf') {
      const { createSampleHousePlan } = await import('./cad2d/samples');
      setScreen({ kind: '2d', sessionId: Date.now(), doc: createSampleHousePlan() });
    } else if (sampleId === 'mech_dxf') {
      const { createSampleMechanicalPart } = await import('./cad2d/samples');
      setScreen({ kind: '2d', sessionId: Date.now(), doc: createSampleMechanicalPart() });
    } else if (sampleId === 'villa_skp') {
      setLoading({ percent: 15, label: t.loadingSkp, fileName: 'Nha_Pho_2_Tang_3D.skp' });
      await new Promise((r) => setTimeout(r, 16));
      try {
        const [{ generateSampleSkpBytes }, { load3DModelBytes }] = await Promise.all([
          import('./cad3d/skpLoader'),
          import('./cad3d/modelLoaders'),
        ]);
        const skpBytes = generateSampleSkpBytes();
        const model = await load3DModelBytes(skpBytes, 'Nha_Pho_2_Tang_3D.skp', (percent, label) =>
          setLoading({ percent, label, fileName: 'Nha_Pho_2_Tang_3D.skp' })
        );
        setScreen({ kind: '3d', sessionId: Date.now(), model });
      } catch (err) {
        setErrorMsg(err instanceof Error ? err.message : 'Lỗi tạo mô hình mẫu SketchUp');
      } finally {
        setLoading(null);
      }
    }
  };

  const handleOpenRecent = async (entry: RecentFileEntry) => {
    const bytes = await loadRecentFileBytes(entry.id);
    if (!bytes) {
      setErrorMsg('Không còn bản lưu cục bộ của tệp này. Vui lòng mở lại từ bộ nhớ máy.');
      return;
    }
    openBytes(entry.name, bytes, false, entry.id);
  };

  const handleDeleteRecent = async (id: string) => {
    try {
      setRecentFiles(await deleteRecentFile(id));
    } catch {
      setRecentFiles(getRecentFilesList());
      setErrorMsg('Chưa xóa được bản lưu cục bộ. Vui lòng thử lại.');
    }
  };

  const workspaceFallback = (
    <div className="flex h-full w-full flex-col items-center justify-center bg-[#0d1219] text-slate-200 gap-2.5">
      <Loader2 className="w-8 h-8 text-sky-400 animate-spin" />
      <div className="text-xs font-medium text-slate-400">{t.loadingFile}</div>
    </div>
  );

  return (
    <div className="relative h-full w-full overflow-hidden bg-[#0d1219]">
      {screen.kind === 'home' && (
        <HomeScreen
          lang={lang}
          recentFiles={recentFiles}
          onToggleLang={() => setLang((l) => (l === 'vi' ? 'en' : 'vi'))}
          onFilePicked={handleBrowserFilePicked}
          onNewDrawing={handleNewDrawing}
          onOpenSample={handleOpenSample}
          onOpenRecent={handleOpenRecent}
          onDeleteRecent={handleDeleteRecent}
        />
      )}

      {screen.kind === '2d' && (
        <Suspense fallback={workspaceFallback}>
          <Cad2DWorkspace
            key={screen.sessionId} resumeId={screen.resumeId}
            initialDoc={screen.doc}
            lang={lang}
            onBack={handleBackToHome}
          />
        </Suspense>
      )}

      {screen.kind === '3d' && (
        <Suspense fallback={workspaceFallback}>
          <Viewer3D key={screen.sessionId} resumeId={screen.resumeId} model={screen.model} lang={lang} onBack={handleBackToHome} />
        </Suspense>
      )}

      {screen.kind === 'pdf' && (
        <Suspense fallback={workspaceFallback}>
          <PdfViewerWorkspace
            key={screen.sessionId} resumeId={screen.resumeId}
            fileName={screen.fileName}
            bytes={screen.bytes}
            onBack={handleBackToHome}
          />
        </Suspense>
      )}

      {screen.kind === 'office' && (
        <Suspense fallback={workspaceFallback}>
          <OfficeWorkspace
            key={screen.sessionId} resumeId={screen.resumeId}
            fileName={screen.fileName}
            bytes={screen.bytes}
            onBack={handleBackToHome}
          />
        </Suspense>
      )}

      {screen.kind === 'archive' && (
        <Suspense fallback={workspaceFallback}>
          <ArchiveWorkspace
            key={screen.sessionId} resumeId={screen.resumeId}
            fileName={screen.fileName}
            bytes={screen.bytes}
            onOpenExtractedFile={(extractedName, extractedBytes) => openBytes(extractedName, extractedBytes, true)}
            onBack={handleBackToHome}
          />
        </Suspense>
      )}

      {/* Clean Percentage Progress Overlay */}
      {loading && (
        <div className="fixed inset-0 z-[100] flex items-center justify-center bg-black/80 p-6">
          <div className="w-full max-w-xs rounded-2xl bg-[#141d2b] border border-slate-700/80 p-5 shadow-2xl space-y-3.5 text-center">
            <div className="flex items-center justify-between text-xs">
              <span className="font-semibold text-slate-200 truncate pr-2">{loading.label}</span>
              <span className="font-bold text-sky-400 text-sm tabular-nums shrink-0">{loading.percent}%</span>
            </div>

            <div className="w-full h-2.5 rounded-full bg-slate-800 overflow-hidden">
              <div
                className="h-full rounded-full bg-gradient-to-r from-sky-500 to-cyan-400 transition-[width] duration-150 ease-out"
                style={{ width: `${Math.max(4, loading.percent)}%` }}
              />
            </div>

            {loading.fileName && (
              <div className="text-[11px] text-slate-400 truncate">{loading.fileName}</div>
            )}

            <button
              type="button"
              onClick={cancelPendingOpen}
              className="inline-flex items-center gap-1.5 px-4 py-1.5 rounded-xl bg-slate-800/90 border border-slate-700 text-xs font-semibold text-slate-300 active:bg-slate-700"
            >
              <X className="w-3.5 h-3.5" /> {t.cancel}
            </button>
          </div>
        </div>
      )}

      {/* Error alert modal */}
      {errorMsg && (
        <div className="fixed inset-0 z-[100] flex items-center justify-center bg-black/75 p-4">
          <div className="w-full max-w-sm rounded-2xl bg-[#161f2c] border border-rose-500/40 p-4 space-y-3 shadow-2xl">
            <div className="flex items-center gap-2 text-rose-400 font-semibold text-sm">
              <AlertCircle className="w-5 h-5 shrink-0" />
              <span>Không thể mở tệp</span>
            </div>
            <p className="text-xs text-slate-300 leading-relaxed">{errorMsg}</p>
            <button
              onClick={() => setErrorMsg(null)}
              className="w-full py-2 rounded-xl bg-slate-800 text-slate-100 text-xs font-semibold"
            >
              Đóng
            </button>
          </div>
        </div>
      )}
    </div>
  );
};

export default App;
