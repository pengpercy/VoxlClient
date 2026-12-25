<div align="center">

<img src="src/VoxlClient/Assets/app_icon_macos.png" alt="VoxlClient Logo" width="128" height="128" />

# VoxlClient

**轻量、丝滑的 [tembo/voxl](https://github.com/tembo/voxl) 跨平台原生桌面客户端**

告别浏览器标签页与快捷键冲突，在一个原生、紧凑的桌面工作台中管理并控制你所有的 Linux VPS 与 macOS Voxl 远程主机。

<p>
  <a href="https://github.com/pengpercy/VoxlClient/releases/latest"><img src="https://img.shields.io/github/v/release/pengpercy/VoxlClient?style=flat-square&amp;color=21A366" alt="最新发布版本" /></a>
  <img src="https://img.shields.io/badge/Decoder-VideoToolbox%20%7C%20Media%20Foundation%20%7C%20FFmpeg-334155?style=flat-square" alt="Decoders" />
  <img src="https://img.shields.io/badge/Platform-macOS%20%7C%20Windows%20%7C%20Linux-475569?style=flat-square" alt="Platforms" />
  <a href="https://github.com/pengpercy/VoxlClient/actions"><img src="https://img.shields.io/github/actions/workflow/status/pengpercy/VoxlClient/ci.yml?style=flat-square&amp;label=CI" alt="CI Status" /></a>
</p>

<p>
  <a href="README.md">English</a> · <strong>简体中文</strong>
</p>

<p>
  <a href="https://github.com/pengpercy/VoxlClient/releases/latest">下载安装</a> ·
  <a href="#核心特性">核心特性</a> ·
  <a href="#支持平台">支持平台</a> ·
  <a href="#快捷键">快捷键</a> ·
  <a href="#本地运行">本地运行</a>
</p>

</div>

---

## 产品简介

[tembo/voxl](https://github.com/tembo/voxl) 提供了极其流畅的低延迟 H.264 远程桌面串流体验，但原生仅面向浏览器访问。**VoxlClient** 基于 `.NET 11 + Avalonia 12 + NativeAOT` 打造，将其完整带入原生桌面端：

- **无浏览器束缚**：完整捕获所有快捷键（`Cmd/Ctrl+W`、`Cmd/Ctrl+T`、`Esc`、`F11` 等），零浏览器引擎体积开销。
- **全平台原生 H.264 多条带硬件解码**：直接调用系统底层解码管线，低延迟、低 CPU 占用。
- **本地优先的多主机管理**：参考 macOS Windows App 的卡片式设备管理界面，自动缓存真实远程桌面缩略图，支持收藏、搜索与丝滑过渡动画。

---

## 核心特性

### 原生 H.264 多条带解码引擎
- **macOS**：直接调用 Apple **VideoToolbox** 硬件解码（直出 `32BGRA`，零 CPU 色彩转换；启用 `Network.framework` 原生支持 TLS 1.3）。
- **Windows**：原生 **Media Foundation** H.264 MFT 低延迟解码（兼容 Win7–Win11，可自动回退 FFmpeg）。
- **Linux**：动态加载系统 `libavcodec`（零额外体积捆绑）。

### 流畅的远程桌面交互
- **免协议前缀自动探测**：添加主机时直接填写 `my-vps:6901`，无需输入 `http://` 或 `ws://`，连接时自动优先探测 `wss://`（TLS 1.3）并按需无缝回退到 `ws://`。
- **自然比例远程光标**：双线性重采样并按显示器缩放比例自适应，解决高分屏光标偏大问题。
- **完整键鼠、IME 与双向剪贴板**：X11 Keysym 映射（自动将 macOS `Command` 映射为 Linux `Control`）、中文输入法透传、粘贴前自动同步本地剪贴板。
- **沉浸式全屏与自动隐藏工具栏**：打开设备默认进入全屏，顶部毛玻璃工具栏数秒后平滑上滑隐藏，鼠标移至顶部停顿自动滑出，支持点击图钉按钮固定显示；实时展示 FPS、码率与解码耗时。

### 原生三端细节打磨
- 支持 **简体中文 / English** 双语界面（自动跟随系统语言 + 一键切换），完整支持 macOS 原生顶部菜单栏双语实时刷新。
- 深度适配三端窗口外观：macOS 原生侧边栏磨砂 + 居中交通灯、Windows 10/11 扩展标题栏与无白边缩放帧、Linux X11 CSD 自动识别左右窗口按钮布局与圆角。
- 单实例启动防多开与全量裁剪 NativeAOT Release 产物。

---

## 支持平台

| 平台 | 架构 / 兼容 | 发布格式 |
| :--- | :--- | :--- |
| **macOS** (12.0+) | `osx-arm64`, `osx-x64` | `.dmg`, `.zip` |
| **Windows** (7 / 10 / 11) | `win-x64`, `win-arm64`, `win7-x64` | `.zip` |
| **Linux** (glibc 2.31+) | `linux-x64`, `linux-arm64` | `.AppImage`, `.deb`, `.rpm` |

---

## 快捷键

| 快捷键（macOS / Windows & Linux） | 功能 |
| :--- | :--- |
| `⌘N` | 添加新设备 |
| `⌘R` | 刷新设备列表与缩略图 |
| `⌥⌘S` | 显示/隐藏侧边栏 |
| `⌘1` / `⌘2` | 切换缩略图 / 列表视图 |
| `F11` / `⌃⌘F` | 切换全屏 |
| `⇧⌘K` | 请求 H.264 关键帧 (`kf`) |

---

## 本地运行

需要 **.NET 11 SDK**（`11.0.100`，通过 `mise` / `global.json` 管理）。

```bash
dotnet test VoxlClient.sln
dotnet run --project src/VoxlClient/VoxlClient.csproj
```

---

## 开源协议

[MIT](LICENSE)
