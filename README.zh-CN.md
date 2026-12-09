<p align="center">
  <a href="README.md">English</a> · <a href="README.es.md">Español</a> · <strong>简体中文</strong> · <a href="README.ko.md">한국어</a> · <a href="README.ja.md">日本語</a>
</p>

<p align="center">
  <img src="Assets/logo.png" alt="Gamer CP 徽标" width="160" height="160" />
</p>

<h1 align="center">Gamer CP — 游戏玩家控制面板</h1>

<p align="center">
  <strong>轻量、极速的 Windows 10 &amp; Windows 11 一体化控制面板（整套运行仅占约 100 MB 内存与 ~0.1% CPU · 便携单文件约 250 MB）：实时硬件监控、可自定义 FPS 悬浮窗、通用媒体控制、进程拦截器、防火墙拦截器、开机启动项管理、Windows 服务优化器（Easy Service Optimizer 现代继任者）、Hosts 管理器、32 种语言与零注入原生视觉增强。</strong>
</p>

> *"最初只是为了替代我电脑上同时运行的多个游戏工具而制作的个人方案，如今已演变为一套全能实用工具套件。分享到 GitHub，希望能帮到更多玩家。"*
> *(“Originally created as a personal alternative to running multiple gaming tools on my PC, this project has evolved into an all-in-one utility suite. Shared on GitHub in hopes that others find it helpful.”)*

<p align="center">
  <img src="https://img.shields.io/badge/平台-Windows%2010%20%7C%2011%20(x64)-0078D4?style=flat-square&logo=windows" alt="Windows 10/11" />
  <img src="https://img.shields.io/badge/.NET-8.0%20WPF%20ReadyToRun-0284C7?style=flat-square&logo=dotnet" alt=".NET 8.0" />
  <img src="https://img.shields.io/badge/版本-1.1.24-38BDF8?style=flat-square&logo=github" alt="v1.1.24" />
  <img src="https://img.shields.io/badge/内存占用-~100%20MB%20全套运行-22C55E?style=flat-square" alt="~100 MB RAM" />
  <img src="https://img.shields.io/badge/程序体积-~250%20MB%20便携%20.exe-0EA5E9?style=flat-square" alt="~250 MB Portable .exe" />
  <img src="https://img.shields.io/badge/反作弊安全-零注入-10B981?style=flat-square" alt="Zero Injection" />
  <img src="https://img.shields.io/badge/开源协议-MIT-FBBF24?style=flat-square" alt="MIT License" />
</p>

<p align="center">
  <a href="https://irvingngr.github.io/gamercp/" target="_blank">
    <img src="https://img.shields.io/badge/🌐%20官方网站-irvingngr.github.io%2Fgamercp-0284C7?style=for-the-badge" alt="官方网站" />
  </a>
  &nbsp;
  <a href="https://ko-fi.com/irvingngr" target="_blank">
    <img src="https://img.shields.io/badge/☕%20在%20Ko--fi%20支持我-5864FF?style=for-the-badge&logo=ko-fi&logoColor=white" alt="在 Ko-fi 支持我" />
  </a>
</p>

---

## ✨ 核心功能

### 1. 📊 硬件监控、我的配置与可自定义 FPS 悬浮窗 *(PulseMonitor 集成)*
- **实时遥测仪表盘**：监控 **CPU**（总负载、单核负载、主频、温度）、**GPU**（NVIDIA / AMD / Intel 负载、温度、核心频率、精准 64 位 DXGI 显存）、**内存**、**存储**（容量、温度、实时读写 MB/s）与 **系统运行时间**，附带 60 秒平滑曲线。
- **我的配置清单与侧边栏卡片**：查看完整硬件规格（CPU、独显/核显、单条内存品牌/插槽/频率、主板/BIOS、NVMe/SSD/HDD 硬盘、系统与网络），支持一键 **复制配置**，并在左侧边栏常驻 **MY RIG** 卡片。
- **可自定义 FPS 与硬件悬浮窗**：
  - 通过零注入 **Windows ETW (DXGI / D3D9 / DxgKrnl)** 跟踪实时 **FPS、帧时间 (ms) 与 1% Low**（完全兼容反作弊系统）。
  - **4 种布局模式**：**水平**、**垂直**、**紧凑方框**与**紧凑条形**，支持透明度滑块 (`10% – 100%`)、毛玻璃/透明/纯色样式、**鼠标穿透锁定**及全局快捷键 **`Ctrl+Shift+M`**。
- **硬件警报与 CSV 导出**：可自定义温度/占用/低磁盘空间警报、刷新率 (`250ms – 5000ms`) 与一键 **导出 CSV**。

### 2. 🛡 进程拦截器（应用分组与条件规则）
- **统一应用分组**：将单个或多个后台程序分组，直接设置条件拦截规则：
  - **始终拦截**：全天候实时拦截。
  - **主程序关闭时拦截**：当 Photoshop、Premiere、Illustrator 或 Acrobat 未运行时自动关闭 Adobe 等后台服务进程。
  - **主程序运行时拦截（游戏/专注模式）**：游戏启动时自动关闭高占用后台软件。
- **零延迟进程读取**：基于原生 Win32 API 枚举进程并缓存描述，支持即时联想搜索。

