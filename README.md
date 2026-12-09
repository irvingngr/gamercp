<p align="center">
  <strong>English</strong> · <a href="README.es.md">Español</a> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.ko.md">한국어</a> · <a href="README.ja.md">日本語</a>
</p>

<p align="center">
  <img src="Assets/logo.png" alt="Gamer CP Logo" width="160" height="160" />
</p>

<h1 align="center">Gamer CP — Gamer Control Panel</h1>

<p align="center">
  <strong>Lightweight, ultra-fast all-in-one Windows 10 &amp; Windows 11 control panel (~100 MB RAM &amp; ~0.1% CPU for the entire suite · ~250 MB portable .exe): real-time Hardware Monitor, customizable FPS Overlay, Universal Media Controls, Blocked Tasks, Firewall Blocker, Startup Manager, Windows Services Optimizer (Easy Service Optimizer successor), Hosts Manager, 32 languages, and native zero-injection Windows Visual Mods.</strong>
</p>

> *"Originally created as a personal alternative to running multiple gaming tools on my PC, this project has evolved into an all-in-one utility suite. Shared on GitHub in hopes that others find it helpful."*

<p align="center">
  <img src="https://img.shields.io/badge/Platform-Windows%2010%20%7C%2011%20(x64)-0078D4?style=flat-square&logo=windows" alt="Windows 10/11" />
  <img src="https://img.shields.io/badge/.NET-8.0%20WPF%20ReadyToRun-0284C7?style=flat-square&logo=dotnet" alt=".NET 8.0" />
  <img src="https://img.shields.io/badge/Version-1.1.24-38BDF8?style=flat-square&logo=github" alt="v1.1.24" />
  <img src="https://img.shields.io/badge/RAM-~100%20MB%20Full%20Suite-22C55E?style=flat-square" alt="~100 MB RAM" />
  <img src="https://img.shields.io/badge/Size-~250%20MB%20Portable%20.exe-0EA5E9?style=flat-square" alt="~250 MB Portable .exe" />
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
- **Live Telemetry Dashboard**: Monitor **CPU** (overall load, per-core load, clock speed, temperature), **GPU** (NVIDIA / AMD / Intel load, temperature, core clock, accurate 64-bit DXGI VRAM), **RAM**, **Storage** (all drives, capacity, temperatures, live Read/Write MB/s), and **System Uptime** with smooth 60-second history charts.
- **My Rig Inventory & Always-Visible Sidebar Card**: Inspect your full PC hardware components (CPU, Active & Integrated GPUs with true 64-bit VRAM, individual RAM DIMMs with brand/slot/speed, Motherboard/BIOS, Storage NVMe/SSD/HDDs, OS & Network) with one-click **Copy Rig Specs**, plus a compact **MY RIG** card always visible in the left sidebar (CPU, dedicated GPU, RAM + DDR type, Storage capacity + SSD/HDD).
- **Customizable Floating FPS & Hardware HUD**:
  - Real-time **FPS, Frame Time (ms), and 1% Low** via zero-injection **Windows ETW (DXGI / D3D9 / DxgKrnl)** tracing (anti-cheat safe!) that stays cleanly above the Windows Taskbar.
  - **4 Flexible Layouts**: **Horizontal (Full)**, **Vertical**, **Compact Box**, and **Compact Bar** — plus **Opacity Slider (`10% – 100%`)**, Glass / Transparent / Solid styles, font size, toggleable metrics, **Click-Through Lock**, drag-to-move with saved position, and global hotkey **`Ctrl+Shift+M`**.
- **Hardware Alerts & CSV Export**: Configurable temperature/usage/low-disk alerts with optional alert sound, toggleable dashboard widgets, adjustable poll rate (`250ms – 5000ms`), and one-click **Export to CSV**.

### 2. 🛡 Blocked Tasks with Integrated App Grouping & Conditional Rules
- **Unified App Grouping**: Group one or multiple applications together and assign conditional rules directly inside **Blocked Tasks**—or configure rules on individual apps:
  - **Always Block**: Unconditional real-time interception.
  - **Block When Parent App Is Closed**: Keep Adobe / suite background brokers killed while Photoshop, Premiere, Illustrator, or Acrobat are closed.
  - **Block When Parent App Is Active (Gaming / Focus Mode)**: Automatically close heavy background software while a game is running.
