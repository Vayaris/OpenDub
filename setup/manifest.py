"""Generate a file-only removal list and portable integrity manifest for a clean V1 payload."""
from pathlib import Path
import hashlib,sys,zipfile

root=Path('payload')
with zipfile.ZipFile(sys.argv[1]) as archive:
    entries=set(archive.namelist())
    actual={p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file()}
    if actual!=entries or any(p.startswith('Data/') for p in entries):
        raise SystemExit('Extract the release ZIP into an empty payload directory.')
    with open('files.nsh','w',encoding='utf-8') as removal,open('manifest.txt','w',encoding='utf-8') as manifest:
        for name in sorted(entries):
            if any(c in name for c in '$"*?\\:') or '..' in name or name.startswith('/'):
                raise ValueError(name)
            content=(root/name).read_bytes()
            if content!=archive.read(name):raise ValueError(name)
            print(hashlib.sha256(content).hexdigest().upper(),name,sep='  ',file=manifest)
            print('Delete "$INSTDIR\\'+name.replace('/','\\')+'"',file=removal)
        for folder in sorted((p for p in root.rglob('*') if p.is_dir()),key=lambda p:-len(p.parts)):
            print('RMDir "$INSTDIR\\'+str(folder.relative_to(root))+'"',file=removal)
with open(sys.argv[1],'rb') as binary:
    digest=hashlib.file_digest(binary,'sha256').hexdigest().upper()
Path('Package.cs').write_text('class Package { public const string Hash="'+digest+'"; }')