### 3. 🌐 Hosts 管理器、🚀 启动项与计划任务管理 & 🎛 服务优化器
- **Windows 服务优化器 *(Easy Service Optimizer 继任者)* 与 32 种语言**：内置编译服务库（支持 Windows 10/11 至 `25H2`、全部 `111` 条 ESO `[Services_NT10.0]` 规则及 NVIDIA/AMD/Intel/Lenovo/ASUS/Dell/Razer 等第三方服务）、**5 套配置方案 (`Default / Safe / Tweaked / Extreme / Custom`)**、**自定义服务组**（双行卡片实时计数与一键启停）、**读取全部 Windows 服务**开关、**注册表 ACL 锁定保护**、ESO `.ini` 导入与 `.reg` 备份导出、CLI 命令行 (`/A`, `/R`, `/G=1..5`) 以及全套件 **32 种语言国旗切换器**。
- **Hosts 文件管理器（管理员）**：安全编辑 `C:\Windows\System32\drivers\etc\hosts`，内置常用 IP 预设、一键 **备份/还原** 与自动刷新 DNS 缓存。
- **Windows 启动项与计划任务**：原生管理 64/32 位注册表启动项、启动文件夹、UWP/MSIX 应用及 **任务计划程序**。

### 4. 🔥 防火墙拦截器
- 自动加载现行 Windows 防火墙 `.exe` 拦截规则（颜色区分：**入站+出站**、**仅出站**、**仅入站**、**已允许**），支持递归扫描软件或游戏目录中的所有 `.exe` 并一键屏蔽或放行。

### 5. ✨ 原生 Windows 视觉增强 *(零 DLL 注入 — 反作弊与 Defender 安全)*
1. **半透明窗口**：原生 DWM `Acrylic Blur (WCA + Tint)`、`Acrylic System`、`Mica`、`Tabbed` 或 `Translucent Glass`，支持排除列表与全屏游戏自动跳过。
2. **任务栏自动隐藏（悬停显示）**：空闲时平滑淡出主屏及多屏任务栏，鼠标悬停即刻恢复 100% 原生显示。
3. **通用媒体控制**：紧凑任务栏高度 (`44px`) 悬浮条，通过 Windows SMTC 兼容浏览器（YouTube、Spotify Web 等）与桌面播放器，支持动态专辑取色与鼠标穿透。
4. **Gamer Dock（类 macOS 任务栏 Dock）**：支持小/中/大尺寸、60fps 悬停缩放、自由拖拽锁定与固定快捷方式。
5. **Windows 图标浏览器**：图形化浏览 19 个 `%SystemRoot%\System32\*.dll` 系统图标库，支持预览缩放 (`32–128 px`) 与一键复制路径。

### 6. ⚙ 偏好设置、系统工具与超轻内存占用
- **超低资源占用**：同时运行 **全套 Gamer CP 功能**仅需约 **100 MB 内存** 与 **~0.1% CPU**（单文件便携版体积约 **250 MB**），轻松替代多款独立后台工具。
- **快捷系统工具 (Win+R)**、**5 款晶莹主题**、**一键 GitHub 自动更新** (`⬇ v1.x.x`) 以及支持 Xbox / DualSense / Logitech / 蓝牙外设电量显示的 **深色系统托盘**。

---

## 📸 界面截图

### 通用媒体控制（根据专辑封面动态取色）
<p align="center">
  <img src="docs/screenshots/11-taskbar-overlays-ruby.png" alt="通用媒体控制示例 1" width="100%" />
</p>
<p align="center">
  <img src="docs/screenshots/12-taskbar-overlays-olive.png" alt="通用媒体控制示例 2" width="100%" />
</p>

### Windows 服务优化器（5 套方案、自定义服务组与 ACL 锁定）
<p align="center">
  <img src="docs/screenshots/27.png" alt="Windows 服务优化器" width="85%" />
</p>
<p align="center">
  <img src="docs/screenshots/28.png" alt="配置自定义服务组弹窗" width="85%" />
</p>

### 主界面与图标浏览器
<p align="center">
  <img src="docs/screenshots/01-hardware-monitor-dashboard.png" alt="硬件监控仪表盘" width="100%" />
</p>

| Windows 图标浏览器 (`System32\*.dll`) | Windows 更改图标对话框 |
| :---: | :---: |
| <img src="docs/screenshots/26-win-icon-explorer.png" alt="Windows 图标浏览器" width="100%" /> | <img src="docs/screenshots/25-change-icon-win-dialog.png" alt="Windows 更改图标对话框" width="380" /> |

---

## 📦 下载与源码编译

### 下载便携版
前往 [**Releases**](https://github.com/irvingngr/gamercp/releases) 页面直接下载单文件便携版 (`GamerCP.exe`)，免安装即开即用。

### 从源码编译 (.NET 8 SDK)
```powershell
dotnet publish GamerCP.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:PublishReadyToRun=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=false -o publish
```

---

## 👤 作者与开源协议

- **开发与维护**：**Irving Ngr** 🇻🇪 ([GitHub](https://github.com/irvingngr) · [Ko-fi](https://ko-fi.com/irvingngr))
- **当前版本**：`v1.1.24`
- **开源协议**：[MIT License](LICENSE)