- **Zero-Delay Process Reading**: Native Win32 `CreateToolhelp32Snapshot` + `QueryFullProcessImageNameW` enumeration with cached descriptions and instant predictive search.

### 3. 🌐 Admin Hosts Manager, 🚀 Windows Startup (+ Task Scheduler) & 🎛 Services Optimizer
- **Windows Services Optimizer *(Easy Service Optimizer Replacement)* & 32 Languages**: Built-in compiled catalog (Windows 10/11 up to `25H2`, all `111` ESO `[Services_NT10.0]` rules, and OEM/3rd-party services), **5 Profiles (`Default / Safe / Tweaked / Extreme / Custom`)**, **Custom Service Groups** (vertical 2-row cards with live active counters and 1-click Start/Stop), **Read All Windows Services** toggle, **Registry ACL lock protection**, ESO `.ini` import / `.reg` backup export, CLI automation (`/A`, `/R`, `/G=1..5`), and a **32-language vector-flag dropdown** across the entire suite.
- **Hosts File Manager (Admin)**: Edit `C:\Windows\System32\drivers\etc\hosts` with safe IP presets (`0.0.0.0`, `127.0.0.1`, `::1`), one-click **Backup / Revert**, and automatic **DNS cache flush**.
- **Windows Startup & Task Scheduler**: Manage 64-bit Registry (`HKCU`/`HKLM`), 32-bit WOW64 Registry, User & Common Startup folders, UWP/MSIX packaged startup apps, **and Task Scheduler tasks** (visually highlighted with an amber accent border) natively—complete with **Enabled / Disabled sorting**.

### 4. 🔥 Firewall Blocker *(Windows Firewall Manager)*
- Automatically loads active Windows Firewall `.exe` blocks on startup/open into clean **2-line color-coded cards** (Crimson Red = **In + Out**, Amber = **Outbound Only**, Violet = **Inbound Only**, Emerald = **Allowed**).
- Browse any software or game folder to recursively scan all `.exe` executables, select individual apps or **Select All**, pick a direction (**In + Out**, **Outbound Only**, or **Inbound Only**), and **Block Selected** or **Remove Block** in one click.

