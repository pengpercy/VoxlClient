<div align="center">

<img src="src/VoxlClient/Assets/app_icon_macos.png" alt="VoxlClient Logo" width="128" height="128" />

# VoxlClient

**Fast, Native Cross-Platform Desktop Client for [tembo/voxl](https://github.com/tembo/voxl)**

Low-latency H.264 remote desktop streaming over WebSocket — without browser tabs, browser shortcut hijacking, or WebView overhead. Manage all your Linux VPS & macOS Voxl hosts in one clean, native desktop app.

<p>
  <a href="https://github.com/pengpercy/VoxlClient/releases/latest"><img src="https://img.shields.io/github/v/release/pengpercy/VoxlClient?style=flat-square&amp;color=21A366" alt="Latest Release" /></a>
  <img src="https://img.shields.io/badge/Decoder-VideoToolbox%20%7C%20Media%20Foundation%20%7C%20FFmpeg-334155?style=flat-square" alt="Decoders" />
  <img src="https://img.shields.io/badge/Platform-macOS%20%7C%20Windows%20%7C%20Linux-475569?style=flat-square" alt="Platforms" />
  <a href="https://github.com/pengpercy/VoxlClient/actions"><img src="https://img.shields.io/github/actions/workflow/status/pengpercy/VoxlClient/ci.yml?style=flat-square&amp;label=CI" alt="CI Status" /></a>
</p>

<p>
  <strong>English</strong> · <a href="README.zh-CN.md">简体中文</a>
</p>

<p>
  <a href="https://github.com/pengpercy/VoxlClient/releases/latest">Download</a> ·
  <a href="#key-features">Features</a> ·
  <a href="#supported-platforms">Platforms</a> ·
  <a href="#keyboard-shortcuts">Shortcuts</a> ·
  <a href="#local-development">Development</a>
</p>

</div>

---

## Overview

[tembo/voxl](https://github.com/tembo/voxl) delivers remarkably smooth, low-latency H.264 remote desktop streaming for Linux (X11), macOS, and Windows, but is designed around a browser client. **VoxlClient** brings that speed into a lightweight, NativeAOT-compiled native desktop client:

- **Zero browser interference**: Full keyboard & shortcut capture (`Cmd/Ctrl+W`, `Cmd/Ctrl+T`, `Esc`, `F11`, etc.) without fighting browser tabs.
- **Native hardware H.264 multi-stripe decoding**: Direct platform decoders with zero bundled browser engine bloat.
- **Local-first host manager**: Clean macOS/Windows App-inspired device cards with automatic live desktop thumbnails, favorites, search, and smooth animations.

---

## Key Features

### Native Multi-Stripe H.264 Decoding
- **macOS**: Direct Apple **VideoToolbox** hardware decoding (`32BGRA` direct output, zero CPU YUV conversion, TLS 1.3 via `Network.framework`).
- **Windows**: Native **Media Foundation** H.264 MFT (`IMFTransform`) low-latency decoding with automatic FFmpeg fallback.
- **Linux**: Dynamic system **`libavcodec`** loading (zero bundled codec bloat).

### Complete Remote Interaction
- **Zero-prefix connection**: Type `my-vps:6901` without `http://` or `ws://` — VoxlClient automatically probes `wss://` (TLS 1.3) and falls back to `ws://` seamlessly.
- **Natural remote cursor**: Bilinear-resampled remote RGBA cursor scaled proportionally to display DPI and viewport scale.
- **Full keyboard & IME support**: X11 Keysym mapping with automatic macOS `Command` ↔ Linux `Control` shortcut mapping, CJK IME text forwarding, and bidirectional clipboard sync (including auto-sync before paste).
- **Immersive full-screen sessions**: Launches full-screen by default with an auto-hiding glass top HUD pill (dwell at top edge to reveal, click the pin icon to lock visible), live FPS / bitrate / decode latency telemetry, multi-display switcher, and dynamic window resolution resizing.

### Native Cross-Platform Polish
- Bilingual **English / 简体中文** UI following OS language with instant one-click switching and native macOS menu bar localization.
- Native window chrome on all three platforms: macOS `NSVisualEffectMaterialSidebar` vibrancy + centered traffic lights, Windows 10/11 caption buttons + DWM resize frame, Linux X11 CSD with automatic left/right button layout detection.
- Single-instance app guard and NativeAOT Release builds.

---

## Supported Platforms

| Platform | Architectures | Packages |
| :--- | :--- | :--- |
| **macOS** (12.0+) | `osx-arm64`, `osx-x64` | `.dmg`, `.zip` |
| **Windows** (7 / 10 / 11) | `win-x64`, `win-arm64`, `win7-x64` | `.zip` |
| **Linux** (glibc 2.31+) | `linux-x64`, `linux-arm64` | `.AppImage`, `.deb`, `.rpm` |

---

## Keyboard Shortcuts

| Shortcut (macOS / Windows & Linux) | Action |
| :--- | :--- |
| `⌘N` | Add new Voxl device |
| `⌘R` | Refresh devices & thumbnails |
| `⌥⌘S` | Toggle sidebar |
| `⌘1` / `⌘2` | Switch Thumbnail / List view |
| `F11` / `⌃⌘F` | Toggle full-screen |
| `⇧⌘K` | Request H.264 keyframe (`kf`) |

---

## Local Development

Requires **.NET 11 SDK** (`11.0.100`, managed via `mise` / `global.json`).

```bash
dotnet test VoxlClient.sln
dotnet run --project src/VoxlClient/VoxlClient.csproj
```

---

## License

[MIT](LICENSE)
