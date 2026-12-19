import React, { useEffect, useMemo, useState } from 'react';
import {
  Archive,
  ArrowLeft,
  ChevronRight,
  Download,
  ExternalLink,
  File,
  FileSpreadsheet,
  FileText,
  Folder,
  Image as ImageIcon,
  Layers,
  Lock,
  Search,
} from 'lucide-react';
import unrarWasmUrl from 'node-unrar-js/esm/js/unrar.wasm?url';
import sevenZipWasmUrl from '7z-wasm/7zz.wasm?url';
import { notifyUser, registerAndroidBackHandler, saveOrDownloadFile } from '../bridge/androidBridge';

interface ArchiveWorkspaceProps {
  fileName: string;
  bytes: Uint8Array;
  onOpenExtractedFile: (name: string, fileBytes: Uint8Array) => void;
  onBack: () => void;
}

interface ArchiveEntry {
  path: string;
  name: string;
  dir: string;
  size: number;
  isDir: boolean;
  getBytes: () => Promise<Uint8Array>;
}

function formatSize(b: number): string {
  if (b < 1024) return `${b} B`;
  if (b < 1024 * 1024) return `${(b / 1024).toFixed(1)} KB`;
  return `${(b / (1024 * 1024)).toFixed(2)} MB`;
}

function guessMime(name: string): string {
  const ext = (name.split('.').pop() || '').toLowerCase();
  if (ext === 'pdf') return 'application/pdf';
  if (ext === 'png') return 'image/png';
  if (ext === 'jpg' || ext === 'jpeg') return 'image/jpeg';
  if (ext === 'docx') return 'application/vnd.openxmlformats-officedocument.wordprocessingml.document';
  if (ext === 'xlsx') return 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet';
  if (ext === 'txt' || ext === 'csv') return 'text/plain;charset=utf-8';
  return 'application/octet-stream';
}

function fileIcon(name: string) {
  const ext = (name.split('.').pop() || '').toLowerCase();
  if (['dwg', 'dxf', 'skp', 'ifc', 'glb', 'obj', 'stl'].includes(ext)) {
    return <Layers className="w-4 h-4 text-sky-400 shrink-0" />;
  }
  if (['xlsx', 'xls', 'csv', 'ods'].includes(ext)) {
    return <FileSpreadsheet className="w-4 h-4 text-emerald-400 shrink-0" />;
  }
  if (['pdf', 'docx', 'doc', 'odt', 'pptx', 'odp', 'rtf', 'txt', 'md'].includes(ext)) {
    return <FileText className="w-4 h-4 text-amber-400 shrink-0" />;
  }
  if (['png', 'jpg', 'jpeg', 'webp', 'gif', 'bmp', 'svg'].includes(ext)) {
    return <ImageIcon className="w-4 h-4 text-pink-400 shrink-0" />;
  }
  if (['zip', 'rar', '7z', 'tar', 'gz', 'tgz'].includes(ext)) {
    return <Archive className="w-4 h-4 text-violet-400 shrink-0" />;
  }
  return <File className="w-4 h-4 text-slate-400 shrink-0" />;
}

