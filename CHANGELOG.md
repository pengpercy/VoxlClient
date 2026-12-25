# Changelog

## 0.1.1 - 2026-12-26

### 中文
- 新增自动更新功能（参照 Downio）：支持 GitHub Releases 自动检查、更新说明展示、SHA-256 校验、下载进度与跨平台自动替换重启。
- macOS 原生应用菜单及帮助菜单新增「检查更新...」入口，启动后静默检查新版本。
- 移除窗口顶栏的语言切换按钮，默认语言严格跟随系统（中文系统显示中文，其余显示英文）。

### English
- Added automatic update support (inspired by Downio): GitHub Releases checks, release notes dialog, SHA-256 verification, streaming download progress, and cross-platform in-place swap and relaunch.
- Added "Check for Updates..." to the macOS native application menu and Help menu, with silent background checks on startup.
- Removed the toolbar language toggle button; UI language now strictly follows the system locale (Chinese for `zh*` locales, English otherwise).

## 0.1.0 - 2026-12-26

### 中文
- 首个公开版本：面向 [tembo/voxl](https://github.com/tembo/voxl) 的跨平台原生桌面客户端（.NET 11 + Avalonia 12 + NativeAOT）。
- 原生 H.264 多条带视频解码：macOS VideoToolbox 硬件解码、Windows Media Foundation H.264 MFT、Linux 动态 `libavcodec`。
- 完整远程交互：免协议前缀自动探测（TLS 1.3 `wss://` → `ws://`）、自适应缩放远程光标、X11 Keysym 键盘映射（macOS Command ↔ Linux Control）、IME 输入、双向剪贴板、多显示器切换与动态分辨率。
- Windows App 风格设备管理界面：真实远程桌面缩略图自动缓存、收藏/搜索/排序、缩略图与列表视图平滑过渡、默认全屏与可固定自动隐藏顶部工具栏、中英双语界面与 macOS 原生菜单栏。
- 完整跨平台打包与 CI：支持 macOS (`osx-arm64`/`osx-x64`)、Windows (`win-x64`/`win-arm64`/`win7-x64`) 与 Linux (`linux-x64`/`linux-arm64`)。

### English
- Initial public release of the native cross-platform desktop client for [tembo/voxl](https://github.com/tembo/voxl) (.NET 11 + Avalonia 12 + NativeAOT).
- Native multi-stripe H.264 decoding: macOS VideoToolbox hardware decoder, Windows Media Foundation H.264 MFT, and Linux dynamic `libavcodec`.
- Full remote interaction: scheme-less auto protocol detection (`wss://` TLS 1.3 → `ws://`), DPI-aware remote cursor scaling, X11 Keysym mapping (macOS Command ↔ Linux Control), IME input, bidirectional clipboard sync, multi-display switching, and dynamic resolution scaling.
- Polished Windows App-inspired dashboard with automatic live desktop thumbnails, favorites/search/sorting, smooth Grid/List transitions, full-screen sessions with pinnable auto-hiding glass HUD, bilingual Chinese/English UI, and localized macOS native menu bar.
- Full CI & release packaging for macOS (`osx-arm64`/`osx-x64`), Windows (`win-x64`/`win-arm64`/`win7-x64`), and Linux (`linux-x64`/`linux-arm64`).
