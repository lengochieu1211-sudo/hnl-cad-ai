import JSZip from 'jszip';

const WORD = 'http://schemas.openxmlformats.org/wordprocessingml/2006/main';
const XML = 'http://www.w3.org/XML/1998/namespace';
const MAIN = 'word/document.xml';
const editingUnavailable = 'Tài liệu này chỉ xem: không đối chiếu được nội dung với file DOCX gốc.';
const protectedDocument = 'Tài liệu có bảo vệ hoặc chữ ký nên không thể sửa trong HNL CAD.';
const normalize = (s: string) => s.replace(/\s+/gu, ' ').trim();

export interface DocxParagraph {
  element: HTMLParagraphElement;
  original: string;
  nodes: Element[];
}
export interface DocxEditSession {
  paragraphs: DocxParagraph[];
  save(): Promise<{ bytes: Uint8Array; edits: number }>;
}

function parseXml(input: string, part: string): XMLDocument {
  if (/<!DOCTYPE/i.test(input)) throw new Error(`Không hỗ trợ DTD trong ${part}.`);
  const xml = new DOMParser().parseFromString(input, 'application/xml');
  if (xml.getElementsByTagName('parsererror').length) throw new Error(`Không đọc được XML của ${part}.`);
  return xml;
}

function isWord(el: Element, name: string) { return el.namespaceURI === WORD && el.localName === name; }

function changedSegment(from: string, to: string) {
  const a = Array.from(from), b = Array.from(to);
  let pre = 0, end = 0;
  while (pre < a.length && pre < b.length && a[pre] === b[pre]) pre++;
  while (end < a.length - pre && end < b.length - pre &&
    a[a.length - end - 1] === b[b.length - end - 1]) end++;
  return { start: a.slice(0, pre).join('').length, finish: a.slice(0, a.length - end).join('').length,
    replacement: b.slice(pre, b.length - end).join('') };
}

/** Bind ordinary main-body paragraphs to the original file, never rebuild it from the preview HTML. */
export async function createDocxEditSession(original: Uint8Array, host: HTMLElement): Promise<DocxEditSession> {
  const zip = await JSZip.loadAsync(original);
  if (Object.keys(zip.files).some(name => /^_xmlsignatures\//i.test(name) || /vbaProject\.bin$/i.test(name))) {
    throw new Error(protectedDocument);
  }
  const settings = await zip.file('word/settings.xml')?.async('text');
  if (settings) {
    const xml = parseXml(settings, 'settings.xml');
    const protection = xml.getElementsByTagNameNS(WORD, 'documentProtection')[0];
    const enforcement = protection?.getAttributeNS(WORD, 'enforcement');
    const revisions = xml.getElementsByTagNameNS(WORD, 'trackRevisions')[0];
    if ((protection && enforcement !== '0' && enforcement !== 'false' && enforcement !== 'off') ||
      (revisions && !['0', 'false', 'off'].includes(revisions.getAttributeNS(WORD, 'val') ?? '1'))) {
      throw new Error(protectedDocument);
    }
  }
  const content = await zip.file(MAIN)?.async('text');
  if (!content) throw new Error(editingUnavailable);
  const doc = parseXml(content, MAIN);
  const body = doc.getElementsByTagNameNS(WORD, 'body')[0];
  if (!body) throw new Error(editingUnavailable);

  const source = Array.from(body.getElementsByTagNameNS(WORD, 'p')).map(node => {
    const nodes = Array.from(node.getElementsByTagNameNS(WORD, 't'));
    return { node, nodes, text: nodes.map(n => n.textContent || '').join('') };
  }).filter(p => normalize(p.text));
  // article is the page body; headers, footers, footnotes and repeated page furniture stay read-only.
  const rendered = Array.from(host.querySelectorAll<HTMLParagraphElement>('section.hnl-docx > article p'))
    .filter(p => normalize(p.textContent || ''));
  if (!source.length || source.length !== rendered.length ||
      source.some((p, i) => normalize(p.text) !== normalize(rendered[i].textContent || ''))) {
    throw new Error(editingUnavailable);
  }

  const paragraphs: DocxParagraph[] = [];
  source.forEach(({ node, nodes, text }, i) => {
    const element = rendered[i];
    // Ignore fields, hyperlinks, images, tab/break runs, tracked ranges, and wrapped content controls.
    if (!nodes.length || element.textContent !== text) return;
    if (Array.from(node.children).some(n => !['pPr','r','proofErr','bookmarkStart','bookmarkEnd'].some(name => isWord(n, name)))) return;
    if (Array.from(node.children).filter(r => isWord(r, 'r')).some(r =>
      Array.from(r.children).some(n => !isWord(n, 'rPr') && !isWord(n, 't')))) return;
    for (let parent = node.parentElement; parent && parent !== body; parent = parent.parentElement) {
      if (!['tbl','tr','tc'].some(name => isWord(parent!, name))) return;
    }
    paragraphs.push({ element, original: text, nodes });
  });
  if (!paragraphs.length) throw new Error(editingUnavailable);

  return {
    paragraphs,
    async save() {
      const edits: { target: Element; value: string }[] = [];
      // Validate all paragraph changes before applying any.
      for (const p of paragraphs) {
        const next = p.element.textContent || '';
        if (next === p.original) continue;
        if (/[\u0000-\u001F\u2028\u2029\uFFFE\uFFFF]/u.test(next) ||
            /[\uD800-\uDFFF]/u.test(next) || p.element.querySelector('br, div, p')) {
          throw new Error('Chỉ sửa chữ trong đoạn hiện có; không chèn dòng, tab hoặc đoạn mới.');
        }
        const { start, finish, replacement } = changedSegment(p.original, next);
        let at = 0;
        let target: Element | undefined;
        let value = '';
        // Work off immutable source lengths. The XML is re-parsed for each new file, so repeated saves are safe.
        for (const n of p.nodes) {
          const raw = n.textContent || '';
          const end = at + raw.length;
          if (raw.length && start >= at && finish <= end) {
            target = n;
            value = raw.slice(0, start - at) + replacement + raw.slice(finish - at);
            break;
          }
          at = end;
        }
        if (!target) throw new Error('Chỗ sửa đi qua nhiều phần định dạng. Hãy sửa từng phần riêng hoặc mở bằng Word.');
        edits.push({ target, value });
      }
      if (!edits.length) return { bytes: original, edits: 0 };
      // Serialize a clone so a later save can apply viewport changes against the same original.
      const cloned = doc.cloneNode(true) as XMLDocument;
      const originalText = Array.from(doc.getElementsByTagNameNS(WORD, 't'));
      const clonedText = Array.from(cloned.getElementsByTagNameNS(WORD, 't'));
      const replacements = new Map(edits.map(e => [e.target, e.value]));
      originalText.forEach((el, i) => {
        const value = replacements.get(el);
        if (value === undefined) return;
        clonedText[i].textContent = value;
        if (/^\s|\s$/u.test(value)) clonedText[i].setAttributeNS(XML, 'xml:space', 'preserve');
      });
      const output = await JSZip.loadAsync(original);
      output.file(MAIN, new XMLSerializer().serializeToString(cloned));
      return { bytes: await output.generateAsync({ type: 'uint8array', compression: 'DEFLATE' }), edits: edits.length };
    },
  };
}
