import React from 'react';
import { Eye, EyeOff, Trash2, X } from 'lucide-react';
import { QUICK_PALETTE } from '../cad2d/aciColors';
import { entityLengthOrArea, formatDimValue } from '../cad2d/geometry';
import { CadEntity, CadLayer, DimSettings } from '../cad2d/types';
import { Lang, STRINGS } from '../i18n/strings';

interface PropertiesSheetProps {
  entities: CadEntity[];
  layers: CadLayer[];
  dimSettings: DimSettings;
  lang: Lang;
  onUpdateEntities: (patch: Partial<CadEntity>) => void;
  onUpdateTextValue?: (newText: string) => void;
  onIsolateLayer?: (layerName: string) => void;
  onHideLayer?: (layerName: string) => void;
  onDelete: () => void;
  onClose: () => void;
}

export const PropertiesSheet: React.FC<PropertiesSheetProps> = ({
  entities,
  layers,
  dimSettings,
  lang,
  onUpdateEntities,
  onUpdateTextValue,
  onIsolateLayer,
  onHideLayer,
  onDelete,
  onClose,
}) => {
  const t = STRINGS[lang];
  if (entities.length === 0) return null;
  const first = entities[0];
  const isWholeBlock =
    !!first.blockGroupId && entities.every((e) => e.blockGroupId === first.blockGroupId);
  const isDimBlock = isWholeBlock && !!first.dimGroupMeta;
  const stats = entities.length === 1 ? entityLengthOrArea(first) : {};
  const imageRef = entities.length === 1 && first.type === 'LWPOLYLINE' ? first.imageRef : undefined;

  return (
    <div className="fixed bottom-16 left-2.5 right-2.5 z-40 max-w-md mx-auto rounded-2xl bg-[#151c26]/98 border border-sky-500/40 p-3.5 space-y-3 shadow-2xl">
      <div className="flex items-center justify-between gap-2">
        <div className="min-w-0">
          <div className="text-xs font-bold text-sky-300 truncate">
            {isDimBlock
              ? `DIMENSION${first.dimGroupMeta?.text ? ` · ${first.dimGroupMeta.text}` : first.dimGroupMeta?.value ? ` · ${formatDimValue(first.dimGroupMeta.value, dimSettings)}` : ''}`
              : isWholeBlock
                ? `BLOCK: ${first.blockName || 'Block'} (${entities.length} nét)`
                : entities.length === 1
                  ? `${first.type}`
                  : `${entities.length} ${t.selectedCount}`}
          </div>
          {imageRef && (
            <div className="text-[11px] text-amber-300 mt-0.5 break-all" data-testid="cad-image-reference">
              {lang === 'vi' ? 'Ảnh tham chiếu: chưa hiển thị ảnh gốc' : 'Image reference: original image not shown'}
              {imageRef.fileName ? ` · ${imageRef.fileName}` : ''}
            </div>
          )}
          {isDimBlock && (
            <div className="text-[11px] font-mono text-emerald-300 mt-0.5">
              Khối kích thước CAD ({entities.length} thành phần)
            </div>
          )}
          {entities.length === 1 && (stats.length !== undefined || stats.area !== undefined) && (
            <div className="text-[11px] font-mono text-emerald-300 mt-0.5">
              {stats.length !== undefined && `L = ${formatDimValue(stats.length, dimSettings)}`}
              {stats.area !== undefined &&
                ` · S = ${
                  dimSettings.unit === 'mm'
                    ? `${((stats.area * dimSettings.scaleFactor * dimSettings.scaleFactor) / 1_000_000).toFixed(2)} m²`
                    : `${(stats.area * dimSettings.scaleFactor * dimSettings.scaleFactor).toFixed(2)} ${dimSettings.unit}²`
                }`}
            </div>
          )}
          {entities.length === 1 && first.type === 'CIRCLE' && (
            <div className="text-[11px] font-mono text-amber-300">
              R = {formatDimValue(first.r, dimSettings)} · Ø = {formatDimValue(first.r * 2, dimSettings)}
            </div>
          )}
        </div>
        <div className="flex items-center gap-1.5 shrink-0">
          {isWholeBlock && (
            <button
              type="button"
              onClick={() => onUpdateEntities({ blockGroupId: undefined, blockName: undefined, dimGroupMeta: undefined })}
              className="px-2 py-1.5 rounded-lg bg-indigo-600/25 border border-indigo-400/40 text-indigo-300 text-[11px] font-semibold active:bg-indigo-600 active:text-white"
              title="Phá khối thành các nét rời (Explode)"
            >
              Phá khối
            </button>
          )}
          <button
            onClick={onDelete}
            className="p-2 rounded-lg bg-rose-600/20 text-rose-400 active:bg-rose-600 active:text-white"
            title={t.toolDelete}
          >
            <Trash2 className="w-4 h-4" />
          </button>
          <button onClick={onClose} className="p-1.5 text-slate-400">
            <X className="w-4 h-4" />
          </button>
        </div>
      </div>

      {/* Layer selector + 1-tap Isolate / Hide (field CAD workflow) */}
      <div className="flex items-center gap-1.5 text-xs">
        <span className="text-slate-400 w-12 shrink-0">Layer</span>
        <select
          value={first.layer}
          onChange={(e) => onUpdateEntities({ layer: e.target.value })}
          className="flex-1 min-w-0 bg-slate-900 border border-slate-700 rounded-lg px-2 py-1.5 text-xs text-slate-100 outline-none"
        >
          {layers.map((l) => (
            <option key={l.name} value={l.name}>
              {l.name}
            </option>
          ))}
        </select>
        {onIsolateLayer && (
          <button
            type="button"
            onClick={() => onIsolateLayer(first.layer)}
            className="inline-flex items-center gap-1 px-2 py-1.5 rounded-lg bg-sky-600/20 border border-sky-500/40 text-sky-300 text-[11px] font-semibold active:bg-sky-600 active:text-white shrink-0"
            title="Chỉ hiện Layer này (Cô lập)"
          >
            <Eye className="w-3.5 h-3.5" /> Cô lập
          </button>
        )}
        {onHideLayer && (
          <button
            type="button"
            onClick={() => onHideLayer(first.layer)}
            className="inline-flex items-center gap-1 px-2 py-1.5 rounded-lg bg-amber-600/20 border border-amber-500/40 text-amber-300 text-[11px] font-semibold active:bg-amber-600 active:text-white shrink-0"
            title="Ẩn Layer này (LayOff)"
          >
            <EyeOff className="w-3.5 h-3.5" /> Ẩn
          </button>
        )}
      </div>

      {/* Quick color change */}
      <div className="flex items-center gap-2">
        <span className="text-xs text-slate-400 w-12 shrink-0">Màu</span>
        <div className="flex items-center gap-1.5 overflow-x-auto no-scrollbar">
          <button
            onClick={() => onUpdateEntities({ colorIndex: 256, hexColor: undefined })}
            className="px-2 py-1 rounded text-[10px] bg-slate-800 border border-slate-600 text-slate-200 shrink-0"
          >
            ByLayer
          </button>
          {QUICK_PALETTE.map((c) => (
            <button
              key={c.index}
              onClick={() => onUpdateEntities({ colorIndex: c.index, hexColor: undefined })}
              className={`w-5 h-5 rounded-full border shrink-0 ${
                first.colorIndex === c.index ? 'border-white scale-110' : 'border-slate-700'
              }`}
              style={{ backgroundColor: c.hex }}
            />
          ))}
        </div>
      </div>

      {/* Inline text / dimension override editor */}
      {entities.length === 1 && (first.type === 'TEXT' || first.type === 'DIMENSION') && onUpdateTextValue && (
        <div className="flex items-center gap-2 text-xs">
          <span className="text-slate-400 w-12 shrink-0">Chữ</span>
          <input
            value={first.type === 'TEXT' ? first.text : first.overrideText || ''}
            placeholder={first.type === 'DIMENSION' ? 'Mặc định tự đo' : ''}
            onChange={(e) => onUpdateTextValue(e.target.value)}
            className="flex-1 bg-slate-900 border border-slate-700 rounded-lg px-2.5 py-1.5 text-xs text-slate-100 outline-none focus:border-sky-500"
          />
        </div>
      )}
    </div>
  );
};
