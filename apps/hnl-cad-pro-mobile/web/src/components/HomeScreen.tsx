import React, { useRef } from 'react';
import {
  Box,
  ChevronRight,
  Clock,
  Compass,
  FolderOpen,
  Globe,
  Layers,
  Plus,
  Ruler,
  Trash2,
} from 'lucide-react';
import { RecentFileEntry, triggerNativeFileOpen } from '../bridge/androidBridge';
import { Lang, STRINGS } from '../i18n/strings';

declare const __CAD_BUILD__: { version: string; versionCode: string; builtAt: string | null };

interface HomeScreenProps {
  lang: Lang;
  recentFiles: RecentFileEntry[];
  onToggleLang: () => void;
  onFilePicked: (file: File) => void;
  onNewDrawing: () => void;
  onOpenSample: (sampleId: 'house_dxf' | 'mech_dxf' | 'villa_skp') => void;
  onOpenRecent: (entry: RecentFileEntry) => void;
  onDeleteRecent: (id: string) => void;
}

const HOME_COPY = {
  vi: {
    sampleHeading: 'Bản vẽ mẫu',
    samples: [
      ['Nhà phố 5×14 m', 'Mặt bằng kiến trúc'],
      ['Mặt bích Ø160', 'Chi tiết cơ khí'],
      ['Nhà phố 2 tầng', 'Mô hình SketchUp'],
    ],
    about: 'Giới thiệu',
    version: 'Phiên bản',
    builtAt: 'Thời điểm build',
    devBuild: 'Đang chạy DEV',
    modules: 'Thư viện đọc tệp: LibreDWG, OpenSKP và WebIFC.',
    openHint: 'CAD, PDF, Office, ảnh, tệp nén',
    newHint: 'Vẽ 2D, đo và xuất DXF',
  },
  en: {
    sampleHeading: 'Sample files',
    samples: [
      ['Townhouse 5×14 m', 'Architectural plan'],
      ['Flange Ø160', 'Mechanical detail'],
      ['Two-storey townhouse', 'SketchUp model'],
    ],
    about: 'About',
    version: 'Version',
    builtAt: 'Built at',
    devBuild: 'Development server',
    modules: 'File readers: LibreDWG, OpenSKP, and WebIFC.',
    openHint: 'CAD, PDF, Office, images, archives',
    newHint: 'Draw, measure, export DXF',
  },
} as const;

const FORMAT_PILLS = [
  { ext: 'DWG / DXF', color: 'bg-sky-500/15 text-sky-300 border-sky-500/30', desc: 'AutoCAD 2D' },
  { ext: 'SKP / IFC', color: 'bg-rose-500/15 text-rose-300 border-rose-500/30', desc: 'SketchUp · BIM 3D' },
  { ext: 'PDF', color: 'bg-red-500/15 text-red-300 border-red-500/30', desc: 'CAD PDF · Layer' },
  { ext: 'OFFICE / ODF', color: 'bg-indigo-500/15 text-indigo-300 border-indigo-500/30', desc: 'Word · Excel · PPT · ODT' },
  { ext: 'JPG / PNG / WEBP', color: 'bg-pink-500/15 text-pink-300 border-pink-500/30', desc: 'Ảnh · GIF · BMP' },
  { ext: 'ZIP / RAR / 7Z', color: 'bg-violet-500/15 text-violet-300 border-violet-500/30', desc: 'Giải nén & Mở' },
];

