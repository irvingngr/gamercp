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
  <img src="https://img.shields.io/badge/Version-1.1.5-38BDF8?style=flat-square" alt="v1.1.5" />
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

### 1. 📊 Hardware Monitor, My Rig & Customizable Floating FPS Overlay *(PulseMonitor Integration)*
- **Live Telemetry Dashboard**: Monitor **CPU** (overall load, per-core load, clock speed, temperature), **GPU** (NVIDIA / AMD / Intel load, temperature, core clock, VRAM), **RAM**, **Storage** (all drives, capacity, temperatures, live Read/Write MB/s), and **System Uptime** with smooth 60-second history charts.
- **My Rig Inventory**: Inspect your full PC hardware components (CPU, Active & Integrated GPUs, individual RAM DIMMs with brand/slot/speed, Motherboard/BIOS, Storage NVMe/SSD/HDDs, OS & Network) with one-click **Copy Rig Specs**.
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

### 3. 🌐 Admin Hosts Manager & 🚀 Windows Startup (+ Task Scheduler)
- **Hosts File Manager (Admin)**: Edit `C:\Windows\System32\drivers\etc\hosts` with safe IP presets (`0.0.0.0`, `127.0.0.1`, `::1`), one-click **Backup / Revert**, and automatic **DNS cache flush**.
- **Windows Startup & Task Scheduler**: Manage 64-bit Registry (`HKCU`/`HKLM`), 32-bit WOW64 Registry, User & Common Startup folders, UWP/MSIX packaged startup apps, **and Task Scheduler tasks** natively—complete with **Enabled / Disabled sorting**.

### 4. 🔥 Firewall Blocker *(Windows Firewall Manager)*
- Browse any software or game folder and recursively scan all `.exe` executables.
- View live **Inbound & Outbound** Windows Firewall block status per executable, select individual apps or **Select All**, and **Block Selected** or **Remove Block** in one click—plus inspect all managed blocked executables anytime.

### 5. ✨ Native Windows Visual Mods *(Zero DLL Injection — Anti-Cheat & Defender Safe)*
Toggle 4 built-in Windows enhancements on or off directly from **Windows Mods** or the **System Tray**:
1. **Translucent Windows**: Native Windows 10/11 DWM `Acrylic`, `Mica`, `Tabbed`, or flicker-free `Translucent Glass` across windows & titlebars (auto-skips fullscreen games and restores cleanly on disable).
2. **Taskbar Auto-Hide (Show on Hover — IrvingNgr Fork)**: Smoothly fades primary and multi-monitor taskbars down to your configured **Hidden Opacity** (default `30%`, `50 ms` delay, `200 ms` fade) when idle and fades back to `100%` on hover.
3. **Island Media Controls**: Constant-size compact SMTC *Dynamic Island* media pill with album artwork, progress bar, and playback/seek controls—freely draggable with saved screen position, **Lock Overlay (Click-Through)** support, and **Reset Position**.
4. **Taskbar Dock Animation (Gamer Dock)**: Safe native macOS-style floating app dock with smooth **Cosine / Linear / Exponential** hover magnification, live running apps, and pinned shortcuts.

### 6. ⚙ Preferences, System Tools & Acrylic Glass UI
- **Quick System Tools (Win+R Replacements)**: One-click Basic (`winver`, `msinfo32`, `dxdiag`, `cleanmgr`, `appwiz.cpl`, `devmgmt.msc`, `diskmgmt.msc`, `msconfig`, `taskschd.msc`) and Advanced (`services.msc`, `ncpa.cpl`, `resmon`, `perfmon /rel`, `mdsched`, `mrt`) shortcuts with descriptions.
- **Native Acrylic Glass & System Tray**: 4 crystal themes, live opacity slider, silent Windows startup, and an expanded **System Tray** menu.

---

## 📸 Screenshots

<p align="center">
  <img src="docs/screenshots/01-hardware-monitor-dashboard.png" alt="Gamer CP — Hardware Monitor Dashboard, Live FPS Overlay & Island Media Controls" width="100%" />
</p>

| Floating FPS Overlay Customizer | Blocked Tasks & Grouped Conditional Rules |
| :---: | :---: |
| <img src="docs/screenshots/02-fps-overlay-customizer.png" alt="Floating FPS Overlay Customizer" width="100%" /> | <img src="docs/screenshots/03-blocked-tasks-groups.png" alt="Blocked Tasks & Grouped Rules" width="100%" /> |

| Hosts File Manager (Admin) | Windows Startup & Scheduled Tasks |
| :---: | :---: |
| <img src="docs/screenshots/04-hosts-manager.png" alt="Hosts File Manager" width="100%" /> | <img src="docs/screenshots/05-windows-startup-tasks.png" alt="Windows Startup & Task Scheduler" width="100%" /> |

| Windows Firewall Blocker | Native Windows Mods (Zero-Injection) |
| :---: | :---: |
| <img src="docs/screenshots/06-firewall-blocker.png" alt="Windows Firewall Blocker" width="100%" /> | <img src="docs/screenshots/07-windows-mods.png" alt="Native Windows Mods" width="100%" /> |

| Preferences, Crystal Glass & System Tools | About & Credits |
| :---: | :---: |
| <img src="docs/screenshots/08-preferences-system-tools.png" alt="Preferences & System Tools" width="100%" /> | <img src="docs/screenshots/09-about-credits.png" alt="About & Credits" width="100%" /> |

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

- **Created & Maintained by**: **Irving Ngr** 🇻🇪 ([GitHub](https://github.com/irvingngr) · [Ko-fi](https://ko-fi.com/irvingngr))
- **Version**: `v1.1.5`
- **Feature Inspiration & Open-Source Ecosystem**:
  - Hardware monitoring & overlay workflow inspired by **PulseMonitor** (`VaultSoft`)
  - Firewall executable scanning workflow inspired by **FirewallBlocker_Win** (`prince-jacob`)
  - Native Windows visual mods inspired by **Translucent Windows**, **Taskbar auto-hide (show on hover — IrvingNgr Fork)**, **Island Media Controls**, and **Taskbar Dock Animation**
- **License**: [MIT License](LICENSE)
