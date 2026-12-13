from pathlib import Path
from zipfile import ZipFile, ZipInfo, ZIP_DEFLATED

output = Path("outputs")
with ZipFile(output / "ClipLink-1.4.1-Pixel.zip") as original:
    worker = original.read("ClipLink/Mac/ClipLink.app/Contents/Resources/ClipLink.js")
launcher = '''#!/bin/sh
cd "$(dirname "$0")" || exit 1
printf '%s\n' '请选择 Windows 导出的配对文件。连接后请保留此终端窗口；按 Control+C 停止同步。'
exec /usr/bin/osascript -l JavaScript ./ClipLink.js
'''.encode()
archive = output / "ClipLink-Mac-Direct.zip"
with ZipFile(archive, "w") as z:
    for name, data, mode in [("启动同步.command", launcher, 0o100755), ("ClipLink.js", worker, 0o100644)]:
        entry = ZipInfo("ClipLink-Mac-Direct/" + name)
        entry.create_system = 3
        entry.external_attr = mode << 16
        z.writestr(entry, data, compress_type=ZIP_DEFLATED)
with ZipFile(archive) as z:
    assert z.testzip() is None
    assert z.read("ClipLink-Mac-Direct/ClipLink.js") == worker
    assert z.getinfo("ClipLink-Mac-Direct/启动同步.command").external_attr >> 16 == 0o100755
