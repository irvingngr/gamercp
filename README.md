<p align="center">
  <img src="Assets/logo.png" alt="Gamer CP Logo" width="160" height="160" />
</p>

<h1 align="center">Gamer CP — Gamer Control Panel</h1>

<p align="center">
  <strong>Lightweight, ultra-fast all-in-one Windows 10 &amp; Windows 11 control panel: real-time Hardware Monitor, customizable FPS Overlay, Grouped Process Blocker, Firewall Blocker, Startup Manager, Hosts Manager, and native zero-injection Windows Visual Mods.</strong>
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Platform-Windows%2010%20%7C%2011%20(x64)-0078D4?style=flat-square&logo=windows" alt="Windows 10/11" />
  <img src="https://img.shields.io/badge/.NET-8.0%20WPF%20ReadyToRun-0284C7?style=flat-square&logo=dotnet" alt=".NET 8.0" />
  <img src="https://img.shields.io/badge/Languages-English%20%26%20Spanish-22C55E?style=flat-square&logo=googletranslate" alt="Bilingual EN/ES" />
  <img src="https://img.shields.io/badge/Version-1.0.0-38BDF8?style=flat-square" alt="v1.0.0" />
  <img src="https://img.shields.io/badge/Anti--Cheat-Zero%20Injection-10B981?style=flat-square" alt="Zero Injection" />
  <img src="https://img.shields.io/badge/License-MIT-FBBF24?style=flat-square" alt="MIT License" />
</p>

<p align="center">
  <a href="https://irvingngr.github.io/gamercp/" target="_blank">
    <img src="https://img.shields.io/badge/🌐%20Official%20Website-irvingngr.github.io%2Fgamercp-0284C7?style=for-the-badge" alt="Official Website" />
  </a>
  &nbsp;
  <a href="https://ko-fi.com/irvingngr" target="_blank">
    <img src="https://img.shields.io/badge/☕%20Support%20me%20on%20Ko--fi-5864FF?style=for-the-badge&logo=ko-fi&logoColor=white" alt="Support me on Ko-fi" />
  </a>
</p>

---

## ✨ Key Features

### 1. 📊 Hardware Monitor & Customizable Floating FPS Overlay *(PulseMonitor Integration)*
- **Live Telemetry Dashboard**: Monitor **CPU** (overall load, per-core load, clock speed, temperature), **GPU** (NVIDIA / AMD / Intel load, temperature, core clock, VRAM), **RAM**, **Storage** (all drives, capacity, temperatures, live Read/Write MB/s), and **System Uptime** with smooth 60-second history charts.
- **Customizable Floating FPS & Hardware HUD**:
  - Real-time **FPS, Frame Time (ms), and 1% Low** via zero-injection **Windows ETW DXGI/DWM** tracing (anti-cheat safe!).
  - **User-adjustable Transparency Slider (`10% – 100%`)**, Horizontal / Vertical / Compact layouts, Glass / Transparent / Solid backgrounds, font size, toggleable metrics, **Click-Through Lock**, drag-to-move, and global hotkey **`Ctrl+Shift+M`**.
- **Hardware Alerts & CSV Export**: Configurable temperature/usage/low-disk alerts with optional alert sound, toggleable dashboard widgets, adjustable poll rate (`250ms – 5000ms`), and one-click **Export to CSV**.

### 2. 🛡 Blocked Tasks with Integrated App Grouping & Conditional Rules
- **Unified App Grouping**: Group one or multiple applications together and assign conditional rules directly inside **Blocked Tasks**—or configure rules on individual apps:
  - **Always Block**: Unconditional real-time interception.
  - **Block When Parent App Is Closed**: Keep Adobe / suite background brokers killed while Photoshop, Premiere, Illustrator, or Acrobat are closed.
  - **Block When Parent App Is Active (Gaming / Focus Mode)**: Automatically close heavy background software while a game is running.
- **Zero-Delay Process Reading**: Native Win32 `CreateToolhelp32Snapshot` + `QueryFullProcessImageNameW` enumeration with cached descriptions and instant predictive search.

