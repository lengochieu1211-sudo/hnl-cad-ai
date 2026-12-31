import React, { Suspense, useCallback, useEffect, useRef, useState } from 'react';
import { Loader2, AlertCircle, X } from 'lucide-react';
import {
  clearActiveSession,
  cancelNativeFileTransfer,
  deleteRecentFile,
  getActiveSession,
  getRecentFilesList,
  loadRecentFileBytes,
  RecentFileEntry,
  recordRecentFile,
  registerNativeFileReceiver,
  saveActiveSession,
} from './bridge/androidBridge';
import { OpenRequestGate, type OpenTicket } from './bridge/openRequestGate';
import { parseCadFileOffThread, prewarmCadWorker, terminateCadParserWorker } from './cad2d/cadParserClient';
import type { CadDocument } from './cad2d/types';
import type { Loaded3DModel } from './cad3d/modelLoaders';
import { HomeScreen } from './components/HomeScreen';
import { inspectImage, isRasterImage, isOtherImage, IMAGE_MAX_BYTES, type ImageInfo } from './docs/imageFile';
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
const ImageWorkspace = React.lazy(() => import('./docs/ImageWorkspace').then(m=>({default:m.ImageWorkspace})));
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
  | { kind: 'image'; sessionId: number; resumeId?: string; fileName: string; bytes: Uint8Array; info: ImageInfo; saveToRecent:boolean }
  | { kind: 'archive'; sessionId: number; resumeId?: string; fileName: string; bytes: Uint8Array };

interface LoadingProgress {
  percent: number;
  label: string;
  fileName?: string;
}

