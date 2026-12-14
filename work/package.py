from pathlib import Path
from zipfile import ZipFile, ZipInfo, ZIP_DEFLATED
import shutil
from hashlib import sha256

base=Path('work/package')
out=Path('outputs')
out.mkdir(exist_ok=True)
items={
    'Windows/ClipLink.exe':base/'Windows/ClipLink.exe',
    'Windows/ClipLink.cs':Path('work/src/ClipLink.cs'),
    'Mac/ClipLink.command':base/'Mac/ClipLink.command',
    'Mac/ClipLink.app/Contents/Info.plist':base/'Mac/Info.plist',
    'Mac/ClipLink.app/Contents/MacOS/ClipLink':base/'Mac/launcher.sh',
    'Mac/ClipLink.app/Contents/Resources/Window.js':base/'Mac/Window.js',
    'Mac/ClipLink.app/Contents/Resources/ClipLink.js':base/'Mac/ClipLink.js',
    'Mac/ClipLink.app/Contents/Resources/hero.png':base/'Mac/hero.png',
    'Mac/ClipLink.app/Contents/Resources/ClipLink.icns':base/'Mac/ClipLink.icns',
    '使用说明.txt':base/'使用说明.txt'
}
for mode,count in [('idle',2),('live',12),('off',1)]:
    for frame in range(count):
        name=f'{mode}-{frame}.png'
        items['Mac/ClipLink.app/Contents/Resources/'+name]=base/'Mac'/name
for name in ['创建配对.command','加入配对.command']:
    items['Mac/'+name]=base/'Mac/peer.command'
for arch in ['arm64','amd64']:
    items['Mac/peer-'+arch]=base/'Mac'/('peer-'+arch)
items['Mac/源码/peer.go']=Path('work/src/peer.go')
items['Mac/源码/peer_test.go']=Path('work/src/peer_test.go')
archive=out/'ClipLink-1.5.zip'
with ZipFile(archive,'w') as z:
    for name, path in items.items():
        info=ZipInfo('ClipLink/'+name)
        info.create_system=3
        executable=name.endswith('.command') or '/MacOS/' in name or name.startswith('Mac/peer-')
        info.external_attr=(0o100755 if executable else 0o100644)<<16
        data=path.read_bytes()
        if name.startswith('Mac/') and path.suffix in {'.plist','.js','.command','.sh'}:data=data.replace(b'\r\n',b'\n')
        z.writestr(info,data,compress_type=ZIP_DEFLATED)
with ZipFile(archive) as z:
    assert z.testzip() is None and len(z.namelist())==len(items)
    assert z.getinfo('ClipLink/Mac/ClipLink.command').external_attr>>16 & 0o111 == 0o111
    assert sha256(z.read('ClipLink/Windows/ClipLink.exe')).digest()==sha256(items['Windows/ClipLink.exe'].read_bytes()).digest()
    assert b'\r' not in z.read('ClipLink/Mac/ClipLink.command')
    assert z.getinfo('ClipLink/Mac/ClipLink.app/Contents/MacOS/ClipLink').external_attr>>16 & 0o111 == 0o111
    assert z.read('ClipLink/Mac/ClipLink.app/Contents/Resources/hero.png')==(base/'Mac/hero.png').read_bytes()
    for name in ['创建配对.command','加入配对.command','peer-arm64','peer-amd64']:
        item='ClipLink/Mac/'+name
        assert z.getinfo(item).external_attr>>16 & 0o111 == 0o111
        if name.startswith('peer-'):
            assert z.read(item)[:4]==bytes.fromhex('cffaedfe')
        else:
            assert b'\r' not in z.read(item)
print('PASS: release archive, Mac launcher permissions and Windows executable integrity')
