<p align="center">
  <a href="README.md">English</a> · <a href="README.es.md">Español</a> · <a href="README.zh-CN.md">简体中文</a> · <strong>한국어</strong> · <a href="README.ja.md">日本語</a>
</p>

<p align="center">
  <img src="Assets/logo.png" alt="Gamer CP 로고" width="160" height="160" />
</p>

<h1 align="center">Gamer CP — 게이머 제어판</h1>

<p align="center">
  <strong>가볍고 초고속인 Windows 10 및 Windows 11 올인원 제어판(전체 기능 실행 시 RAM 약 100 MB, CPU ~0.1% · 포터블 .exe 용량 약 250 MB): 실시간 하드웨어 모니터, 커스텀 FPS 오버레이, 통합 미디어 컨트롤, 작업 차단기, 방화벽 차단기, 시작 프로그램 관리자, Windows 서비스 최적화기(Easy Service Optimizer 후속), Hosts 관리자, 32개 언어 및 인젝션 없는 네이티브 Windows 비주얼 모드를 제공합니다.</strong>
</p>

> *"원래는 PC에서 여러 게이밍 유틸리티를 따로 실행하는 대신 사용할 개인용 대안으로 만들었으나, 이제는 올인원 유틸리티 스위트로 발전했습니다. 다른 분들에게도 도움이 되기를 바라며 GitHub에 공유합니다."*
> *(“Originally created as a personal alternative to running multiple gaming tools on my PC, this project has evolved into an all-in-one utility suite. Shared on GitHub in hopes that others find it helpful.”)*

<p align="center">
  <img src="https://img.shields.io/badge/플랫폼-Windows%2010%20%7C%2011%20(x64)-0078D4?style=flat-square&logo=windows" alt="Windows 10/11" />
  <img src="https://img.shields.io/badge/.NET-8.0%20WPF%20ReadyToRun-0284C7?style=flat-square&logo=dotnet" alt=".NET 8.0" />
  <img src="https://img.shields.io/badge/버전-1.1.24-38BDF8?style=flat-square&logo=github" alt="v1.1.24" />
  <img src="https://img.shields.io/badge/RAM-~100%20MB%20전체%20스위트-22C55E?style=flat-square" alt="~100 MB RAM" />
  <img src="https://img.shields.io/badge/용량-~250%20MB%20포터블%20.exe-0EA5E9?style=flat-square" alt="~250 MB Portable .exe" />
  <img src="https://img.shields.io/badge/안티치트-제로%20인젝션-10B981?style=flat-square" alt="Zero Injection" />
  <img src="https://img.shields.io/badge/라이선스-MIT-FBBF24?style=flat-square" alt="MIT License" />
</p>

<p align="center">
  <a href="https://irvingngr.github.io/gamercp/" target="_blank">
    <img src="https://img.shields.io/badge/🌐%20공식%20웹사이트-irvingngr.github.io%2Fgamercp-0284C7?style=for-the-badge" alt="공식 웹사이트" />
  </a>
  &nbsp;
  <a href="https://ko-fi.com/irvingngr" target="_blank">
    <img src="https://img.shields.io/badge/☕%20Ko--fi로%20후원하기-5864FF?style=for-the-badge&logo=ko-fi&logoColor=white" alt="Ko-fi로 후원하기" />
  </a>
</p>

---

## ✨ 주요 기능

### 1. 📊 하드웨어 모니터, 내 PC 사양(My Rig) & 커스텀 플로팅 FPS 오버레이
- **실시간 텔레메트리 대시보드**: **CPU**(전체/코어별 점유율, 클럭, 온도), **GPU**(NVIDIA/AMD/Intel 점유율, 온도, 코어 클럭, 64비트 DXGI VRAM), **RAM**, **저장장치**(용량, 온도, 읽기/쓰기 MB/s), **시스템 가동 시간**을 60초 히스토리 차트와 함께 모니터링합니다.
- **내 PC 사양 인벤토리 및 사이드바 카드**: CPU, 외장/내장 GPU, RAM DIMM(브랜드/슬롯/속도), 메인보드/BIOS, NVMe/SSD/HDD, OS 및 네트워크 정보를 확인하고 원클릭 **사양 복사**를 지원합니다.
- **커스텀 플로팅 FPS & 하드웨어 HUD**:
  - DLL 인젝션 없는 **Windows ETW (DXGI / D3D9 / DxgKrnl)** 추적으로 **FPS, 프레임 타임(ms), 1% Low**를 측정합니다(안티치트 안전).
  - **4가지 레이아웃**: **가로**, **세로**, **컴팩트 박스**, **컴팩트 바** — 투명도 슬라이더 (`10% – 100%`), **클릭 통과 잠금**, 전역 단축키 **`Ctrl+Shift+M`** 지원.
- **하드웨어 알림 & CSV 내보내기**: 온도/사용량/디스크 부족 알림, 폴링 주기 조절 (`250ms – 5000ms`) 및 원클릭 **CSV 내보내기**.

