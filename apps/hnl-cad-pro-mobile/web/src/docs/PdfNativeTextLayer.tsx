import { pdfPageRotation } from './pdfPageRotation';
import React, { useEffect, useRef } from 'react';
import type { PDFDocumentProxy, TextLayer } from 'pdfjs-dist';
import './pdfTextLayer.css';

export default function PdfNativeTextLayer({pdf,pageNumber,rotation,scale,width,contentConfig}: {
  pdf: PDFDocumentProxy; pageNumber: number; rotation: number; scale?: number; width?: number;
  contentConfig?: ReturnType<PDFDocumentProxy['getOptionalContentConfig']>;
}) {
  const ref = useRef<HTMLDivElement>(null);
  useEffect(() => {
    const host = ref.current;
    if (!host) return;
    let cancelled = false;
    let layer: TextLayer | undefined;
    let target: HTMLDivElement | undefined;
    const timer = window.setTimeout(() => void (async () => {
      try {
        const [js, permissions, config] = await Promise.all([
          import('pdfjs-dist/legacy/build/pdf.mjs'), pdf.getPermissions(), contentConfig ?? pdf.getOptionalContentConfig(),
        ]);
        const groups = config as unknown as Iterable<[string, { visible: boolean }]>;
        if (cancelled || (permissions && !permissions.has(js.PermissionFlag.COPY)) ||
            Array.from(groups).some(([, group]) => group.visible === false)) return;
        const page = await pdf.getPage(pageNumber);
        if (cancelled) return;
        const effectiveRotation=pdfPageRotation(page.rotate,rotation);
        const fit = scale ?? (width ?? 0) / page.getViewport({scale:1,rotation:effectiveRotation}).width;
        if (!(fit > 0)) return;
        const viewport = page.getViewport({scale:fit,rotation:effectiveRotation});
        const scaled = viewport.scale * viewport.userUnit;
        target = document.createElement('div');
        target.className = 'hnl-pdf-text';
        target.style.setProperty('--total-scale-factor', String(scaled));
        layer = new js.TextLayer({container:target,viewport,textContentSource:page.streamTextContent()});
        const dims = viewport.rawDims as {pageWidth:number;pageHeight:number};
        target.style.width = `${dims.pageWidth * scaled}px`;
        target.style.height = `${dims.pageHeight * scaled}px`;
        await layer.render();
        if (!cancelled) host.append(target);
      } catch { /* Paint remains usable even when extraction is unavailable. */ }
    })(), 80);
    return () => {
      cancelled = true;
      window.clearTimeout(timer);
      layer?.cancel();
      const selection = window.getSelection();
      if (selection && (host.contains(selection.anchorNode) || host.contains(selection.focusNode))) selection.removeAllRanges();
      target?.remove();
    };
  }, [pdf,pageNumber,rotation,scale,width,contentConfig]);
  return <div ref={ref} data-testid="pdf-text-layer" className="pointer-events-none absolute inset-0 z-[3]" />;
}
