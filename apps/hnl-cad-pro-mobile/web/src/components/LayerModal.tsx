import React, { useMemo, useState } from 'react';
import { Check, Eye, EyeOff, Lock, Plus, Search, Snowflake, Unlock, X } from 'lucide-react';
import { aciToHex, QUICK_PALETTE } from '../cad2d/aciColors';
import { CadLayer } from '../cad2d/types';
import { Lang, STRINGS } from '../i18n/strings';

interface LayerModalProps {
  layers: CadLayer[];
  activeLayer: string;
  activeLayoutName?: string;
  isPaperLayout?: boolean;
  vpFrozenLayers?: Set<string>;
  lang: Lang;
  onSelectActive: (name: string) => void;
  onUpdateLayers: (layers: CadLayer[]) => void;
  onToggleVpFreeze?: (layerName: string) => void;
  onUnfreezeAllVp?: () => void;
  onClose: () => void;
}

export const LayerModal: React.FC<LayerModalProps> = ({
  layers,
  activeLayer,
  activeLayoutName,
  isPaperLayout,
  vpFrozenLayers,
  lang,
  onSelectActive,
  onUpdateLayers,
  onToggleVpFreeze,
  onUnfreezeAllVp,
  onClose,
}) => {
  const t = STRINGS[lang];
  const [newName, setNewName] = useState('');
  const [newColor, setNewColor] = useState(4);
  const [query, setQuery] = useState('');

  const filtered = useMemo(() => {
    const q = query.trim().toLowerCase();
    if (!q) return layers;
    return layers.filter((l) => l.name.toLowerCase().includes(q));
  }, [layers, query]);

  const toggleOnOff = (name: string) => {
    onUpdateLayers(
      layers.map((l) => {
        if (l.name !== name) return l;
        const nextOff = !(l.off ?? !l.visible);
        return { ...l, off: nextOff, visible: !nextOff && !l.frozen };
      })
    );
  };

  const toggleFreeze = (name: string) => {
    onUpdateLayers(
      layers.map((l) => {
        if (l.name !== name) return l;
        const nextFrozen = !l.frozen;
        return { ...l, frozen: nextFrozen, visible: !nextFrozen && !l.off };
      })
    );
  };

  const toggleLock = (name: string) => {
    onUpdateLayers(layers.map((l) => (l.name === name ? { ...l, locked: !l.locked } : l)));
  };

  const showAndThawAll = () => {
    onUpdateLayers(layers.map((l) => ({ ...l, visible: true, off: false, frozen: false })));
    onUnfreezeAllVp?.();
  };

  const hideAll = () => {
    onUpdateLayers(layers.map((l) => ({ ...l, visible: false, off: true })));
  };

  const handleAddLayer = () => {
    const clean = newName.trim();
    if (!clean || layers.some((l) => l.name.toLowerCase() === clean.toLowerCase())) return;
    const next: CadLayer[] = [
      ...layers,
      { name: clean, colorIndex: newColor, visible: true, off: false, frozen: false, locked: false, lineType: 'CONTINUOUS' },
    ];
    onUpdateLayers(next);
    onSelectActive(clean);
    setNewName('');
  };

  return (
    <div className="fixed inset-0 z-50 flex items-end sm:items-center justify-center bg-black/65">
      <div className="w-full max-w-md max-h-[85vh] bg-[#141b24] border-t sm:border border-slate-700/80 rounded-t-2xl sm:rounded-2xl flex flex-col safe-bottom shadow-2xl">
        <div className="flex items-center justify-between px-4 py-3 border-b border-slate-800">
          <div>
            <div className="font-semibold text-sm text-slate-100">
              {t.layers} ({layers.length})
            </div>
            {isPaperLayout && activeLayoutName && (
              <div className="text-[10px] text-cyan-400">
                Đang xem Layout: {activeLayoutName} (hỗ trợ VP Freeze riêng)
              </div>
            )}
          </div>
          <div className="flex items-center gap-1.5">
            <button
              onClick={showAndThawAll}
              className="px-2 py-1 rounded-md text-[11px] bg-slate-800 text-sky-300 font-medium"
            >
              Mở hết
            </button>
            <button
              onClick={hideAll}
              className="px-2 py-1 rounded-md text-[11px] bg-slate-800 text-slate-300"
            >
              Ẩn hết
            </button>
            <button onClick={onClose} className="p-1 text-slate-400">
              <X className="w-5 h-5" />
            </button>
          </div>
        </div>

        {/* Search & Add Layer */}
        <div className="px-3.5 py-2.5 border-b border-slate-800/80 bg-[#10161e] space-y-2">
          <div className="flex items-center gap-2 bg-slate-900 border border-slate-700/80 rounded-lg px-2.5 py-1.5">
            <Search className="w-3.5 h-3.5 text-slate-500 shrink-0" />
            <input
              value={query}
              onChange={(e) => setQuery(e.target.value)}
              placeholder="Tìm nhanh tên Layer..."
              className="flex-1 bg-transparent text-xs text-slate-100 outline-none"
            />
          </div>

          <div className="flex gap-2">
            <input
              value={newName}
              onChange={(e) => setNewName(e.target.value)}
              placeholder={t.layerName}
              className="flex-1 bg-slate-900 border border-slate-700 rounded-lg px-3 py-1.5 text-xs text-slate-100 outline-none focus:border-sky-500"
            />
            <button
              onClick={handleAddLayer}
              className="px-3 py-1.5 rounded-lg bg-sky-600 text-white text-xs font-semibold flex items-center gap-1"
            >
              <Plus className="w-3.5 h-3.5" /> {t.addLayer}
            </button>
          </div>
          <div className="flex items-center gap-1.5 overflow-x-auto no-scrollbar">
            {QUICK_PALETTE.map((c) => (
              <button
                key={c.index}
                onClick={() => setNewColor(c.index)}
                className={`w-5 h-5 rounded-full border-2 shrink-0 ${
                  newColor === c.index ? 'border-white scale-110' : 'border-slate-700'
                }`}
                style={{ backgroundColor: c.hex }}
                title={c.name}
              />
            ))}
          </div>
        </div>

        {/* Column Legend */}
        <div className="px-4 py-1.5 bg-[#111822] border-b border-slate-800/80 flex items-center justify-between text-[10px] font-semibold text-slate-400">
          <span>Tên Layer / Độ mờ</span>
          <div className="flex items-center gap-2.5 pr-1">
            {isPaperLayout && <span className="text-cyan-400">VP</span>}
            <span className="text-sky-300">Băng</span>
            <span>Khóa</span>
            <span>Hiện</span>
          </div>
        </div>

        {/* Layer list */}
        <div className="flex-1 overflow-y-auto divide-y divide-slate-800/70">
          {filtered.map((layer) => {
            const isActive = layer.name === activeLayer;
            const hex = layer.hexColor || aciToHex(layer.colorIndex, false);
            const isFrozen = !!layer.frozen;
            const isOn = !layer.off && layer.visible;
            const isVpFrozen = !!vpFrozenLayers?.has(layer.name);
            const transpPct = layer.alpha !== undefined && layer.alpha < 0.99 ? Math.round((1 - layer.alpha) * 100) : 0;

            return (
              <div
                key={layer.name}
                className={`flex items-center gap-2 px-3.5 py-2 ${isActive ? 'bg-sky-500/10' : ''}`}
              >
                <button
                  onClick={() => onSelectActive(layer.name)}
                  className="flex items-center gap-2 flex-1 min-w-0 text-left"
                >
                  <span
                    className="w-3.5 h-3.5 rounded-sm border border-slate-600 shrink-0"
                    style={{ backgroundColor: hex, opacity: layer.alpha ?? 1 }}
                  />
                  <div className="min-w-0 flex-1">
                    <div
                      className={`text-xs font-medium truncate ${
                        isFrozen || isVpFrozen
                          ? 'text-cyan-300/60 line-through'
                          : isActive
                            ? 'text-sky-300'
                            : 'text-slate-200'
                      }`}
                    >
                      {layer.name}
                    </div>
                    {transpPct > 0 && (
                      <div className="text-[9px] text-slate-400">Trong suốt {transpPct}%</div>
                    )}
                  </div>
                  {isActive && <Check className="w-3.5 h-3.5 text-sky-400 shrink-0" />}
                </button>

                {isPaperLayout && onToggleVpFreeze && (
                  <button
                    onClick={() => onToggleVpFreeze(layer.name)}
                    className={`px-1.5 h-7 rounded-lg text-[10px] font-bold flex items-center gap-0.5 ${
                      isVpFrozen ? 'bg-cyan-500/25 text-cyan-300 border border-cyan-500/40' : 'bg-slate-800/70 text-slate-400'
                    }`}
                    title="Đóng băng riêng trong Layout / Viewport này (VP Freeze)"
                  >
                    VP
                  </button>
                )}

                <button
                  onClick={() => toggleFreeze(layer.name)}
                  className={`p-1.5 rounded-lg ${
                    isFrozen ? 'text-cyan-300 bg-cyan-500/20' : 'text-slate-400 bg-slate-800/70'
                  }`}
                  title={isFrozen ? 'Rã băng Layer (Thaw)' : 'Đóng băng Layer (Freeze)'}
                >
                  <Snowflake className="w-3.5 h-3.5" />
                </button>

                <button
                  onClick={() => toggleLock(layer.name)}
                  className={`p-1.5 rounded-lg ${
                    layer.locked ? 'text-amber-400 bg-amber-500/15' : 'text-slate-400 bg-slate-800/70'
                  }`}
                  title={layer.locked ? 'Mở khóa Layer' : 'Khóa Layer'}
                >
                  {layer.locked ? <Lock className="w-3.5 h-3.5" /> : <Unlock className="w-3.5 h-3.5" />}
                </button>

                <button
                  onClick={() => toggleOnOff(layer.name)}
                  className={`p-1.5 rounded-lg ${
                    isOn ? 'text-sky-400 bg-sky-500/15' : 'text-slate-500 bg-slate-800/70'
                  }`}
                  title={isOn ? 'Tắt Layer' : 'Bật Layer'}
                >
                  {isOn ? <Eye className="w-3.5 h-3.5" /> : <EyeOff className="w-3.5 h-3.5" />}
                </button>
              </div>
            );
          })}
        </div>
      </div>
    </div>
  );
};