### 5. ✨ Native Windows Visual Mods *(Zero DLL Injection — Anti-Cheat & Defender Safe)*
Toggle 4 built-in Windows enhancements on or off directly from **Windows Mods** or the **System Tray**:
1. **Translucent Windows**: Native Windows 10/11 DWM `Acrylic Blur (WCA + Tint)`, `Acrylic System`, `Mica`, `Tabbed (Mica Alt)`, or flicker-free `Translucent Glass` across windows & titlebars (with a **Bypassed Apps** exclusion list and auto-skip for fullscreen games).
2. **Taskbar Auto-Hide (Show on Hover)**: Smoothly fades primary and multi-monitor taskbars down to your configured **Hidden Opacity** (default `30%`, `50 ms` delay, `200 ms` fade) when idle and cleanly restores 100% native appearance on hover or disable.
3. **Media Controls *(Universal — Browser & Desktop Players)***: Ultra-compact taskbar-height (`44px`) floating pill that works seamlessly with **any media player**—both web browsers (**YouTube, Spotify Web, SoundCloud, Twitch** on Chrome/Edge/Brave/Firefox) and installed desktop apps (**Spotify, Apple Music, VLC, Windows Media Player**) via native Windows SMTC. Replaces bloated standalone desktop media widgets with full-surface blurred album art, **optional Dynamic Album Color theming** (adapting automatically to the currently playing track's artwork), adaptive **Shuffle & Repeat (All / Same Track)** buttons when supported by the active player, an interactive drag-to-seek scrubber, dedicated drag grip, quick Settings gear, and **Click-Through Lock**.
4. **Taskbar Dock Animation (Gamer Dock)**: Safe native **LiquidGlass2-inspired** floating app dock with **Small / Medium / Large** size presets, smooth 60fps **Cosine / Linear / Exponential** hover magnification, free drag positioning with **Lock position**, live running apps (auto-filtering hidden shell windows), and pinned shortcuts.
5. **Windows Icons Explorer**: Built-in graphical browser (accessible from **Windows Mods**) for native Windows system icons across 19 `%SystemRoot%\System32\*.dll` libraries organized into **Main**, **Network, System & Administration**, and **Classic / Retro (Win95/98)** categories — complete with a live **preview size slider (`32–128 px`)**, Dark/Light tile contrast toggle, instant filter, and 1-click clipboard copy (`%SystemRoot%\System32\<dll>` or `,index`).

### 6. ⚙ Preferences, System Tools & Ultra-Lightweight Footprint
- **Lightweight All-in-One Footprint**: Running the **entire Gamer CP suite simultaneously** (Hardware Monitor, Live ETW FPS Overlay, Media Controls, Process Blocker, and Native Windows Mods) uses only **~100 MB RAM** and **~0.1% CPU** in a single **~250 MB** portable executable, replacing multiple heavy background utilities and desktop widgets with one clean control panel.
- **Quick System Tools (Win+R Replacements)**: One-click Basic (`winver`, `msinfo32`, `dxdiag`, `cleanmgr`, `appwiz.cpl`, `devmgmt.msc`, `diskmgmt.msc`, `msconfig`, `taskschd.msc`) and Advanced (`services.msc`, `ncpa.cpl`, `resmon`, `perfmon /rel`, `mdsched`, `mrt`) shortcuts with descriptions.
- **Native Acrylic Glass, 1-Click Auto-Updater & Dark System Tray**:
  - **5 Crystal Themes** (including live **Windows Accent** sync), live opacity slider, right-click header quick-navigation shortcuts, and **1-Click In-App GitHub Auto-Updater** (`⬇ v1.x.x` banner in header & About).
  - **Custom WPF Dark System Tray & Connected Device Batteries**: Bespoke dark rounded **Hover Telemetry Card** and **Right-Click Flyout Menu** with submenus (`Quick Jump`, `FPS Overlay`, `Windows Mods`) plus live battery bars & charging indicators for your **Laptop**, **Xbox XInput controllers/headsets**, **Sony DualSense / DualShock 4**, **Logitech / Astro HID++**, and **Bluetooth / HID peripherals**.

---

## 📸 Screenshots

### Universal Media Controls (Color Dynamically Adapted from Current Album Artwork)
<p align="center">
  <img src="docs/screenshots/11-taskbar-overlays-ruby.png" alt="Windows 11 Taskbar — Media Controls (Dynamic Album Color Example 1)" width="100%" />
</p>
<p align="center">
  <img src="docs/screenshots/12-taskbar-overlays-olive.png" alt="Windows 11 Taskbar — Media Controls (Dynamic Album Color Example 2)" width="100%" />
</p>

### Windows Services Optimizer (5 Profiles, Custom Service Groups & Registry ACL Lock)
<p align="center">
  <img src="docs/screenshots/27.png" alt="Windows Services Optimizer — 5 Profiles, Custom Groups and Registry ACL Lock" width="85%" />
</p>
<p align="center">
  <img src="docs/screenshots/28.png" alt="Configure Custom Service Group Modal" width="85%" />
</p>

### Floating FPS Overlay Layouts (Horizontal, Vertical, Compact Box & Compact Bar)
<p align="center">
  <img src="docs/screenshots/24-overlay-horizontal.png" alt="FPS Overlay Horizontal Mode" width="85%" />
</p>

| Vertical Mode | Compact Box | Compact Bar |
| :---: | :---: | :---: |
| <img src="docs/screenshots/13-overlay-vertical.png" alt="FPS Overlay Vertical Mode" /> | <img src="docs/screenshots/14-overlay-compact-box.png" alt="FPS Overlay Compact Box" /> | <img src="docs/screenshots/15-overlay-compact-bar.png" alt="FPS Overlay Compact Bar" /> |

### Custom WPF Dark System Tray (Live Hover Card, Connected Device Batteries & Context Menu)
| System Tray Hover Telemetry Card | System Tray Dark Flyout Menu |
| :---: | :---: |
| <img src="docs/screenshots/22-system-tray-hover-card.png" alt="System Tray Hover Card — Live Telemetry & Connected Device Batteries" width="420" /> | <img src="docs/screenshots/23-system-tray-context-menu.png" alt="System Tray Dark Flyout Menu — Quick Controls & Device Batteries" width="320" /> |

### Main Control Panel Views
<p align="center">
  <img src="docs/screenshots/01-hardware-monitor-dashboard.png" alt="Gamer CP — Hardware Monitor Dashboard" width="100%" />
</p>

| CPU Per-Core Live Load & Clocks | System Memory (RAM) |
| :---: | :---: |
| <img src="docs/screenshots/17-hardware-cpu-cores.png" alt="CPU Per-Core Live Load & Clocks" width="100%" /> | <img src="docs/screenshots/18-hardware-memory.png" alt="System Memory RAM Monitor" width="100%" /> |

| GPU Live Telemetry | Storage Drives & R/W Speeds |
| :---: | :---: |
| <img src="docs/screenshots/19-hardware-gpu.png" alt="GPU Live Telemetry" width="100%" /> | <img src="docs/screenshots/20-hardware-storage.png" alt="Storage Drives & R/W Speeds" width="100%" /> |

| My Rig Hardware Inventory | Floating FPS Overlay Customizer |
| :---: | :---: |
| <img src="docs/screenshots/10-my-rig-inventory.png" alt="My Rig Hardware Inventory" width="100%" /> | <img src="docs/screenshots/02-fps-overlay-customizer.png" alt="Floating FPS Overlay Customizer" width="100%" /> |

| Blocked Tasks & Grouped Conditional Rules | Zero-Delay Active Process Picker |
| :---: | :---: |
| <img src="docs/screenshots/03-blocked-tasks-groups.png" alt="Blocked Tasks & Grouped Rules" width="100%" /> | <img src="docs/screenshots/21-add-app-process-picker.png" alt="Zero-Delay Active Process Picker" width="100%" /> |

| Hosts File Manager (Admin) | Windows Startup & Scheduled Tasks |
| :---: | :---: |
| <img src="docs/screenshots/04-hosts-manager.png" alt="Hosts File Manager" width="100%" /> | <img src="docs/screenshots/05-windows-startup-tasks.png" alt="Windows Startup & Task Scheduler" width="100%" /> |

| Windows Firewall Blocker | Native Windows Mods (Zero-Injection) |
| :---: | :---: |
| <img src="docs/screenshots/06-firewall-blocker.png" alt="Windows Firewall Blocker" width="100%" /> | <img src="docs/screenshots/07-windows-mods.png" alt="Native Windows Mods" width="100%" /> |

| Windows Icons Explorer (`%SystemRoot%\System32\*.dll`) | Pasting Copied DLL Path into Windows Change Icon Dialog |
| :---: | :---: |
| <img src="docs/screenshots/26-win-icon-explorer.png" alt="Windows Icons Explorer" width="100%" /> | <img src="docs/screenshots/25-change-icon-win-dialog.png" alt="Windows Change Icon Dialog" width="380" /> |

| Preferences, Crystal Glass & 1-Click Updater | About, Keyboard Shortcuts & Auto-Updater |
| :---: | :---: |
| <img src="docs/screenshots/08-preferences-system-tools.png" alt="Preferences, Crystal Glass & 1-Click Updater" width="100%" /> | <img src="docs/screenshots/09-about-credits.png" alt="About, Keyboard Shortcuts & Auto-Updater" width="100%" /> |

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
- **Version**: `v1.1.24`
- **Feature Inspiration & Open-Source Ecosystem**:
  - Hardware monitoring & overlay workflow inspired by **PulseMonitor** (`VaultSoft`)
  - Firewall executable scanning workflow inspired by **FirewallBlocker_Win** (`prince-jacob`)
  - Native Windows visual mods inspired by **Windhawk**
  - Services optimization matrix inspired by **Easy Service Optimizer** (`Sordum`) & **Black Viper**
- **License**: [MIT License](LICENSE)
