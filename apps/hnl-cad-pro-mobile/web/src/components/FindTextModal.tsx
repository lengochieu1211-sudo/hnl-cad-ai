import React, { useMemo, useState } from 'react';
import { Search, X } from 'lucide-react';
import { CadEntity, TextEntity } from '../cad2d/types';
import { Lang, STRINGS } from '../i18n/strings';

interface FindTextModalProps {
  entities: CadEntity[];
  lang: Lang;
  onJumpTo: (ent: TextEntity) => void;
  onClose: () => void;
}

export const FindTextModal: React.FC<FindTextModalProps> = ({ entities, lang, onJumpTo, onClose }) => {
  const t = STRINGS[lang];
  const [query, setQuery] = useState('');

  const matches = useMemo(() => {
    const texts = entities.filter((e): e is TextEntity => e.type === 'TEXT');
    const q = query.trim().toLowerCase();
    if (!q) return texts.slice(0, 60);
    return texts.filter((e) => e.text.toLowerCase().includes(q)).slice(0, 80);
  }, [entities, query]);

  return (
    <div className="fixed inset-0 z-50 flex items-end sm:items-center justify-center bg-black/65 backdrop-blur-xs">
      <div className="w-full max-w-md max-h-[75vh] bg-[#141b24] border-t sm:border border-slate-700/80 rounded-t-2xl sm:rounded-2xl flex flex-col safe-bottom shadow-2xl">
        <div className="flex items-center gap-2 px-3.5 py-3 border-b border-slate-800">
          <Search className="w-4 h-4 text-sky-400 shrink-0" />
          <input
            autoFocus
            value={query}
            onChange={(e) => setQuery(e.target.value)}
            placeholder={`${t.findText}...`}
            className="flex-1 bg-transparent text-sm text-slate-100 outline-none placeholder:text-slate-500"
          />
          <button onClick={onClose} className="p-1 text-slate-400">
            <X className="w-5 h-5" />
          </button>
        </div>
        <div className="flex-1 overflow-y-auto divide-y divide-slate-800/70">
          {matches.length === 0 ? (
            <div className="p-6 text-center text-xs text-slate-400">Không tìm thấy chữ phù hợp</div>
          ) : (
            matches.map((item) => (
              <button
                key={item.id}
                onClick={() => {
                  onJumpTo(item);
                  onClose();
                }}
                className="w-full text-left px-4 py-2.5 hover:bg-slate-800/60 active:bg-sky-500/20 flex items-center justify-between gap-2"
              >
                <span className="text-xs font-medium text-slate-100 truncate">{item.text}</span>
                <span className="text-[10px] font-mono text-slate-400 shrink-0">Layer: {item.layer}</span>
              </button>
            ))
          )}
        </div>
      </div>
    </div>
  );
};
