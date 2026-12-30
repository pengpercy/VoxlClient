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

## AwAUI preview branch

This branch rebuilds the desktop interface with [AwAUI 0.3.27](https://github.com/AwAUI/AwAUI) and .NET 11 NativeAOT. The download links above point to the stable release. Follow Local Development below to run this branch. Close the stable app first because both versions share the same host profiles and settings.

- Search, favorite and edit devices in a grid or list. Closing a session saves a desktop thumbnail.
- Session windows support full screen, dynamic resolution, display selection, an auto-hiding toolbar, keyboard and mouse forwarding, text clipboard sync and file transfers.
- The WebSocket protocol and multi-stripe H.264 decoders remain in place. macOS uses VideoToolbox, Windows uses Media Foundation and Linux loads system FFmpeg. macOS continues to use SecureTransport and requires TLS 1.2 support on the server.
- Settings include English and Chinese, and light and dark themes. This branch uses AwAUI window decorations. Custom title bars, vibrancy and the localized macOS menu have yet to be ported.

## Supported Platforms

The branch retains the macOS, Windows and Linux build configurations. The NativeAOT app and local H.264 playback have been tested on macOS x64. Other platforms, including Windows 7 compatibility, still need runtime verification.

---

## Update downloads

VoxlClient fetches version information and SHA-256 digests directly from GitHub. In automatic mode, before downloading an update with a digest, it requests the network exit country from `ipinfo.io/country`. The client does not store your IP address. A VPN or proxy may change the reported country.

For `CN`, downloads try `githubproxy.cc`, then `gh-proxy.com`, then `ghfast.top`, then GitHub. A timeout, download error, or checksum mismatch triggers the next source. Other regions, failed country lookups, and downloads without a digest go directly to GitHub.

Choose **Use mirror…** in Settings or the update dialog and save an HTTPS prefix such as `https://gh-proxy.com/`. Both windows share this setting. A custom mirror skips the country lookup and falls back directly to GitHub. Clear the field and save to restore automatic selection.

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