export const ArchiveWorkspace: React.FC<ArchiveWorkspaceProps> = ({
  fileName,
  bytes,
  onOpenExtractedFile,
  onBack,
}) => {
  const ext = (fileName.split('.').pop() || '').toLowerCase();
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [needsPassword, setNeedsPassword] = useState(false);
  const [password, setPassword] = useState('');
  const [attempt, setAttempt] = useState(0);
  const [entries, setEntries] = useState<ArchiveEntry[]>([]);
  const [currentDir, setCurrentDir] = useState('');
  const [searchQuery, setSearchQuery] = useState('');
  const [previewImg, setPreviewImg] = useState<{ name: string; url: string } | null>(null);

  useEffect(() => {
    return registerAndroidBackHandler(() => {
      if (previewImg) {
        URL.revokeObjectURL(previewImg.url);
        setPreviewImg(null);
        return true;
      }
      if (currentDir) {
        const parts = currentDir.split('/').filter(Boolean);
        parts.pop();
        setCurrentDir(parts.join('/'));
        return true;
      }
      onBack();
      return true;
    });
  }, [previewImg, currentDir, onBack]);

  useEffect(() => {
    let cancelled = false;
    (async () => {
      try {
        setLoading(true);
        setError(null);
        setNeedsPassword(false);

        const list: ArchiveEntry[] = [];

        if (ext === 'zip' || ext === 'jar' || ext === 'apk' || ext === 'epub') {
          const JSZip = (await import('jszip')).default;
          const zip = await JSZip.loadAsync(bytes);
          for (const [rawPath, zObj] of Object.entries(zip.files)) {
            const clean = rawPath.replace(/^\/+|\/+$/g, '');
            if (!clean) continue;
            const parts = clean.split('/');
            const name = parts[parts.length - 1];
            const dir = parts.slice(0, -1).join('/');
            // eslint-disable-next-line @typescript-eslint/no-explicit-any
            const size = (zObj as any)?._data?.uncompressedSize || 0;
            list.push({
              path: clean,
              name,
              dir,
              size,
              isDir: zObj.dir,
              getBytes: async () => await zObj.async('uint8array'),
            });
          }
        } else if (ext === 'rar') {
          const { createExtractorFromData } = await import('node-unrar-js');
          const wasmResp = await fetch(unrarWasmUrl);
          const wasmBinary = await wasmResp.arrayBuffer();
          const dataAb = bytes.buffer.slice(bytes.byteOffset, bytes.byteOffset + bytes.byteLength) as ArrayBuffer;
          const extractor = await createExtractorFromData({
            wasmBinary,
            data: dataAb,
            password: password || undefined,
          });
          const extracted = extractor.extract();
          for (const f of extracted.files) {
            const clean = f.fileHeader.name.replace(/\\/g, '/').replace(/^\/+|\/+$/g, '');
            if (!clean) continue;
            const parts = clean.split('/');
            const name = parts[parts.length - 1];
            const dir = parts.slice(0, -1).join('/');
            const isDir = f.fileHeader.flags.directory;
            const data = f.extraction ? new Uint8Array(f.extraction) : new Uint8Array(0);
            list.push({
              path: clean,
              name,
              dir,
              size: f.fileHeader.unpSize || data.length,
              isDir,
              getBytes: async () => data,
            });
          }
        } else {
          // 7z, tar, gz, tgz, bz2, xz, cab, iso via official 7z-wasm
          const SevenZipMod = await import('7z-wasm');
          // eslint-disable-next-line @typescript-eslint/no-explicit-any
          const SevenZipFactory = (SevenZipMod as any).default || SevenZipMod;
          const sz = await SevenZipFactory({
            locateFile: () => sevenZipWasmUrl,
            print: () => {},
            printErr: () => {},
          });
          const FS = sz.FS;
          try {
            FS.mkdir('/in');
          } catch {
            // exists
          }
          try {
            FS.mkdir('/out');
          } catch {
            // exists
          }
          const inPath = `/in/archive.${ext || '7z'}`;
          FS.writeFile(inPath, bytes);
          const args = ['x', inPath, '-o/out', '-y'];
          if (password) args.push(`-p${password}`);
          const exitCode = sz.callMain(args);
          if (exitCode !== 0) {
            throw new Error('Mật khẩu không đúng hoặc tệp nén không hợp lệ.');
          }

          const walk = (fsDir: string, relDir: string) => {
            const names: string[] = FS.readdir(fsDir);
            for (const n of names) {
              if (n === '.' || n === '..') continue;
              const full = `${fsDir}/${n}`;
              const rel = relDir ? `${relDir}/${n}` : n;
              const stat = FS.stat(full);
              const isDir = FS.isDir(stat.mode);
              if (isDir) {
                list.push({
                  path: rel,
                  name: n,
                  dir: relDir,
                  size: 0,
                  isDir: true,
                  getBytes: async () => new Uint8Array(0),
                });
                walk(full, rel);
              } else {
                const fileBytes = new Uint8Array(FS.readFile(full));
                list.push({
                  path: rel,
                  name: n,
                  dir: relDir,
                  size: fileBytes.length,
                  isDir: false,
                  getBytes: async () => fileBytes,
                });
              }
            }
          };
          walk('/out', '');
        }

        if (!cancelled) {
          setEntries(list);
          setLoading(false);
        }
      } catch (err) {
        if (!cancelled) {
          const msg = err instanceof Error ? err.message : String(err);
          if (/password|encrypt|mật khẩu/i.test(msg)) {
            setNeedsPassword(true);
          }
          setError(msg || `Không thể giải nén tệp "${fileName}"`);
          setLoading(false);
        }
      }
    })();

    return () => {
      cancelled = true;
    };
  }, [bytes, ext, fileName, attempt, password]);

  // Compute visible items for current folder (or flat search results)
  const visibleItems = useMemo(() => {
    const q = searchQuery.trim().toLowerCase();
    if (q) {
      return entries.filter((e) => !e.isDir && e.path.toLowerCase().includes(q));
    }
    const foldersMap = new Map<string, ArchiveEntry>();
    const files: ArchiveEntry[] = [];
    const prefix = currentDir ? `${currentDir}/` : '';

    for (const e of entries) {
      if (prefix && !e.path.startsWith(prefix)) continue;
      const rest = prefix ? e.path.slice(prefix.length) : e.path;
      if (!rest) continue;
      const slash = rest.indexOf('/');
      if (slash >= 0) {
        const subName = rest.slice(0, slash);
        const subPath = prefix + subName;
        if (!foldersMap.has(subPath)) {
          foldersMap.set(subPath, {
            path: subPath,
            name: subName,
            dir: currentDir,
            size: 0,
            isDir: true,
            getBytes: async () => new Uint8Array(0),
          });
        }
      } else if (e.isDir) {
        if (!foldersMap.has(e.path)) foldersMap.set(e.path, e);
      } else {
        files.push(e);
      }
    }

    const dirs = Array.from(foldersMap.values()).sort((a, b) => a.name.localeCompare(b.name));
    files.sort((a, b) => a.name.localeCompare(b.name));
    return [...dirs, ...files];
  }, [entries, currentDir, searchQuery]);

  const totalFileCount = useMemo(() => entries.filter((e) => !e.isDir).length, [entries]);

  const handleOpenItem = async (item: ArchiveEntry) => {
    if (item.isDir) {
      setCurrentDir(item.path);
      return;
    }
    try {
      const data = await item.getBytes();
      const itemExt = (item.name.split('.').pop() || '').toLowerCase();
      if (['png', 'jpg', 'jpeg', 'webp', 'gif', 'bmp', 'svg'].includes(itemExt)) {
        const ab = data.buffer.slice(data.byteOffset, data.byteOffset + data.byteLength) as ArrayBuffer;
        const url = URL.createObjectURL(new Blob([ab], { type: guessMime(item.name) }));
        setPreviewImg({ name: item.name, url });
        return;
      }
      onOpenExtractedFile(item.name, data);
    } catch (err) {
      notifyUser(err instanceof Error ? err.message : 'Không thể đọc tệp trong gói nén');
    }
  };

  const handleExtractItem = async (item: ArchiveEntry) => {
    try {
      const data = await item.getBytes();
      saveOrDownloadFile(item.name, data, guessMime(item.name));
      notifyUser(`Đã giải nén ${item.name}`);
    } catch (err) {
      notifyUser(err instanceof Error ? err.message : 'Lỗi giải nén tệp');
    }
  };

  const breadcrumbs = currentDir ? currentDir.split('/').filter(Boolean) : [];

  return (
    <div className="flex flex-col h-full w-full bg-[#0d1219] text-slate-100 safe-top safe-bottom">
      <header className="h-12 px-2 bg-[#141d2b] border-b border-slate-800 flex items-center justify-between gap-2 shrink-0">
        <div className="flex items-center gap-1.5 min-w-0">
          <button
            onClick={onBack}
            className="w-9 h-9 rounded-xl bg-slate-800/80 flex items-center justify-center text-slate-200 active:bg-slate-700 shrink-0"
          >
            <ArrowLeft className="w-4 h-4" />
          </button>
          <div className="min-w-0">
            <div className="text-xs font-bold truncate flex items-center gap-1.5">
              <Archive className="w-3.5 h-3.5 text-violet-400 shrink-0" />
              <span className="truncate">{fileName}</span>
            </div>
            <div className="text-[10px] text-slate-400">
              Tệp nén .{ext.toUpperCase()} · {totalFileCount} tệp
            </div>
          </div>
        </div>
      </header>

      {/* Search + Breadcrumbs */}
      <div className="px-3 py-2 bg-[#101824] border-b border-slate-800 space-y-2 shrink-0">
        <div className="flex items-center gap-2 px-2.5 py-1.5 rounded-xl bg-slate-900 border border-slate-800">
          <Search className="w-3.5 h-3.5 text-slate-500 shrink-0" />
          <input
            value={searchQuery}
            onChange={(e) => setSearchQuery(e.target.value)}
            placeholder="Tìm tệp bên trong gói nén..."
            className="flex-1 bg-transparent text-xs text-slate-100 outline-none"
          />
        </div>

        {breadcrumbs.length > 0 && !searchQuery && (
          <div className="flex items-center gap-1 text-[11px] text-slate-400 overflow-x-auto no-scrollbar">
            <button onClick={() => setCurrentDir('')} className="text-sky-400 font-semibold shrink-0">
              Gốc
            </button>
            {breadcrumbs.map((part, i) => (
              <React.Fragment key={part + i}>
                <ChevronRight className="w-3 h-3 shrink-0" />
                <button
                  onClick={() => setCurrentDir(breadcrumbs.slice(0, i + 1).join('/'))}
                  className="text-slate-200 truncate max-w-[140px] shrink-0"
                >
                  {part}
                </button>
              </React.Fragment>
            ))}
          </div>
        )}
      </div>

      {/* Content List */}
      <div className="flex-1 overflow-y-auto p-2.5 space-y-1.5">
        {loading ? (
          <div className="h-full flex items-center justify-center text-xs text-slate-400">
            Đang đọc danh sách tệp nén...
          </div>
        ) : needsPassword ? (
          <div className="max-w-xs mx-auto mt-10 p-4 rounded-2xl bg-[#161f2c] border border-slate-700 space-y-3">
            <div className="flex items-center gap-2 text-xs font-bold text-amber-300">
              <Lock className="w-4 h-4" /> Tệp nén có mật khẩu
            </div>
            <input
              type="password"
              value={password}
              onChange={(e) => setPassword(e.target.value)}
              placeholder="Nhập mật khẩu giải nén..."
              className="w-full px-3 py-2 rounded-xl bg-slate-900 border border-slate-700 text-xs text-white outline-none focus:border-sky-500"
            />
            <button
              onClick={() => setAttempt((a) => a + 1)}
              className="w-full py-2 rounded-xl bg-sky-600 text-white text-xs font-semibold"
            >
              Mở khóa
            </button>
          </div>
        ) : error ? (
          <div className="p-6 text-center text-xs text-rose-400">{error}</div>
        ) : visibleItems.length === 0 ? (
          <div className="p-8 text-center text-xs text-slate-500">Không có tệp nào trong thư mục này.</div>
        ) : (
          visibleItems.map((item) => (
            <div
              key={item.path}
              className="flex items-center gap-2.5 p-2.5 rounded-xl bg-[#141c27] border border-slate-800/80"
            >
              <button
                onClick={() => handleOpenItem(item)}
                className="flex-1 min-w-0 flex items-center gap-2.5 text-left"
              >
                {item.isDir ? (
                  <Folder className="w-5 h-5 text-amber-400 shrink-0" />
                ) : (
                  fileIcon(item.name)
                )}
                <div className="min-w-0 flex-1">
                  <div className="text-xs font-semibold text-slate-100 truncate">{item.name}</div>
                  <div className="text-[10px] text-slate-400 truncate">
                    {item.isDir ? 'Thư mục' : `${formatSize(item.size)}${searchQuery ? ` · ${item.dir}` : ''}`}
                  </div>
                </div>
              </button>

              {!item.isDir && (
                <div className="flex items-center gap-1 shrink-0">
                  <button
                    onClick={() => handleOpenItem(item)}
                    className="px-2 py-1.5 rounded-lg bg-sky-600/25 border border-sky-500/40 text-sky-300 text-[10px] font-semibold flex items-center gap-1"
                    title="Mở xem trực tiếp"
                  >
                    <ExternalLink className="w-3 h-3" /> Mở
                  </button>
                  <button
                    onClick={() => handleExtractItem(item)}
                    className="w-7 h-7 rounded-lg bg-slate-800 text-slate-300 flex items-center justify-center"
                    title="Giải nén lưu về máy"
                  >
                    <Download className="w-3.5 h-3.5" />
                  </button>
                </div>
              )}
            </div>
          ))
        )}
      </div>

      {/* Quick Image Preview Modal */}
      {previewImg && (
        <div
          onClick={() => {
            URL.revokeObjectURL(previewImg.url);
            setPreviewImg(null);
          }}
          className="fixed inset-0 z-50 bg-black/90 flex flex-col items-center justify-center p-4 gap-3"
        >
          <div className="text-xs font-semibold text-slate-200">{previewImg.name}</div>
          <img src={previewImg.url} alt={previewImg.name} className="max-w-full max-h-[80vh] object-contain rounded-lg" />
          <div className="text-[11px] text-slate-400">Chạm bất kỳ đâu để đóng</div>
        </div>
      )}
    </div>
  );
};