### 2. 🛡 앱 그룹화 및 조건부 작업 차단기
- **통합 앱 그룹화**: 여러 백그라운드 앱을 그룹으로 묶어 조건부 차단 규칙을 적용합니다:
  - **항상 차단**: 실시간 상시 차단.
  - **상위 앱이 닫혀 있을 때 차단**: Photoshop, Premiere 등이 닫혀 있을 때 Adobe 백그라운드 브로커를 자동 종료합니다.
  - **상위 앱이 실행 중일 때 차단 (게임/집중 모드)**: 게임 실행 중 무거운 백그라운드 앱을 자동 종료합니다.

### 3. 🌐 Hosts 관리자, 🚀 시작 프로그램(+ 작업 스케줄러) & 🎛 서비스 최적화기
- **Windows 서비스 최적화기 *(Easy Service Optimizer 후속)* & 32개 언어**: Windows 10/11(`25H2` 포함), `111`개 ESO `[Services_NT10.0]` 규칙 및 OEM/서드파티 서비스 내장 카탈로그, **5가지 프로필 (`Default / Safe / Tweaked / Extreme / Custom`)**, **커스텀 서비스 그룹**(2단 카드 및 원클릭 시작/중지), **모든 Windows 서비스 읽기**, **레지스트리 ACL 잠금 보호**, ESO `.ini` 가져오기 / `.reg` 백업 내보내기, CLI (`/A`, `/R`, `/G=1..5`) 및 **32개 언어 국기 드롭다운**을 제공합니다.
- **Hosts 파일 관리자(관리자)** & **Windows 시작 프로그램 / 작업 스케줄러** 통합 제어.

### 4. 🔥 Windows 방화벽 차단기
- 활성화된 `.exe` 방화벽 차단 규칙을 색상 카드(인+아웃, 아웃바운드, 인바운드, 허용)로 표시하고, 폴더를 재귀 스캔하여 일괄 차단 또는 해제를 지원합니다.

### 5. ✨ 네이티브 Windows 비주얼 모드 *(제로 인젝션 — 안티치트 & Defender 안전)*
1. **반투명 창 (Translucent Windows)**: 네이티브 DWM `Acrylic Blur`, `Acrylic System`, `Mica`, `Tabbed`, `Translucent Glass` (예외 앱 및 전체 화면 자동 일시 중지).
2. **작업 표시줄 자동 숨김 (마우스 오버 시 표시)**: 다중 모니터 환경 지원.
3. **통합 미디어 컨트롤**: 브라우저(YouTube, Spotify Web 등) 및 데스크톱 플레이어를 SMTC로 제어하며 앨범 아트 동적 색상 테마 지원.
4. **Gamer Dock (macOS 스타일 독)**: 크기 프리셋 및 60fps 확대 애니메이션.
5. **Windows 아이콘 탐색기**: 19개 `%SystemRoot%\System32\*.dll` 아이콘을 크기 슬라이더(`32–128 px`)로 탐색하고 원클릭으로 경로를 복사합니다.

### 6. ⚙ 초경량 리소스 사용량 및 시스템 도구
- **초경량 실행**: **모든 Gamer CP 기능을 동시에 켜도** 메모리 점유율은 **~100 MB RAM**, CPU는 **~0.1%**에 불과합니다(단일 포터블 실행 파일 크기 약 **250 MB**).

---

## 📸 스크린샷

### 통합 미디어 컨트롤 (앨범 아트 기반 동적 색상)
<p align="center">
  <img src="docs/screenshots/11-taskbar-overlays-ruby.png" alt="미디어 컨트롤 예시 1" width="100%" />
</p>
<p align="center">
  <img src="docs/screenshots/12-taskbar-overlays-olive.png" alt="미디어 컨트롤 예시 2" width="100%" />
</p>

### Windows 서비스 최적화기 (5가지 프로필, 커스텀 그룹 & ACL 잠금)
<p align="center">
  <img src="docs/screenshots/27.png" alt="Windows 서비스 최적화기" width="85%" />
</p>
<p align="center">
  <img src="docs/screenshots/28.png" alt="커스텀 서비스 그룹 설정" width="85%" />
</p>

### 메인 대시보드 및 아이콘 탐색기
<p align="center">
  <img src="docs/screenshots/01-hardware-monitor-dashboard.png" alt="하드웨어 모니터 대시보드" width="100%" />
</p>

| Windows 아이콘 탐색기 (`System32\*.dll`) | Windows 아이콘 변경 대화 상자 |
| :---: | :---: |
| <img src="docs/screenshots/26-win-icon-explorer.png" alt="Windows 아이콘 탐색기" width="100%" /> | <img src="docs/screenshots/25-change-icon-win-dialog.png" alt="Windows 아이콘 변경 대화 상자" width="380" /> |

---

## 📦 다운로드 및 빌드

### 포터블 버전 다운로드
[**Releases**](https://github.com/irvingngr/gamercp/releases) 페이지에서 단일 실행 파일(`GamerCP.exe`)을 바로 다운로드하세요. 설치가 필요 없습니다.

### 소스 코드에서 빌드 (.NET 8 SDK)
```powershell
dotnet publish GamerCP.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:PublishReadyToRun=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=false -o publish
```

---

## 👤 제작자 및 라이선스

- **제작 및 유지보수**: **Irving Ngr** 🇻🇪 ([GitHub](https://github.com/irvingngr) · [Ko-fi](https://ko-fi.com/irvingngr))
- **버전**: `v1.1.24`
- **라이선스**: [MIT License](LICENSE)