function formatSize(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(2)} MB`;
}

export const HomeScreen: React.FC<HomeScreenProps> = ({
  lang,
  recentFiles,
  onToggleLang,
  onFilePicked,
  onNewDrawing,
  onOpenSample,
  onOpenRecent,
  onDeleteRecent,
}) => {
  const t = STRINGS[lang];
  const copy = HOME_COPY[lang];
  const build = __CAD_BUILD__;
  const version = window.AndroidBridge?.getAppVersionName?.() || build.version;
  const buildTime = build.builtAt ? new Intl.DateTimeFormat(lang === 'vi' ? 'vi-VN' : 'en-GB', {
    dateStyle: 'short', timeStyle: 'medium', timeZone: 'Asia/Ho_Chi_Minh',
  }).format(new Date(build.builtAt)) : null;
  const fileInputRef = useRef<HTMLInputElement | null>(null);

  return (
    <div className="flex flex-col h-full w-full bg-[#0d1219] text-slate-100 safe-top safe-bottom">
      {/* Hidden browser fallback file input */}
      <input
        ref={fileInputRef}
        type="file"
        accept=".dwg,.dxf,.skp,.ifc,.rvt,.rfa,.glb,.gltf,.obj,.stl,.ply,.dae,.pdf,.docx,.doc,.odt,.rtf,.xlsx,.xls,.csv,.ods,.pptx,.odp,.txt,.md,.zip,.rar,.7z,.tar,.gz,.tgz,.jpg,.jpeg,.jfif,.png,.webp,.gif,.bmp,*/*"
        className="hidden"
        onChange={(e) => {
          const f = e.target.files?.[0];
          if (f) onFilePicked(f);
          e.target.value = '';
        }}
      />

      {/* Top App Bar (DWG FastView style) */}
      <header className="px-4 pt-3 pb-3 bg-gradient-to-b from-[#162233] to-[#111924] border-b border-slate-800/90 flex items-center justify-between">
        <div className="flex items-center gap-3">
          <img
            src="./logo.png"
            alt={t.appName}
            className="w-12 h-12 object-contain shrink-0 drop-shadow-[0_2px_8px_rgba(56,189,248,0.28)]"
          />
          <div>
            <h1 className="text-base font-bold tracking-tight leading-none">{t.appName}</h1>
            <p className="text-[11px] text-sky-300/85 mt-1 leading-none">{t.appSubtitle}</p>
          </div>
        </div>
        <button
          onClick={onToggleLang}
          className="px-2.5 py-1.5 rounded-lg bg-slate-800/90 border border-slate-700 text-xs font-semibold flex items-center gap-1 text-slate-200 active:bg-slate-700"
        >
          <Globe className="w-3.5 h-3.5 text-sky-400" />
          {lang.toUpperCase()}
        </button>
      </header>

      {/* Main Scrollable Content */}
      <main className="min-w-0 flex-1 overflow-y-auto px-4 py-4 space-y-5">
        {/* Hero Quick Actions */}
        <div className="grid grid-cols-2 gap-3">
          <button
            onClick={() => triggerNativeFileOpen(fileInputRef.current)}
            className="flex flex-col items-start justify-between p-4 rounded-2xl bg-gradient-to-br from-sky-600 to-blue-700 text-white shadow-lg shadow-blue-900/30 active:scale-[0.98] transition-transform"
          >
            <div className="w-10 h-10 rounded-xl bg-white/15 flex items-center justify-center mb-3">
              <FolderOpen className="w-5 h-5" />
            </div>
            <div className="text-left">
              <div className="font-bold text-sm">{t.openFile}</div>
              <div className="text-[11px] text-sky-100/85 mt-0.5">{copy.openHint}</div>
            </div>
          </button>

          <button
            onClick={onNewDrawing}
            className="flex flex-col items-start justify-between p-4 rounded-2xl bg-[#161f2c] border border-slate-700/80 text-slate-100 active:scale-[0.98] transition-transform"
          >
            <div className="w-10 h-10 rounded-xl bg-emerald-500/15 text-emerald-400 flex items-center justify-center mb-3">
              <Plus className="w-5 h-5" />
            </div>
            <div className="text-left">
              <div className="font-bold text-sm">{t.newDrawing}</div>
              <div className="text-[11px] text-slate-400 mt-0.5">{copy.newHint}</div>
            </div>
          </button>
        </div>

        {/* Supported Formats Strip */}
        <section className="space-y-2">
          <div className="text-[11px] font-semibold uppercase tracking-wider text-slate-400">
            {t.supportedFormats}
          </div>
          <div className="flex gap-2 overflow-x-auto no-scrollbar pb-0.5">
            {FORMAT_PILLS.map((p) => (
              <div
                key={p.ext}
                className={`px-2.5 py-1.5 rounded-xl border text-[11px] shrink-0 flex items-center gap-1.5 ${p.color}`}
              >
                <span className="font-bold">{p.ext}</span>
                <span className="opacity-80">· {p.desc}</span>
              </div>
            ))}
          </div>
        </section>

        {/* Built-in Samples */}
        <section className="space-y-2.5">
          <div className="flex items-center justify-between">
            <h2 className="text-xs font-bold uppercase tracking-wider text-slate-400">{copy.sampleHeading}</h2>
          </div>

          <div data-cad-samples className="grid min-w-0 grid-cols-1 gap-2.5">
            <button
              onClick={() => onOpenSample('house_dxf')}
              className="flex w-full min-w-0 items-center gap-3 p-3 rounded-2xl bg-[#141c27] border border-slate-800/90 active:bg-slate-800/80 text-left"
            >
              <div className="w-11 h-11 rounded-xl bg-sky-500/15 text-sky-400 flex items-center justify-center shrink-0">
                <Layers className="w-5 h-5" />
              </div>
              <div className="flex-1 min-w-0">
                <div className="flex items-center gap-1.5">
                  <span className="min-w-0 truncate text-xs font-bold text-slate-100">{copy.samples[0][0]}</span>
                  <span className="shrink-0 whitespace-nowrap px-1.5 py-0.5 rounded bg-sky-500/20 text-sky-300 text-[9px] font-bold">DXF 2D</span>
                </div>
                <div className="text-[11px] text-slate-400 mt-0.5 truncate">
                  {copy.samples[0][1]}
                </div>
              </div>
            </button>

            <button
              onClick={() => onOpenSample('mech_dxf')}
              className="flex w-full min-w-0 items-center gap-3 p-3 rounded-2xl bg-[#141c27] border border-slate-800/90 active:bg-slate-800/80 text-left"
            >
              <div className="w-11 h-11 rounded-xl bg-amber-500/15 text-amber-400 flex items-center justify-center shrink-0">
                <Ruler className="w-5 h-5" />
              </div>
              <div className="flex-1 min-w-0">
                <div className="flex items-center gap-1.5">
                  <span className="min-w-0 truncate text-xs font-bold text-slate-100">{copy.samples[1][0]}</span>
                  <span className="shrink-0 whitespace-nowrap px-1.5 py-0.5 rounded bg-amber-500/20 text-amber-300 text-[9px] font-bold">DXF 2D</span>
                </div>
                <div className="text-[11px] text-slate-400 mt-0.5 truncate">
                  {copy.samples[1][1]}
                </div>
              </div>
            </button>

            <button
              onClick={() => onOpenSample('villa_skp')}
              className="flex w-full min-w-0 items-center gap-3 p-3 rounded-2xl bg-[#141c27] border border-slate-800/90 active:bg-slate-800/80 text-left"
            >
              <div className="w-11 h-11 rounded-xl bg-rose-500/15 text-rose-400 flex items-center justify-center shrink-0">
                <Box className="w-5 h-5" />
              </div>
              <div className="flex-1 min-w-0">
                <div className="flex items-center gap-1.5">
                  <span className="min-w-0 truncate text-xs font-bold text-slate-100">{copy.samples[2][0]}</span>
                  <span className="shrink-0 whitespace-nowrap px-1.5 py-0.5 rounded bg-rose-500/20 text-rose-300 text-[9px] font-bold">SKP 3D</span>
                </div>
                <div className="text-[11px] text-slate-400 mt-0.5 truncate">
                  {copy.samples[2][1]}
                </div>
              </div>
            </button>
          </div>
        </section>

        {/* Recent Files */}
        <section className="space-y-2.5 pb-4">
          <div className="flex items-center gap-1.5 text-xs font-bold uppercase tracking-wider text-slate-400">
            <Clock className="w-3.5 h-3.5" />
            <span>{t.recentFiles}</span>
          </div>

          {recentFiles.length === 0 ? (
            <div className="rounded-2xl border border-dashed border-slate-800 bg-[#121923]/60 p-5 text-center text-xs text-slate-400 leading-relaxed">
              {t.noRecent}
            </div>
          ) : (
            <div className="space-y-2">
              {recentFiles.map((item) => (
                <div
                  key={item.id}
                  className="flex items-center gap-3 p-3 rounded-xl bg-[#141c27] border border-slate-800/80"
                >
                  <button
                    onClick={() => onOpenRecent(item)}
                    className="flex items-center gap-3 flex-1 min-w-0 text-left"
                  >
                    <div
                      className={`w-10 h-10 rounded-lg flex items-center justify-center font-bold text-[10px] uppercase shrink-0 ${
                        item.kind === '3d'
                          ? 'bg-rose-500/15 text-rose-300'
                          : 'bg-sky-500/15 text-sky-300'
                      }`}
                    >
                      {item.ext || 'CAD'}
                    </div>
                    <div className="min-w-0 flex-1">
                      <div className="text-xs font-semibold text-slate-100 truncate">{item.name}</div>
                      <div className="text-[10px] text-slate-400 mt-0.5">
                        {formatSize(item.size)} · {new Date(item.openedAt).toLocaleDateString()}
                      </div>
                    </div>
                  </button>
                  <button
                    onClick={() => onDeleteRecent(item.id)}
                    className="p-2 text-slate-500 active:text-rose-400"
                  >
                    <Trash2 className="w-4 h-4" />
                  </button>
                </div>
              ))}
            </div>
          )}
        </section>
        <details className="group rounded-2xl border border-slate-800/90 bg-[#141c27] text-xs text-slate-400">
          <summary className="flex min-h-11 cursor-pointer list-none items-center justify-between gap-2 rounded-2xl px-3 font-medium text-slate-300 active:bg-slate-800/80 [&::-webkit-details-marker]:hidden">
            {copy.about}
            <ChevronRight aria-hidden="true" className="h-4 w-4 shrink-0 text-slate-400 group-open:rotate-90" />
          </summary>
          <div className="space-y-2 border-t border-slate-800/80 px-3 py-3">
            <dl className="space-y-1">
              <div className="flex flex-wrap gap-x-2"><dt>{copy.version}:</dt><dd className="text-slate-200">{version} ({build.versionCode})</dd></div>
              <div className="flex flex-wrap gap-x-2">
                <dt>{copy.builtAt}:</dt>
                <dd className="text-slate-200">{buildTime && build.builtAt
                  ? <time dateTime={build.builtAt}>{buildTime} (UTC+7)</time> : copy.devBuild}</dd>
              </div>
            </dl>
            <p className="leading-relaxed">{copy.modules}</p>
          </div>
        </details>
      </main>
    </div>
  );
};