### 3. 🔥 Firewall Blocker *(Windows Firewall Manager)*
- Browse any software or game folder and recursively scan all `.exe` executables.
- View live **Inbound & Outbound** Windows Firewall block status per executable, select individual apps or **Select All**, and **Block Selected** or **Remove Block** in one click—plus inspect all managed blocked executables anytime.

### 4. ✨ Native Windows Visual Mods *(Zero DLL Injection — Anti-Cheat & Defender Safe)*
Toggle 4 built-in Windows enhancements on or off directly from **Windows Mods** or the **System Tray**:
1. **Translucent Windows**: Native Windows 10/11 DWM `Acrylic`, `Mica`, `Tabbed`, or `Blur` translucency for desktop & Explorer windows (auto-skips fullscreen games and restores cleanly on disable).
2. **Taskbar Auto-Hide (Show on Hover — IrvingNgr Fork)**: Smoothly fades primary and multi-monitor taskbars down to your configured **Hidden Opacity** (default `15%`) when idle and fades back to `100%` on hover, with configurable **Hide Delay** and **Fade Duration**.
3. **Island Media Controls**: Native Windows SMTC *Dynamic Island* media pill anchored to the taskbar with album artwork, progress bar, hover/click expansion, and playback/seek controls for Spotify, Chrome/Edge, VLC, and more.
4. **Taskbar Dock Animation (Gamer Dock)**: Safe native macOS-style floating app dock with smooth **Cosine / Linear / Exponential** hover magnification, live running apps, and pinned shortcuts.

### 5. 🚀 Windows Startup Manager & 🌐 Admin Hosts Manager
- **Full Task Manager Startup Parity**: Manage 64-bit Registry (`HKCU`/`HKLM`), 32-bit WOW64 Registry, User & Common Startup folders, and UWP/MSIX packaged startup apps.
- **Hosts File Manager (Admin)**: Edit `C:\Windows\System32\drivers\etc\hosts` with safe IP presets (`0.0.0.0`, `127.0.0.1`, `::1`), one-click **Backup / Revert**, and automatic **DNS cache flush**.

### 6. 💠 Native Acrylic Glass UI, Silent Boot & Expanded System Tray
- Native Windows 10/11 DWM Acrylic Blur with 4 crystal themes (**Windows Blue**, **Purple Nebula**, **Midnight Dark**, **Arctic Cyan**) and live **Crystal Opacity Slider (`15% – 95%`)**.
- **Silent Windows Startup** minimized to System Tray via Task Scheduler XML, single-instance guard, bilingual **English / Spanish (`EN` / `ES`)**, and a rich **System Tray** menu to control Blocker, FPS Overlay, Click-Through Lock, and all 4 Windows Mods without opening the window.

---

## 📸 Screenshots

> _Screenshots coming soon — will be added once captured on Windows 10/11._

---

## 📦 Download & Build

### Download Portable Release
Download the latest single-file portable executable (`GamerCP.exe`) directly from the [**Releases**](https://github.com/irvingngr/gamercp/releases) page. No installation required.

### Build from Source (.NET 8 SDK)
```powershell
dotnet publish GamerCP.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:PublishReadyToRun=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=false -o publish
```

---

## ☕ Support the Project

If **Gamer CP** helps optimize your Windows gaming setup, consider supporting ongoing development:

<p align="left">
  <a href="https://ko-fi.com/irvingngr" target="_blank">
    <img src="https://img.shields.io/badge/☕%20Support%20me%20on%20Ko--fi-5864FF?style=for-the-badge&logo=ko-fi&logoColor=white" alt="Support me on Ko-fi" />
  </a>
</p>

---

## 👤 Credits & License

- **Created & Maintained by**: **Irving Ngr** ([GitHub](https://github.com/irvingngr) · [Ko-fi](https://ko-fi.com/irvingngr))
- **Version**: `v1.0.0`
- **Feature Inspiration & Open-Source Ecosystem**:
  - Hardware monitoring & overlay workflow inspired by **PulseMonitor** (`VaultSoft`)
  - Firewall executable scanning workflow inspired by **FirewallBlocker_Win** (`prince-jacob`)
  - Native Windows visual mods inspired by **Translucent Windows**, **Taskbar auto-hide (show on hover — IrvingNgr Fork)**, **Island Media Controls**, and **Taskbar Dock Animation**
- **License**: [MIT License](LICENSE)
