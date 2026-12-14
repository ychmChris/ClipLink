# ClipLink

在一台电脑上复制，在另一台电脑上粘贴。ClipLink 1.5 新增 Windows 与 Windows、Mac 与 Mac 之间的双向纯文本同步。

[![ClipLink 局域网双向剪贴板同步演示，点击观看完整视频](docs/preview.gif)](docs/ClipLink.mp4)

[观看完整演示（25.5 秒 · 1080p）](docs/ClipLink.mp4) · [配对与排障说明](work/package/使用说明.txt)

## 当前进度

两台电脑接入同一个手机热点时，已验证双向纯文本同步。支持中文、表情和多行文本，每条最多 1 MiB。校园网的设备隔离可能阻止连接。

同平台同步已通过本机 TLS 回环测试，使用模拟剪贴板。两台 Windows 或两台 Mac 的真机联测仍待完成。演示视频中的操作使用动画复现。

Mac 像素窗口在部分环境下出现过 osascript 意外退出。推荐用下方独立终端入口，支持 Apple 芯片和 Intel，不依赖 osascript。

## 首次使用

任选一台创建配对，将生成的 JSON 私下传给另一台，再在另一台加入。

| 系统 | 创建配对 | 加入配对 |
| --- | --- | --- |
| Windows | 在 ClipLink.exe 选择可互访的 IP，点击「导出配对文件」 | 点击「导入配对文件」，选择收到的 JSON |
| Mac | 双击「创建配对.command」，在下载目录找到 JSON | 双击「加入配对.command」，将 JSON 拖入终端并按回车 |

保持两端窗口打开。出现「已连接」后复制一行新文字，在另一台按 Ctrl+V 或 ⌘V。Mac 终端版按文本变化同步，重复复制相同内容不会再次发送。

两端通过 TLS 连接，加入端根据配对文件校验创建端公钥。配对文件包含访问密钥，请妥善保管。同步时复制的密码也会传到另一端。关闭 Windows 窗口或在 Mac 终端按 Control+C 可停止共享。

## 从源码构建

在 64 位 Windows 上准备 .NET Framework 4.8、Python 3.10+ 和 Go 1.24+。下面的 PowerShell 命令会编译并测试两个平台的同步逻辑，打包应用并覆盖本地同名构建产物。请在仓库根目录执行。

```powershell
.\build.ps1
```

成功后，outputs 目录中会出现 ClipLink-1.5.zip 和旧版兼容包 ClipLink-Mac-Direct.zip。使用 1.5 新功能请选前者。Mac 端请在本机解压 ZIP 以保留执行权限。

Windows 源码在 [ClipLink.cs](work/src/ClipLink.cs)，Mac 独立程序在 [peer.go](work/src/peer.go)，图形窗口在 [Window.js](work/package/Mac/Window.js)。