export const App: React.FC = () => {
  const [lang, setLang] = useState<Lang>('vi');
  const [screen, setScreen] = useState<ActiveScreen>({ kind: 'home' });
  const screenRef = useRef(screen);
  screenRef.current = screen;
  const [recentFiles, setRecentFiles] = useState<RecentFileEntry[]>(() => getRecentFilesList());
  const [loading, setLoading] = useState<LoadingProgress | null>(null);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);
  const openGate = useRef(new OpenRequestGate()).current;

  const t = STRINGS[lang];

  // Quietly pre-warm LibreDWG WASM inside the background Web Worker once Home is idle
  useEffect(() => {
    const timer = window.setTimeout(() => {
      if (!document.hidden && !openGate.hasStarted) prewarmCadWorker();
    }, 1200);
    const releaseIdleParser = () => {
      // Keep the drawing, canvas and camera. Only drop the idle DWG parser/WASM.
      if (!openGate.busy) terminateCadParserWorker();
    };
    const onVisibility = () => { if (document.hidden) releaseIdleParser(); };
    document.addEventListener('visibilitychange', onVisibility);
    window.addEventListener('hnl-native-background', releaseIdleParser);
    return () => {
      clearTimeout(timer);
      document.removeEventListener('visibilitychange', onVisibility);
      window.removeEventListener('hnl-native-background', releaseIdleParser);
    };
  }, [openGate]);

  const cancelPendingOpen = useCallback(() => {
    cancelNativeFileTransfer();
    openGate.cancel();
    setLoading(null);
  }, [openGate]);

  const beginPendingOpen = useCallback((name: string, label = 'Đang đọc tệp...') => {
    cancelNativeFileTransfer();
    const ticket = openGate.begin();
    setErrorMsg(null);
    setLoading({ percent: 5, label, fileName: name });
    return ticket;
  }, [openGate]);

  const finishPendingOpen = useCallback((ticket: OpenTicket) => {
    if (openGate.finish(ticket)) setLoading(null);
  }, [openGate]);

  const failPendingOpen = useCallback((ticket: OpenTicket, message: string) => {
    if (!openGate.isCurrent(ticket)) return;
    setErrorMsg(message);
    finishPendingOpen(ticket);
  }, [openGate, finishPendingOpen]);

  const openBytes = useCallback(
    async (ticket: OpenTicket, name: string, bytes: Uint8Array, saveToRecent = true, existingId?: string) => {
      if (!openGate.isCurrent(ticket)) return;
      const mySignal = ticket.signal;
      const resumeId = existingId || crypto.randomUUID();

      const ext = (name.split('.').pop() || '').toLowerCase();
      setErrorMsg(null);

      const updateProgress = (percent: number, label: string) => {
        if (!openGate.isCurrent(ticket)) return;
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
        if (isRasterImage(name)) {
          const info = inspectImage(name, bytes);
          updateProgress(100, 'Đang mở hình ảnh...');
          clearActiveSession();
          setScreen({kind:'image',sessionId:ticket.generation,resumeId,fileName:name,bytes,info,saveToRecent});
          return;
        }
        if (isOtherImage(name)) throw new Error('Định dạng ảnh này chưa được hỗ trợ. Vui lòng chuyển sang PNG hoặc JPG.');
        // Archives (ZIP, RAR, 7Z, TAR, GZ, ISO)
        if (SUPPORTED_ARCHIVE_EXTS.has(ext)) {
          updateProgress(100, 'Đang mở tệp nén...');
          setScreen({ kind: 'archive', sessionId: ticket.generation, resumeId, fileName: name, bytes });
          saveRecentAsync('archive');
          return;
        }

        // PDF (CAD-optimized progressive viewer + OCG layers + markup)
        if (ext === 'pdf') {
          updateProgress(100, 'Đang mở PDF...');
          setScreen({ kind: 'pdf', sessionId: ticket.generation, resumeId, fileName: name, bytes });
          saveRecentAsync('pdf');
          return;
        }

        // Office (Word, Excel, CSV, Text)
        if (SUPPORTED_OFFICE_EXTS.has(ext)) {
          updateProgress(100, 'Đang mở tài liệu...');
          setScreen({ kind: 'office', sessionId: ticket.generation, resumeId, fileName: name, bytes });
          saveRecentAsync('office');
          return;
        }

        // 3D & BIM (SKP, IFC, RVT, GLB, OBJ, STL...)
        if (SUPPORTED_3D_EXTS.has(ext)) {
          updateProgress(12, ext === 'skp' ? t.loadingSkp : ext === 'ifc' ? t.loadingIfc : t.loadingFile);
          await new Promise((r) => setTimeout(r, 16));
          const { load3DModelBytes } = await import('./cad3d/modelLoaders');
          if (!openGate.isCurrent(ticket)) return;
          const model = await load3DModelBytes(bytes, name, updateProgress);
          if (!openGate.isCurrent(ticket)) return;
          updateProgress(100, 'Hoàn tất');
          setScreen({ kind: '3d', sessionId: ticket.generation, resumeId, model });
          saveRecentAsync('3d');
          return;
        }

        // 2D CAD (DWG / Binary DXF / ASCII DXF) — decoded off main thread in Web Worker!
        const isDwg = ext === 'dwg';
        updateProgress(8, t.loadingFile);
        const doc = await parseCadFileOffThread(bytes, name, {
          forceDwg: isDwg,
          signal: mySignal,
          onProgress: updateProgress,
        });
        if (!openGate.isCurrent(ticket)) return;
        setScreen({ kind: '2d', sessionId: ticket.generation, resumeId, doc });
        // Cache to IndexedDB asynchronously AFTER displaying the drawing so opening feels instant!
        saveRecentAsync('2d');
      } catch (err) {
        if (!openGate.isCurrent(ticket) || (err instanceof DOMException && err.name === 'AbortError')) {
          return;
        }
        console.error('Failed opening file:', err);
        setErrorMsg(
          err instanceof Error
            ? err.message
            : `Không thể mở tệp "${name}". Vui lòng kiểm tra định dạng tệp.`
        );
      } finally {
        finishPendingOpen(ticket);
      }
    },
    [t, openGate, finishPendingOpen]
  );

  // Hook Android native file picker & incoming ACTION_VIEW intents + auto-restore last active file if WebView was killed in background
  const restoredOnceRef = useRef(false);
  useEffect(() => {
    let incomingIntentReceived = false;
    const pending = registerNativeFileReceiver<OpenTicket>(
      ({ name, bytes }, ticket) => openBytes(ticket, name, bytes, true),
      (name) => { incomingIntentReceived = true; return beginPendingOpen(name); },
      (name, ticket, message) => failPendingOpen(ticket, message||`Không thể nạp tệp "${name}".`),
    );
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
          if (incomingIntentReceived || openGate.hasStarted) return;
          const ticket = beginPendingOpen(saved.name, 'Đang khôi phục phiên xem...');
          const cachedBytes = await loadRecentFileBytes(saved.id);
          if (!openGate.isCurrent(ticket)) return;
          if (cachedBytes) openBytes(ticket, saved.name, cachedBytes, false, saved.id);
          else {
            clearActiveSession();
            failPendingOpen(ticket, 'Không còn bản lưu cục bộ của tệp đang xem. Hãy mở lại tệp từ máy.');
          }
        }, 120);
      }
    }
  }, [openBytes, beginPendingOpen, failPendingOpen, openGate]);

  const handleBackToHome = useCallback(() => {
    cancelPendingOpen();
    clearActiveSession();
    setScreen({ kind: 'home' });
  }, [cancelPendingOpen]);

  const handleBrowserFilePicked = async (file: File) => {
    const ticket = beginPendingOpen(file.name);
    try {
      if(isRasterImage(file.name)&&file.size>IMAGE_MAX_BYTES){failPendingOpen(ticket,'Ảnh vượt giới hạn 40 MB.');return;}
      const ab = await file.arrayBuffer();
      if (openGate.isCurrent(ticket)) openBytes(ticket, file.name, new Uint8Array(ab), true);
    } catch { failPendingOpen(ticket, 'Không thể đọc tệp đã chọn.'); }
  };

  const handleNewDrawing = async () => {
    const ticket = beginPendingOpen('Bản vẽ mới', 'Đang tạo bản vẽ...');
    try {
      const { createBlankDocument } = await import('./cad2d/samples');
      if (!openGate.isCurrent(ticket)) return;
      clearActiveSession();
      setScreen({ kind: '2d', sessionId: ticket.generation, doc: createBlankDocument() });
    } catch (err) { failPendingOpen(ticket, err instanceof Error ? err.message : 'Không thể tạo bản vẽ.'); }
    finally { finishPendingOpen(ticket); }
  };

  const handleOpenSample = async (sampleId: 'house_dxf' | 'mech_dxf' | 'villa_skp') => {
    const ticket = beginPendingOpen(sampleId === 'villa_skp' ? 'Nha_Pho_2_Tang_3D.skp' : 'Bản vẽ mẫu');
    try {
      if (sampleId === 'villa_skp') {
        const [{ generateSampleSkpBytes }, { load3DModelBytes }] = await Promise.all([
          import('./cad3d/skpLoader'), import('./cad3d/modelLoaders'),
        ]);
        if (!openGate.isCurrent(ticket)) return;
        const model = await load3DModelBytes(generateSampleSkpBytes(), 'Nha_Pho_2_Tang_3D.skp', (percent, label) => {
          if (openGate.isCurrent(ticket)) setLoading({ percent, label, fileName: 'Nha_Pho_2_Tang_3D.skp' });
        });
        if (!openGate.isCurrent(ticket)) return;
        clearActiveSession();
        setScreen({ kind: '3d', sessionId: ticket.generation, model });
      } else {
        const { createSampleHousePlan, createSampleMechanicalPart } = await import('./cad2d/samples');
        if (!openGate.isCurrent(ticket)) return;
        clearActiveSession();
        setScreen({ kind: '2d', sessionId: ticket.generation, doc: sampleId === 'house_dxf' ? createSampleHousePlan() : createSampleMechanicalPart() });
      }
    } catch (err) { failPendingOpen(ticket, err instanceof Error ? err.message : 'Lỗi tạo bản vẽ mẫu.'); }
    finally { finishPendingOpen(ticket); }
  };

  const handleOpenRecent = async (entry: RecentFileEntry) => {
    const ticket = beginPendingOpen(entry.name);
    const bytes = await loadRecentFileBytes(entry.id);
    if (!openGate.isCurrent(ticket)) return;
    if (!bytes) {
      failPendingOpen(ticket, 'Không còn bản lưu cục bộ của tệp này. Vui lòng mở lại từ bộ nhớ máy.');
      return;
    }
    openBytes(ticket, entry.name, bytes, false, entry.id);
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

      {screen.kind === 'image' && (
        <Suspense fallback={workspaceFallback}><ImageWorkspace key={screen.sessionId} resumeId={screen.resumeId} fileName={screen.fileName} bytes={screen.bytes} info={screen.info} onBack={handleBackToHome} onDecoded={()=>{
          if(screenRef.current!==screen||openGate.busy||!screen.resumeId)return;
          saveActiveSession({id:screen.resumeId,name:screen.fileName,kind:'image'});
          if(screen.saveToRecent)recordRecentFile(screen.fileName,screen.bytes,'image',screen.resumeId)
            .then(()=>setRecentFiles(getRecentFilesList())).catch(()=>{});
        }}/></Suspense>
      )}

      {screen.kind === 'archive' && (
        <Suspense fallback={workspaceFallback}>
          <ArchiveWorkspace
            key={screen.sessionId} resumeId={screen.resumeId}
            fileName={screen.fileName}
            bytes={screen.bytes}
            onOpenExtractedFile={(extractedName, extractedBytes) => {
              if (screenRef.current !== screen || openGate.busy) return;
              openBytes(beginPendingOpen(extractedName), extractedName, extractedBytes, true);
            }}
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
