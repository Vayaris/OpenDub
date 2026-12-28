from pathlib import Path
import zipfile,hashlib,sys
folder=Path(sys.argv[1]).resolve()
archive=folder.with_suffix(folder.suffix+'.zip')
with zipfile.ZipFile(archive,'w',compression=zipfile.ZIP_DEFLATED,compresslevel=1) as z:
    for f in sorted(folder.rglob('*')):
        if not f.is_file():continue
        rel=f.relative_to(folder)
        if '__pycache__' in rel.parts or '.locks' in rel.parts or f.name in ['recent.json','language.txt','.lock'] or f.suffix in ('.pdb','.pyc'):continue
        if rel.parts[0]=='Data':continue
        z.write(f,rel.as_posix())
with archive.open('rb') as f: digest=hashlib.file_digest(f,'sha256').hexdigest().upper()
Path('Package.cs').write_text('class Package { public const string Hash="'+digest+'"; }')
Path(str(archive)+'.sha256').write_text(digest+'  '+archive.name+'\n')
print(digest,archive.stat().st_size)
