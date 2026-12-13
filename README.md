# ClipLink

在 Windows 上复制，在 MacBook 上粘贴。反过来也一样。

[![ClipLink 局域网双向剪贴板同步演示，点击观看完整视频](docs/preview.gif)](docs/ClipLink.mp4)

[观看完整演示（25.5 秒 · 1080p）](docs/ClipLink.mp4) · [配对与排障说明](work/package/使用说明.txt)

## 当前进度

两台电脑接入同一个手机热点时，已验证双向纯文本同步。支持中文、表情和多行文本，每条最多 1 MiB。校园网的设备隔离可能阻止连接。

Mac 像素窗口在部分环境下出现过 osascript 意外退出。可尝试直接同步版，实际兼容性仍在验证。演示视频中的操作使用动画复现。

## 首次使用

1. 在 Windows 启动 ClipLink，选择 Mac 能访问的 IPv4 地址，导出配对文件。
2. 私下将配对文件传到 Mac。打开直接同步版的「启动同步.command」，选择配对文件，保留终端窗口。
3. 显示已连接后，在 Windows 复制一行新文字，在 Mac 按 ⌘V。再从 Mac 复制另一行，回 Windows 按 Ctrl+V。

两端通过 TLS 连接，Mac 根据配对文件校验 Windows 公钥。配对文件包含访问密钥，请妥善保管。同步时复制的密码也会传到另一端，关闭 Windows 窗口即可停止共享。

## 从源码构建

在 64 位 Windows 上准备 .NET Framework 4.8 和 Python 3.10 或更高版本。下面的 PowerShell 命令会编译客户端并打包两种启动方式，覆盖本地同名构建产物。请在仓库根目录执行。

```powershell
.\build.ps1
```

成功后，outputs 目录中会出现 ClipLink-1.4.1-Pixel.zip 和 ClipLink-Mac-Direct.zip。Mac 端请在本机解压 ZIP 以保留执行权限。

Windows 源码在 [ClipLink.cs](work/src/ClipLink.cs)，Mac 同步逻辑在 [ClipLink.js](work/package/Mac/ClipLink.js)，图形窗口在 [Window.js](work/package/Mac/Window.js)。
