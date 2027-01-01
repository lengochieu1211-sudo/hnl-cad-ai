"""Prepare exact private Lisp payloads. Never commit source or output."""
from pathlib import Path
import hashlib, re, sys, json
catalog=json.loads(r'''[{"key":"TKT_V101","sha":"3bfc0008b138aeff573285a133918f60bb977b22a9e1d5feae2db58003a063bf","execsha":"13a36629edb4d99965e8c1a3b3a348163db51cc94c2d5449ce9fe3d7ff0a530a","commands":["TKT"],"ns":"HGP_V101_RUN_3BFC0008"},{"key":"FM","sha":"ec8275383c29db25e8f47527fcb720df1640cb59a312358ac1e23474b1edb7f5","execsha":"4a5e38f54f730c956a23e9de652f835071aa201627f1daa43be4250e5546d4a5","commands":["CFE","CFA","CFL","CFB","CFS","CFM","APFIELD"],"ns":"HGPFM"},{"key":"BAS","sha":"829dc850da8ca87dd06cf303002ae29f4c93840bf41646e9555341a6fdf31d04","execsha":"b51007c157a34554ec8f2f660c73f5d389d959ce44c18ccf7ccc68c7a6b42aaf","commands":["HNLATTSEL","BASD","BAS","HNLSEL"],"ns":"HGPAS"},{"key":"LA","sha":"56e9788c54b5373aba1ad39b655ce7c9ab35feb30d09a45a9cc99acce790e766","execsha":"e07044d8c5b908ce06b8c4bcbc5a06e518fd49ca9b0f69306a4567e647b455d4","commands":["LFM","LF","AFM","AF","BF"],"ns":"HGPLA"},{"key":"OFT","sha":"10d5bb70000c865496d15e8a740d66ad345b68ab9229334519a3177ae2b6946d","execsha":"1b403667b4a1d3d60d4e78ba9aaa0a145d24404edb2c3fb1ae453f67aab8d5db","commands":["OFT"],"ns":"HGPOFT"}]''')
def sha(b):return hashlib.sha256(b).hexdigest()
folder=Path(sys.argv[1])
scope=(Path(__file__).resolve().parent.parent/'runtime'/'HGP_SCOPE.lsp').read_bytes().decode('utf-8')
def symbol(t, names, prefix):
 return re.sub(r'(?<![\w:\-])('+ '|'.join(re.escape(n) for n in names) +r')(?![\w:\-])',lambda m:prefix+m.group().upper(),t,flags=re.I|re.ASCII)
for m in catalog:
 key=m['key']; origin=folder/('HGP_'+key+'_ORIGINAL.lsp'); target=folder/('HGP_'+key+'_EXEC.lsp')
 raw=origin.read_bytes(); assert sha(raw)==m['sha'],origin
 t=raw.decode('utf-8')
 if key=='TKT_V101':
  assert t.count('(defun c:TKT (')==1
  t=t.replace('(defun c:TKT (','(defun HGP_V101_BODY_3BFC0008 (')+scope
 else:
  if key=='FM':t=re.sub('APF:', 'HGPFM:',t,flags=re.I);t=re.sub(r'\*APF-','*HGPFM-',t,flags=re.I)
  if key=='BAS':t=re.sub('HNLAS:','HGPAS:',t,flags=re.I)
  if key=='LA':
   t=re.sub('LM:','HGPLA:',t,flags=re.I);t=symbol(t,['countblockfield','lengthfield','areafield','buildfieldlist'],'HGPLA:')
  if key=='OFT':t=symbol(t,['get-obj-id','replace-str','update-field-entity','process-ext-dict'],'HGPOFT:')
  for c in m['commands']:t=re.sub(r'(?<![\w:\-])c:'+re.escape(c)+r'(?![\w:\-])',m['ns']+':CMD_'+c,t,flags=re.I|re.ASCII)
 assert not re.search(r'\(defun\s+c:',t,re.I)
 out=t.encode('utf-8');assert sha(out)==m['execsha'],(key,sha(out))
 target.write_bytes(out);print(target.name,sha(out))
