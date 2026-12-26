"""Produce reproducible component boundaries and signed offline payloads."""
import sys, json, hashlib, struct
from pathlib import Path
from zipfile import ZipFile, ZIP_DEFLATED

src, full, out = map(Path,sys.argv[1:4])
version, mode = sys.argv[4:]
reuse=mode=='rebuild'
if reuse:mode='core'
work=out.parent/'.cache'/'packages'
work.mkdir(exist_ok=True,parents=True)
out.mkdir(exist_ok=True,parents=True)
packs=out/'Components'
packs.mkdir(exist_ok=True)
def digest(path):
    with path.open('rb') as f: return hashlib.file_digest(f,'sha256').hexdigest()
def payload(kind):
    if kind=='base': return out/f'QuickDict-{version}-Windows-x64.zip'
    return packs/(kind+'.qdpkg')
def build(kind, files):
    z=payload(kind)
    with ZipFile(z,'w',ZIP_DEFLATED,compresslevel=3) as a:
        for path,name in sorted(files,key=lambda x:x[1]):
            a.write(path, 'QuickDict/'+name)
    index(kind,kind)
def index(kind, label):
    files=[]
    z=payload(kind)
    with z.open('rb') as raw, ZipFile(z) as a:
        for item in a.infolist():
            if not item.filename.startswith("QuickDict/"): continue
            raw.seek(item.header_offset+26)
            n,e=struct.unpack('<HH',raw.read(4))
            with a.open(item) as f: h=hashlib.file_digest(f,'sha256').hexdigest()
            files.append(dict(path=item.filename[10:],start=raw.tell()+n+e,packed=item.compress_size,size=item.file_size,hash=h))
    m=dict(version=version if kind=='base' else '1.0',files=files,hash=digest(z),length=z.stat().st_size)
    if label!='manifest': m['kind']=kind
    if kind=='hy':
        m['asset']=dict(FileName="Hy-MT1.5-1.8B-1.25bit.gguf",Length=461860704,
            Url="https://huggingface.co/AngelSlim/Hy-MT1.5-1.8B-1.25bit-GGUF/resolve/1bed36c0a8f5a0eddf77987b02ba66d4c268aca2/Hy-MT1.5-1.8B-1.25bit.gguf",
            Hash="93e025c93cc082e73a3f142b757623a8b9cf541c020a8013ca4ee669556860ab")
    target=out if label=='manifest' else work
    (target/(label+'.json')).write_text(json.dumps(m,separators=(',',':')),encoding='utf8')
def seal(kind):
    with ZipFile(payload(kind),'a',ZIP_DEFLATED) as a:
        for ext in ('json','sig'): a.write(work/(kind+'.'+ext),'signed/'+kind+'.'+ext)
if mode=='extras':
    optional=work.parent/'optional'
    extras={
        'hy':['worker.exe','llama-LICENSE.txt','Tencent-LICENSE.txt','Notice.txt'],
        'ocr':['ocr.exe','det.onnx','rec.onnx','keys.txt','onnxruntime.dll','onnxruntime_providers_shared.dll',
               'msvcp140.dll','msvcp140_1.dll','vcruntime140.dll','vcruntime140_1.dll','LICENSE','ThirdPartyNotices.txt',
               'MODEL_LICENSES.md','RapidOCR-LICENSE.txt']}
    for kind,items in extras.items():
        build(kind,[(optional/kind/n,kind+'/'+n) for n in items])
elif mode=='seal-extras':
    for kind in ('hy','ocr'):seal(kind)
elif mode=='split':
    groups={'translation':[],'voice':[],'runtime':[]}
    for folder in ['translation','voice']:
        for f in (full/folder).rglob('*'):
            if not f.is_file() or '__pycache__' in f.parts or f.suffix in ['.pyc','.log']:continue
            kind=folder
            if folder=='voice' and f.parent==full/folder:kind='runtime'
            groups[kind].append((f,f.relative_to(full).as_posix()))
    for kind,items in groups.items():
        if not items: raise ValueError(kind)
        build(kind,items)
elif mode=='core':
    files=[(src/n,n) for n in ['QuickDict.exe','README.md','speak.py','translate.py']]
    files.extend((p,p.relative_to(src).as_posix()) for p in (src/'assets').iterdir() if p.is_file() and p.suffix!='.gz')
    for kind in ['translation','voice','runtime']:
        if not reuse: seal(kind)
        for ext in ['json','sig']:
            n=kind+'.'+ext
            files.append((work/n,'assets/stock/'+n))
    build('base',files)
elif mode=='finish':
    seal('base')
    index('base','manifest')

elif mode=='offline':
    target=out/f'QuickDict-{version}-Offline.zip'
    with ZipFile(target,'w') as z:
        for f in [out/f'QuickDict-{version}-Setup.exe',*(payload(k) for k in ('runtime','translation','voice'))]:
            z.write(f,f.relative_to(out).as_posix())
    with ZipFile(target) as z:
        if z.testzip() is not None:
            raise ValueError('Offline archive verification failed')
