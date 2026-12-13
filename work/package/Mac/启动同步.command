#!/bin/sh
cd "$(dirname "$0")" || exit 1
printf '%s
' '请选择 Windows 导出的配对文件。连接后请保留此终端窗口；按 Control+C 停止同步。'
exec /usr/bin/osascript -l JavaScript ./ClipLink.js
