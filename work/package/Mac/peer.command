#!/bin/bash
cd "$(dirname "$0")" || exit 1
case "$(/usr/bin/uname -m)" in
  arm64) peer=./peer-arm64 ;;
  x86_64) peer=./peer-amd64 ;;
  *) echo "未识别的 Mac 芯片"; exit 1 ;;
esac
case "$0" in
  *创建配对.command) exec "$peer" host ;;
esac
printf '%s\n' '将另一台电脑导出的 JSON 文件从访达拖到这里，按回车确认。' '请保持窗口打开，按 Control+C 停止。'
IFS= read -r file
file="${file% }"
file="${file#\'}"
file="${file%\'}"
file="${file#\"}"
file="${file%\"}"
if [[ ! -f "$file" ]]; then
    file="${file//\\/}"
fi
if [[ ! -f "$file" ]]; then
    echo '找不到文件，请重新打开「加入配对」并拖入一个配对文件。'
    exit 1
fi
exec "$peer" join "$file"
