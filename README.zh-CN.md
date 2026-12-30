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

## AwAUI 实验分支

本分支用 [AwAUI 0.3.27](https://github.com/AwAUI/AwAUI) 和 .NET 11 NativeAOT 重写桌面界面。顶部下载链接仍指向正式版。要试用本分支，请按下方「本地运行」从源码启动。两版使用相同的设备和设置目录，请先退出已运行的版本。

- 在设备卡片和列表间切换，搜索、收藏或编辑主机。断开会话时保存桌面缩略图。
- 远程窗口支持全屏、动态分辨率、多显示器、自动隐藏工具栏、键鼠转发、文本剪贴板和文件传输。
- 保留现有 WebSocket 协议和 H.264 多条带解码。macOS 使用 VideoToolbox，Windows 使用 Media Foundation，Linux 加载系统 FFmpeg。macOS 继续使用 SecureTransport，服务端需允许 TLS 1.2。
- 设置中可切换中英文和深浅主题。各平台使用 AwAUI 默认窗口边框，原版自定义标题栏、磨砂效果和 macOS 菜单尚未移植。

## 支持平台

本分支沿用 macOS、Windows 和 Linux 的构建配置。已在 macOS x64 上测试 NativeAOT 版和本地 H.264 会话，其他系统的运行表现和 Windows 7 兼容性仍待验证。

---

## 更新下载

应用直接从 GitHub 获取版本信息和 SHA-256 校验值。自动模式下，下载带校验值的更新包前，客户端向 `ipinfo.io/country` 查询当前网络出口的地区代码，不保存 IP 地址。使用 VPN 或代理时，结果可能取决于代理出口。

仅当地区为 `CN` 时，客户端才依次尝试 `githubproxy.cc`、`gh-proxy.com`、`ghfast.top` 和 GitHub。镜像超时、下载失败或校验不通过时自动切换。其他地区、地区查询失败或缺少校验值时直接从 GitHub 下载。

在设置或检查更新窗口点击「使用镜像…」，输入 HTTPS 前缀（例如 `https://gh-proxy.com/`）并保存。两个窗口共用此设置。自定义镜像会跳过地区查询，失败后直接尝试 GitHub。清空地址并保存即可恢复自动模式。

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
