# Changelog

## 0.2.17 - 2026-12-31

### 中文
- 修复 Linux 检查更新后结果窗口过小、标题和按钮被裁切的问题。窗口调整到目标尺寸后会重新居中。

### English
- Fixed clipped headings and buttons in the Linux update dialog. The window now recenters once it reaches the requested size.

## 0.2.16 - 2026-12-31

### 中文
- 设备缩略图增加平滑的悬停放大和复原动画。
- 远程桌面连接和重连背景跟随应用主题，提前应用窗口主题并在首帧准备完成后显示画面。
- 统一各更新阶段的 Logo 尺寸及垂直位置，避免切换时跳动。

### English
- Added smooth hover zoom and return animations to device thumbnails.
- Matched remote desktop connection and reconnection backgrounds to the application theme and applied the window theme before showing the session.
- Unified logo size and vertical positioning across update stages.

## 0.2.15 - 2026-12-31

### 中文
- 将 `AwAUI.Desktop.App` 从 `0.3.29` 升级至 `0.4.0`，修复 Windows 11 未最大化窗口下悬停最大化按钮无法弹出 Snap Layouts 的问题（AwAUI/AwAUI#289）。

### English
- Upgraded `AwAUI.Desktop.App` from `0.3.29` to `0.4.0`, fixing Windows 11 Snap Layouts not appearing when hovering the maximize button in normal (unmaximized) window state (AwAUI/AwAUI#289).

## 0.2.14 - 2026-12-30

### 中文
- 统一检查更新、下载、解压和待安装窗口的布局与尺寸，优化 Logo、进度条、下载状态及操作按钮的对齐。
- 调整更新日志窗口布局，支持滚动查看基本 Markdown 标题和列表，并保留自定义镜像设置。
- 镜像地址输入框使用与设备编辑窗口一致的圆角边框样式，去除 Fluent 默认底部强调线。
- 解压期间禁用取消和关闭操作，阶段切换时避免重复调整窗口尺寸。

### English
- Unified the layout and dimensions of the checking, downloading, extracting and ready-to-install dialogs.
- Refined the release notes dialog with scrollable basic Markdown headings and lists and the existing custom mirror option.
- Matched the mirror address field to the other rounded input fields and removed the Fluent bottom accent line.
- Disabled cancellation and closing during extraction and avoided redundant window resizing between stages.

## 0.2.13 - 2026-12-30

### 中文
- 自动更新新增 gh-proxy.com 镜像。设置与检查更新窗口支持自定义 HTTPS 镜像地址，并保留官方 SHA-256 校验与下载失败回退机制。
- 更新日志窗口调整为 720 × 640，支持拖动调整大小与正文区域自动伸缩。
- 调整更新进度窗口中 Logo 的垂直对齐位置，优化下载进度刷新与平滑过渡，下载和准备安装使用连续进度。

### English
- Added gh-proxy.com to automatic update mirrors and a shared custom HTTPS mirror editor in Settings and the update dialog, with official SHA-256 verification and download fallback.
- Enlarged the release notes dialog to 720 × 640 with resizing and flexible release notes.
- Improved logo alignment and progress transitions in the update window, with continuous progress across downloading and preparation.

## 0.2.12 - 2026-12-30

### 中文
- 窗口按钮位于右侧时，主窗口标题栏高度和收起后的侧边栏宽度从 44px 缩至 40px。搜索框和导航图标保持原有大小并重新居中。

### English
- When window controls are on the right, the main title bar height and collapsed sidebar width now measure 40 px instead of 44 px. The search field and navigation icons keep their original sizes and are centered in the new layout.

## 0.2.11 - 2026-12-30

### 中文
- 更新下载新增中国大陆镜像加速。下载带 SHA-256 校验值的安装包前，客户端通过 `ipinfo.io/country` 查询网络出口地区。仅当结果为 `CN` 时，依次尝试 `githubproxy.cc`、`ghfast.top` 和 GitHub。其他地区或查询失败时直接使用 GitHub。
- 版本信息和校验值直接来自 GitHub。镜像超时、下载失败或校验不一致时自动切换来源，主动取消下载则停止重试。

### English
- Update downloads now support mirrors in mainland China. For packages with a SHA-256 digest, VoxlClient queries `ipinfo.io/country` for the network exit country. Only a `CN` result enables `githubproxy.cc`, followed by `ghfast.top` and GitHub. Other regions and failed lookups use GitHub directly.
- Version information and checksums come directly from GitHub. Timeouts, download errors and checksum mismatches trigger fallback. Cancelling stops all retries.

## 0.2.10 - 2026-12-29

### 中文
- Linux 的 DEB 和 RPM 安装版支持应用内更新。客户端会匹配安装格式和处理器架构，校验下载包，并在安装时请求系统授权。旧版用户需先手动安装本版。
- 窗口按钮位于右侧时，主窗口标题栏高度与收起后的侧边栏宽度统一为 44 px。

### English
- DEB and RPM installations now support in-app updates. VoxlClient selects the matching package and architecture, verifies the download, and requests system authorization to install. Users of older DEB and RPM versions need to install this release manually.
- When window controls are on the right, the main title bar and collapsed sidebar now share the same 44 px dimension.

## 0.2.9 - 2026-12-29

### 中文
- 精简远程桌面连接中遮罩：连接中仅显示 `#508252` 旋转加载动画（`.spinner`）、设备名称与状态文字，不再显示「立即重试」按钮；仅在断开 / 等待自动重连 / 连接失败时才显示「立即重试」。

### English
- Simplified the remote session connecting overlay: shows only a clean `#508252` spinning loader (`.spinner`), session name, and status while connecting; the "Retry Now" button now appears only when disconnected, waiting to retry, or failed.

## 0.2.8 - 2026-12-29

### 中文
- 重连体验升级（对齐原版 Avalonia）：远程桌面连接重试提示改为屏幕正中半透明遮罩卡片，显示实时每秒递减倒计时、具体断开原因与「立即重试」按钮；新增 10 秒连接超时与断连发送队列清理。
- 新增 **VNC (RFB 3.3 / 3.8)** 内置纯托管 C# 客户端（零外部依赖、原生兼容 NativeAOT），支持无密码 / VNC 密码认证、`Raw` / `CopyRect` / `Hextile` / `Zlib` / `DesktopSize` 编码、键鼠滚轮与剪贴板。
- 新增 **RDP (FreeRDP 3)** 窗口内嵌支持：引入极简无头 FreeRDP 3 与 ABI 稳定 C shim（`native/voxl_freerdp`），通过 `NativeLibrary.TryLoad` 动态加载并已接入 macOS / Linux CI 打包（含 `@rpath` OpenSSL 3 自包含分发）；已完成与 `tencent` 实机 `xrdp` 及 `Xvnc` 的端到端联调。
- 添加 / 编辑设备界面同步新增协议选择器（`Voxl (H.264)` / `VNC (RFB)` / `RDP (FreeRDP)`）、动态地址占位符、RDP 域（Domain）字段、协议后端状态说明与设备卡片/列表协议角标。

### English
- Reconnect UX upgrade (matching original Avalonia): centered modal reconnect card with real 1-second countdown, disconnect reason, "Retry Now" button, 10s per-attempt connect timeout, and outbound queue draining.
- Added built-in pure managed C# **VNC (RFB 3.3 / 3.8)** client (zero external dependencies, NativeAOT-compatible) supporting None / VNC Auth, Raw / CopyRect / Hextile / Zlib / DesktopSize encodings, input, and clipboard.
- Added in-window **RDP (FreeRDP 3)** support via a minimal headless FreeRDP 3 build and ABI-stable C shim (`native/voxl_freerdp`) loaded dynamically with `NativeLibrary.TryLoad`, bundled automatically in macOS & Linux CI (including self-contained `@rpath` OpenSSL 3 on macOS).
- Updated Add/Edit device dialog with protocol selector (`Voxl (H.264)` / `VNC (RFB)` / `RDP (FreeRDP)`), dynamic address placeholder, RDP Domain field, protocol backend status, and card/list protocol badges.

## 0.2.7 - 2026-12-29

### 中文
- 修复 macOS 切换主题后窗口左上角红黄绿交通灯按钮可能上移、与侧边栏切换按钮不在同一水平线的问题：在 `App.ApplyTheme` 更新窗口外观后立即及布局后（`Post` + `80ms`）调用 `MacTitleBarInsets.RecenterTrafficLights` 重新居中对齐。

### English
- Fixed macOS traffic-light window buttons shifting upward and losing alignment with the sidebar toggle button after theme changes by calling `MacTitleBarInsets.RecenterTrafficLights` immediately and after AppKit re-layout (`Post` + `80ms`) in `App.ApplyTheme`.

## 0.2.6 - 2026-12-28

### 中文
- 修复 macOS「跟随系统」主题误判为浅色的问题：新增 `MacAppearance.IsSystemDark()` 直接读取 `NSUserDefaults` 中的 `AppleInterfaceStyle`，避免启动早期或毛玻璃窗口下 `NSApp.effectiveAppearance` 返回过时状态，并在窗口激活时自动复查。
- 修复设备列表右键打开菜单时选中/悬停绿色边框消失的问题：菜单打开期间为对应卡片/列表行保留 `2px` `#508252` 高亮边框（`.menuOpen`）。

### English
- Fixed macOS "Follow System" theme misreporting Light mode when Dark mode is active: added `MacAppearance.IsSystemDark()` reading `AppleInterfaceStyle` directly from `NSUserDefaults` and re-checking on window activation.
- Kept the `2px` `#508252` highlight border visible on the target device card/list row while its context menu is open (`.menuOpen`).

## 0.2.5 - 2026-12-28

### 中文
- 升级 **`AwAUI.Desktop.App`** 至 **`0.3.29`**，包含 Win32 顶部缩放热区不再抢占窗口按钮（#289）、最大化 DPI 缝隙修复（#229）、Win32 拖放 COM 生命周期修复（#294）与 NativeAOT `PublishAot` 范围收敛（#288）。
- 在右置按钮布局（Windows / Linux）恢复原版顶部极光渐变背景（`HeaderBrush` + 半透明 `--workspace`），并柔和延伸至整个窗口及正文区域。
- 修复 Linux 设置窗口与更新窗口顶部圆形窗口按钮偏上贴顶的问题，改为垂直居中对齐。

### English
- Upgraded **`AwAUI.Desktop.App`** to **`0.3.29`**, bringing fixes for Win32 top resize border vs caption buttons (#289), maximized DPI gap (#229), Win32 drag-drop COM lifetime (#294), and scoped NativeAOT `PublishAot` propagation (#288).
- Restored the signature Aurora gradient backdrop (`HeaderBrush` + translucent `--workspace`) on right-button layouts (Windows / Linux), softly extending across the title bar, sidebar, and workspace body.
- Fixed vertical centering of Linux circular window buttons in the Settings and Update window title bars.

## 0.2.4 - 2026-12-28

### 中文
- 设备卡片和列表行的悬停边框加粗至 2 像素，保持内容位置不变。
- macOS 窗口材质跟随应用主题，改善系统深色、应用浅色时侧边栏偏暗的问题。
- 固定图标、样式和语言资源名称，修复部分 macOS 安装包启动时闪退的问题，并在打包前检查资源。

### English
- Thicken hover borders on device cards and list rows to 2 px without shifting their contents.
- Match macOS window material to the app theme so the light sidebar stays light in system dark mode.
- Fix a startup crash in affected macOS builds by giving embedded resources stable names and checking them before packaging.

## 0.2.3 - 2026-12-28

### 中文
- 远程工具栏可通过手柄沿四边拖动，上下横排、左右竖排。空闲时自动收起，鼠标靠近停靠边缘时滑出。固定实时数据栏宽度，避免刷新时按钮跳动。
- macOS 使用原生远程光标，改进系统标题栏与远程画面之间的光标切换。工具栏和视频黑边上的点击不会转发到远端。
- 统一设备和更新对话框中的取消按钮边框，适配浅色与深色主题。

### English
- Drag the remote toolbar by its grip to dock on any edge. It changes orientation, hides when idle and slides back as the pointer approaches. Fixed-width statistics keep the controls steady.
- Use native macOS cursors and improve pointer transitions at the window title bar. Keep toolbar and letterbox clicks local.
- Match Cancel button borders to the light and dark themes in device and update dialogs.

## 0.2.2 - 2026-12-28

### 中文
- **Linux 窗口外观全面对齐原版**：自绘 `24×24` 圆形矢量 SVG 窗口按钮（最小化 / 最大化 / 关闭）；启用 `TransparentBackground` 并将 `:root[data-aw-fluent]` 设为透明，修复圆角外侧被默认底色填满的问题；调整窗口四角为 `8px` 圆角并搭配柔和阴影（`0 3px 10px rgba(0,0,0,.18)`），无合成器或最大化时自动保持直角。
- **右置按钮布局（Linux / Windows）优化**：顶栏与侧栏背景融为一体，右侧正文区域左上角恢复 `12px` 圆角与分隔线；顶栏左上角改用汉堡菜单与返回箭头图标。
- **侧边栏折叠动画修复**：`.rail .side` 固定锚定 `left: 0` 并保持固定左内边距，彻底消除收起侧边栏时图标闪烁并从右往左回滑的问题。
- **Windows 窗口按钮与顶栏优化**：清零 `.captionButton` 默认圆角并移除间隙，改为锐利 `1px` 细线矢量图标，最大化状态切换为双矩形叠加还原图标（`WinRestore`），保留原生 `HTMAXBUTTON` 区域以支持 Win11 Snap Layouts；顶栏高度调整为 `42px`。
- **右键菜单改进**：恢复紧凑尺寸（`min-width: 116px`、`height: 24px`、`font-size: 12px`）；「连接 / 断开连接」项根据当前会话状态动态切换并支持直接关闭对应会话窗口。

### English
- **Linux window chrome parity**: replaced Unicode caption glyphs with crisp `24×24` circular SVG window buttons; enabled `TransparentBackground` and cleared `:root[data-aw-fluent]` background so rounded corners cut cleanly; tuned window corners to `8px` with a soft shadow (`0 3px 10px rgba(0,0,0,.18)`), gracefully falling back to square edges when uncomposited or maximized.
- **Right-button layout (Linux / Windows)**: unified top bar and sidebar background, restored the `12px` rounded top-left corner and hairline border on the workspace pane, and switched the top-left icons to a hamburger menu and arrow back.
- **Sidebar collapse animation fix**: pinned `.rail .side` to `left: 0` with constant horizontal padding so nav icons stay stationary instead of jumping and sliding back when collapsing.
- **Windows caption buttons & title bar**: removed default border radius and gaps for flush sharp-cornered buttons, added crisp `1px` SVG glyphs with overlapping-square restore icon (`WinRestore`) when maximized, kept native `HTMAXBUTTON` hit-test regions for Win11 Snap Layouts, and increased top bar height to `42px`.
- **Context menu polish**: restored compact sizing (`min-width: 116px`, `24px` rows, `12px` font) and made Connect / Disconnect dynamic based on active session state.

## 0.2.1 - 2026-12-28

### 中文
- 修复 macOS 应用图标未保留安全边距的问题：`App.cs` 在 macOS 上改为加载带透明安全边距的 `app_icon_macos.png`，避免 AwAUI 的 `setApplicationIconImage:` 用满铺图标覆盖 `App.icns`。
- 图标描边粗细回调至 `1.1`，与原版视觉重量一致。
- 校准深浅主题层次配色：侧边栏叠加半透明 `--side-mac`（保留原生毛玻璃并恢复 `#343437` / `#ecf2f6` 明度），标题栏补齐独立 `--toolbar`（深色 `#262626` / 浅色 `#eef2f6`）。
- 修正更新弹窗及非 macOS 顶栏应用 Logo 的 Flex 缩放与垂直对齐。

### English
- Fixed macOS Dock icon missing its transparent safe margin: `App.cs` now loads `app_icon_macos.png` on macOS so AwAUI's `setApplicationIconImage:` no longer replaces `App.icns` with the full-bleed Windows/Linux icon.
- Restored SVG icon stroke width to `1.1` to match the original visual weight.
- Calibrated light/dark surface hierarchy: added a translucent `--side-mac` tint over macOS vibrancy (`#343437` / `#ecf2f6`) and a distinct `--toolbar` background (`#262626` / `#eef2f6`).
- Fixed flex shrinking and alignment of the app logo in the update dialog and non-macOS top bar.

## 0.2.0 - 2026-12-28

### 中文
- 桌面端 UI 框架从 Avalonia 迁移至 **AwAUI 0.3.27**，保留现有协议、解码器、配置格式与全部中英文文案，macOS x64 NativeAOT 安装包体积缩小近一半。
- 完整移植原版界面布局、动效、自定义标题栏（含 macOS 交通灯居中、Linux 窗口按钮位置自适应）、macOS 原生菜单栏、侧栏折叠/切换动画、336×206 设备卡片、窗口内设备编辑弹层及远程桌面悬浮工具栏。
- 修复深色主题勾选标记与下拉框（`ComboBox`）主题色、左侧搜索框与弹层输入框焦点样式、侧栏图标尺寸/颜色/悬停高亮、图标居中对齐。
- 远程文件抽屉改为原版圆角抽屉布局，关闭弹性回弹（`overscroll-behavior: none`）并为滚动条适配深浅主题配色。
- 设备缩略图改用区域平均抗锯齿缩放（最高 `720px` 宽）与 `ImageSource.FromBytes` 内容哈希缓存，避免断开刷新时空白或锯齿。
- macOS 原生光标适配（`MacCursor`）：补齐拖拽把手悬停张开手势与按下握紧拳头反馈，使用 `1×1` 透明 `NSCursor` 消除远程画面光标重影，并优化光标包更新避免切换闪烁。

### English
- Migrated the desktop UI framework from Avalonia to **AwAUI 0.3.27**, preserving existing protocol, decoders, config format, and bilingual localization while cutting macOS x64 NativeAOT package size nearly in half.
- Ported the original layout, animations, custom window chrome (macOS traffic-light centering and Linux button-side detection), native macOS menu bar, sidebar transitions, 336×206 device cards, in-window device editor sheet, and floating remote HUD.
- Polished dark-theme checkmark contrast, `ComboBox` accent/focus colors across portals, search/dialog input focus rings, sidebar icon sizing/colors/hover highlights, and toolbar icon alignment.
- Redesigned the remote files drawer to match the original styling, disabled overscroll bounce (`overscroll-behavior: none`), and themed scrollbars to follow light/dark mode.
- Upgraded device thumbnails to area-averaged downsampling (up to `720px` wide) with atomic writes and `ImageSource.FromBytes` content-hash caching.
- Added macOS native cursor integration (`MacCursor`): open-hand hover and closed-hand drag cursors on the toolbar grip, a `1×1` transparent `NSCursor` to eliminate double cursors over the remote canvas, and deduplicated cursor packet updates to reduce flicker.

## 0.1.12 - 2026-12-26

### 中文
- macOS 禁用 `System.Net.Security.UseNetworkFramework`，回退至稳定的 `SecureTransport`（TLS 1.2），彻底规避 .NET 11.0 `SafeDeleteNwContext` 原生崩溃（`dotnet/runtime#136439` / `#139655`，修复排期 .NET 12.0）。

### English
- Disabled `System.Net.Security.UseNetworkFramework` on macOS to use stable `SecureTransport` (TLS 1.2), avoiding the .NET 11.0 `SafeDeleteNwContext` native `SIGABRT` (`dotnet/runtime#136439` / `#139655`, fixed in .NET 12.0).

## 0.1.11 - 2026-12-26

### 中文
- 主窗口侧边栏选中高亮与右键菜单悬停高亮改为柔和淡蓝灰/灰色（`HoverBrush`），不再使用绿色主题色。
- 优化右键菜单自定义模板，收紧高亮区域左右外边距至 `1px`，并保持文字内边距舒适。

### English
- Changed sidebar active navigation and context menu hover highlights to neutral light blue-gray/gray (`HoverBrush`) instead of the green accent.
- Added a minimal custom `ContextMenu` template to tighten horizontal outer margin around hover highlights to `1px` while preserving comfortable text padding.

## 0.1.10 - 2026-12-26

### 中文
- 主题色统一调整为 `#508252`（配套调整深浅主题选中底色，主按钮文字与复选框对号固定白色保证对比度）。
- 修复设置窗口下拉框（`ComboBox`）在鼠标移入移出时闪烁的问题，改用极简自定义 `SettingCombo` 模板。
- 修复远程桌面顶部工具栏固定图钉图标偏左的问题，改用独立 `24 × 24` 模板与 `Canvas` + `Stretch="None"` 实现精确居中。
- 远程桌面工具栏拖拽把手悬停光标改为抓取手势（`DragMove`），并在 macOS 按下拖拽时切换为原生握紧拳头光标（`closedHandCursor`）。

### English
- Updated the accent theme color to `#508252` with matching light/dark selection tints and white foregrounds for primary buttons and checkmarks.
- Fixed Settings window `ComboBox` flicker on pointer enter/leave with a minimal custom `SettingCombo` control theme.
- Fixed horizontal centering of the remote desktop toolbar pin icon using a dedicated `24 × 24` template with `Canvas` and `Stretch="None"`.
- Changed the toolbar drag grip hover cursor to `DragMove` (open hand) and added native macOS `closedHandCursor` feedback while dragging.

## 0.1.9 - 2026-12-26

### 中文
- 恢复 macOS `System.Net.Security.UseNetworkFramework = true`，修复 `v0.1.8` 回退至 `SecureTransport` 后无法连接 TLS 1.3 服务端的问题。
- 移除收到服务端 `close` 消息时的并发未等待 `CloseAsync()` 调用，并在 macOS 断连销毁前增加 `50 ms` 排空缓冲，以缓解休眠唤醒/断连时的原生回调竞态崩溃。

### English
- Re-enabled `System.Net.Security.UseNetworkFramework = true` on macOS to restore TLS 1.3 connectivity regressed in `v0.1.8`.
- Removed the concurrent unawaited `CloseAsync()` call on server `close` messages and added a brief `50 ms` drain before socket disposal on macOS to mitigate the `SafeDeleteNwContext` teardown race.

## 0.1.8 - 2026-12-26

### 中文
- 修复 macOS 休眠唤醒或网络断开时因 .NET 11 `UseNetworkFramework` 回调竞态导致的闪退（`com.dotnet.networkframework.session` 空指针 `SIGABRT`），暂时回退至稳定的 `SecureTransport`。

### English
- Fixed a macOS crash on sleep wake or disconnect caused by a .NET 11 `UseNetworkFramework` native callback race (`SIGABRT` in `com.dotnet.networkframework.session`) by reverting to `SecureTransport`.

## 0.1.7 - 2026-12-26

### 中文
- 修复远程桌面顶部工具栏固定图钉按钮未居中对齐的问题，改为 `24 × 24` 正方形并统一按钮内容居中。

### English
- Fixed horizontal and vertical centering of the remote desktop top toolbar pin button by sizing it as a `24 × 24` square and centering `HudBtn` content.

## 0.1.6 - 2026-12-26

### 中文
- 将远程桌面顶部工具栏拖拽把手的悬停光标从十字箭头改为手型光标。

### English
- Changed the hover cursor on the remote desktop top toolbar drag grip from the four-way move arrow to a hand cursor.

## 0.1.5 - 2026-12-26

### 中文
- 远程桌面窗口顶部工具栏默认紧贴窗口上方边框，贴顶时采用下圆角样式。
- 工具栏支持拖拽移动与顶部自动吸附：左侧新增拖拽把手，拖离顶部时切换为四周圆角并保持显示，拖回顶部附近自动吸附并恢复自动隐藏。
- 工具栏改用固定深色半透明玻璃背景与高光描边，不再随浅色或深色主题变化，同时保持文件抽屉面板跟随系统主题。

### English
- Docked the remote desktop top toolbar flush against the top edge by default with bottom-rounded corners.
- Added dragging and top-edge snapping with a subtle drag grip handle: dragging away switches to floating rounded corners and keeps the toolbar visible, while dragging back near the top snaps and re-enables auto-hide.
- Updated the toolbar to a fixed dark frosted glass appearance independent of light or dark themes, keeping the files drawer theme-aware.

## 0.1.4 - 2026-12-26

### 中文
- 新增设置窗口，可选择中文、英文或跟随系统，切换浅色、深色或系统主题，并管理全屏、工具栏、新设备连接默认值和更新偏好。
- 窗口控制按钮在右侧时，主窗口采用渐变顶栏，提供居中搜索框和返回按钮。收起侧边栏后仍可通过图标导航和打开设置。
- 主窗口首次启动默认为 1165 × 815，以后每次启动居中显示，并恢复上次普通窗口的尺寸。
- 修复收起侧边栏时图标先向右跳动的问题，缩短切换动画，收起后图标居中显示。
- 改进 Linux 中文字体显示，优化窗口圆角、边框和阴影。
- 优化设置项对齐和配色，列表视图图标改为带三角标记的三行列表。

### English
- Added Settings for language, light, dark or system appearance, fullscreen, toolbar pinning, new device defaults and update preferences.
- When window controls are on the right, the main window has a gradient title bar with centered search and a back button. The collapsed sidebar keeps navigation and Settings accessible.
- The main window starts at 1165 × 815, opens centered and remembers its last non-maximized size.
- Fixed icons jumping to the right when collapsing the sidebar. The shorter animation leaves icons centered in the collapsed sidebar.
- Improved Chinese font selection, window corners, outlines and shadows on Linux.
- Refined settings alignment and colors and added a distinct three-row list view icon.

## 0.1.3 - 2026-12-26

### 中文
- 远程会话使用独立窗口，支持同时连接多个设备；关闭远程窗口或点击工具栏的「设备」可返回主窗口。
- 主窗口侧边栏的空白区域支持拖动窗口，1 像素垂直分割线可调整侧边栏宽度，收起后再次展开时恢复原宽度。
- 修复 Linux DEB/RPM 安装方式下的更新失败问题，提供打开版本下载页面的入口；AppImage 仍支持应用内自动更新。

### English
- Remote sessions open in independent windows, allowing multiple devices to stay connected. Closing a session or choosing Devices in the toolbar brings back the main window.
- Drag empty sidebar space to move the main window and resize the sidebar using its thin vertical divider. Collapsing and reopening the sidebar restores its width.
- Fixed the update flow for Linux DEB/RPM installations by opening the release download page. AppImage installations retain in-app updates.

## 0.1.2 - 2026-12-26

### 中文
- 新增完整文件传输功能（方案 A，对接 `tembo/voxl` 原生 `/files/*` 与 `/files/drop*` 接口）：
  - 支持直接将本地文件/文件夹拖拽到远程桌面窗口上传（Linux X11 下支持按鼠标坐标投递到目标应用）。
  - 支持在远程桌面中 `Cmd+V` / `Ctrl+V` 直接粘贴上传本地剪贴板中的文件。
  - 顶部悬浮工具栏新增「文件」抽屉面板：浏览远端目录、上传多文件/文件夹、下载文件或文件夹（自动打包 `.zip`），附带右下角传输进度提示。
- 修复 macOS 退出全屏后窗口标题栏无法拖拽的问题（延迟居中交通灯并补充单机 `BeginMoveDrag` 处理，不影响双击缩放）。
- 统一 macOS 绿色全屏按钮与悬浮工具栏全屏按钮的行为；窗口尺寸、DPI 缩放或全屏状态变化时及时同步远端分辨率（防抖缩短至 100 ms，并在动画结束后二次校准）。

### English
- Added full file transfer support (Option A, backed by `tembo/voxl`'s `/files/*` and `/files/drop*` APIs):
  - Drag and drop local files/folders directly onto the remote desktop (with pointer-coordinate X11 drop handoff on Linux).
  - Paste local clipboard files directly with `Cmd+V` / `Ctrl+V` to upload to the remote upload folder.
  - Added a floating "Files" drawer in the session HUD to browse remote directories, upload files/folders, and download files or folders (streamed as `.zip`), with bottom-right progress toast.
- Fixed window title bar dragging becoming unresponsive after exiting macOS native fullscreen (deferred traffic-light recentering and guarded single-click `BeginMoveDrag`).
- Unified macOS green-button fullscreen and HUD fullscreen behavior; remote resolution now resyncs promptly on resize, DPI scaling, and fullscreen transitions.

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
