import React from 'react';
import { X } from 'lucide-react';
import { QUICK_PALETTE } from '../cad2d/aciColors';
import { DimSettings, UnitType } from '../cad2d/types';
import { FontEncodingMode } from '../cad2d/vietnameseFonts';
import { Lang, STRINGS } from '../i18n/strings';

interface DimSettingsModalProps {
  settings: DimSettings;
  fontEncoding: FontEncodingMode;
  lang: Lang;
  onChange: (next: DimSettings) => void;
  onChangeFontEncoding: (mode: FontEncodingMode) => void;
  onClose: () => void;
}

export const DimSettingsModal: React.FC<DimSettingsModalProps> = ({
  settings,
  fontEncoding,
  lang,
  onChange,
  onChangeFontEncoding,
  onClose,
}) => {
  const t = STRINGS[lang];
  const units: UnitType[] = ['mm', 'cm', 'm', 'in', 'ft'];
  const encodings: { id: FontEncodingMode; label: string }[] = [
    { id: 'auto', label: 'Tự động' },
    { id: 'unicode', label: 'Unicode' },
    { id: 'tcvn3', label: 'TCVN3 (.Vn)' },
    { id: 'vni', label: 'VNI-Win' },
  ];

  return (
    <div className="fixed inset-0 z-50 flex items-end sm:items-center justify-center bg-black/65 backdrop-blur-xs">
      <div className="w-full max-w-md max-h-[85vh] overflow-y-auto bg-[#141b24] border-t sm:border border-slate-700/80 rounded-t-2xl sm:rounded-2xl p-4 space-y-4 safe-bottom shadow-2xl">
        <div className="flex items-center justify-between">
          <h3 className="font-semibold text-sm text-slate-100">{t.dimSettings} & Font Tiếng Việt</h3>
          <button onClick={onClose} className="p-1 text-slate-400">
            <X className="w-5 h-5" />
          </button>
        </div>

        {/* Vietnamese CAD Font Encoding Switcher */}
        <div className="space-y-1.5">
          <label className="text-xs text-slate-400">
            Bảng mã Font chữ CAD (Sửa lỗi font Tiếng Việt .Vn / VNI / SHX)
          </label>
          <div className="grid grid-cols-4 gap-1.5">
            {encodings.map((enc) => (
              <button
                key={enc.id}
                onClick={() => onChangeFontEncoding(enc.id)}
                className={`py-2 px-1 rounded-lg text-[11px] font-semibold border ${
                  fontEncoding === enc.id
                    ? 'bg-emerald-600 border-emerald-400 text-white'
                    : 'bg-slate-800/80 border-slate-700 text-slate-300'
                }`}
              >
                {enc.label}
              </button>
            ))}
          </div>
        </div>

        {/* Unit selector */}
        <div className="space-y-1.5">
          <label className="text-xs text-slate-400">{t.unit}</label>
          <div className="grid grid-cols-5 gap-1.5">
            {units.map((u) => (
              <button
                key={u}
                onClick={() => onChange({ ...settings, unit: u })}
                className={`py-2 rounded-lg text-xs font-bold border ${
                  settings.unit === u
                    ? 'bg-sky-600 border-sky-400 text-white'
                    : 'bg-slate-800/80 border-slate-700 text-slate-300'
                }`}
              >
                {u}
              </button>
            ))}
          </div>
        </div>

        {/* Scale & Precision */}
        <div className="grid grid-cols-2 gap-3">
          <div className="space-y-1">
            <label className="text-xs text-slate-400">{t.scaleFactor}</label>
            <input
              type="number"
              step="0.01"
              value={settings.scaleFactor}
              onChange={(e) => onChange({ ...settings, scaleFactor: Math.max(0.0001, parseFloat(e.target.value) || 1) })}
              className="w-full bg-slate-900 border border-slate-700 rounded-lg px-3 py-2 text-xs font-mono text-slate-100 outline-none focus:border-sky-500"
            />
          </div>
          <div className="space-y-1">
            <label className="text-xs text-slate-400">{t.precision}</label>
            <select
              value={settings.precision}
              onChange={(e) => onChange({ ...settings, precision: parseInt(e.target.value, 10) })}
              className="w-full bg-slate-900 border border-slate-700 rounded-lg px-3 py-2 text-xs text-slate-100 outline-none focus:border-sky-500"
            >
              <option value={0}>0 (1250)</option>
              <option value={1}>0.0 (1250.5)</option>
              <option value={2}>0.00 (1250.50)</option>
              <option value={3}>0.000 (1250.500)</option>
            </select>
          </div>
        </div>

        {/* Arrow style */}
        <div className="space-y-1.5">
          <label className="text-xs text-slate-400">Kiểu đầu đường Dim</label>
          <div className="grid grid-cols-2 gap-2">
            <button
              onClick={() => onChange({ ...settings, arrowStyle: 'tick' })}
              className={`py-2 rounded-lg text-xs font-semibold border ${
                settings.arrowStyle === 'tick'
                  ? 'bg-sky-600 border-sky-400 text-white'
                  : 'bg-slate-800/80 border-slate-700 text-slate-300'
              }`}
            >
              Gạch chéo Kiến trúc (/)
            </button>
            <button
              onClick={() => onChange({ ...settings, arrowStyle: 'arrow' })}
              className={`py-2 rounded-lg text-xs font-semibold border ${
                settings.arrowStyle === 'arrow'
                  ? 'bg-sky-600 border-sky-400 text-white'
                  : 'bg-slate-800/80 border-slate-700 text-slate-300'
              }`}
            >
              Mũi tên Cơ khí (◀▶)
            </button>
          </div>
        </div>

        {/* Dim Color */}
        <div className="space-y-1.5">
          <label className="text-xs text-slate-400">{t.dimColor}</label>
          <div className="flex items-center gap-2 overflow-x-auto no-scrollbar py-0.5">
            {QUICK_PALETTE.map((c) => (
              <button
                key={c.index}
                onClick={() => onChange({ ...settings, colorIndex: c.index })}
                className={`w-7 h-7 rounded-full border-2 shrink-0 ${
                  settings.colorIndex === c.index ? 'border-white scale-110' : 'border-slate-700'
                }`}
                style={{ backgroundColor: c.hex }}
              />
            ))}
          </div>
        </div>

        <button
          onClick={onClose}
          className="w-full py-2.5 rounded-xl bg-sky-600 text-white text-sm font-semibold active:bg-sky-500"
        >
          {t.apply}
        </button>
      </div>
    </div>
  );
};
