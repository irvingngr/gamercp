<p align="center">
  <a href="README.md">English</a> · <a href="README.es.md">Español</a> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.ko.md">한국어</a> · <strong>日本語</strong>
</p>

<p align="center">
  <img src="Assets/logo.png" alt="Gamer CP ロゴ" width="160" height="160" />
</p>

<h1 align="center">Gamer CP — ゲーマーコントロールパネル</h1>

<p align="center">
  <strong>軽量・超高速な Windows 10 &amp; Windows 11 オールインワン・コントロールパネル（全機能同時稼働でもメモリ約 100 MB・CPU ~0.1% · ポータブル .exe 容量約 250 MB）：リアルタイム ハードウェアモニター、カスタム FPS オーバーレイ、ユニバーサル メディアコントロール、プロセス遮断、ファイアウォール遮断、スタートアップ管理、Windows サービス最適化（Easy Service Optimizer 後継）、Hosts 管理、32言語対応、ゼロインジェクションのネイティブ Windows ビジュアル Mod を1つに統合。</strong>
</p>

> *"もともとは自分の PC で複数のゲーミングツールを同時に起動する代わりに使う個人用ツールとして開発を始めましたが、現在ではオールインワンのユーティリティスイートへと進化しました。他のユーザーの役にも立つことを願って GitHub で公開しています。"*
> *(“Originally created as a personal alternative to running multiple gaming tools on my PC, this project has evolved into an all-in-one utility suite. Shared on GitHub in hopes that others find it helpful.”)*

<p align="center">
  <img src="https://img.shields.io/badge/対応OS-Windows%2010%20%7C%2011%20(x64)-0078D4?style=flat-square&logo=windows" alt="Windows 10/11" />
  <img src="https://img.shields.io/badge/.NET-8.0%20WPF%20ReadyToRun-0284C7?style=flat-square&logo=dotnet" alt=".NET 8.0" />
  <img src="https://img.shields.io/badge/バージョン-1.1.24-38BDF8?style=flat-square&logo=github" alt="v1.1.24" />
  <img src="https://img.shields.io/badge/メモリ使用量-~100%20MB%20全機能稼働時-22C55E?style=flat-square" alt="~100 MB RAM" />
  <img src="https://img.shields.io/badge/ファイルサイズ-~250%20MB%20ポータブル%20.exe-0EA5E9?style=flat-square" alt="~250 MB Portable .exe" />
  <img src="https://img.shields.io/badge/アンチチート-ゼロインジェクション-10B981?style=flat-square" alt="Zero Injection" />
  <img src="https://img.shields.io/badge/ライセンス-MIT-FBBF24?style=flat-square" alt="MIT License" />
</p>

<p align="center">
  <a href="https://irvingngr.github.io/gamercp/" target="_blank">
    <img src="https://img.shields.io/badge/🌐%20公式サイト-irvingngr.github.io%2Fgamercp-0284C7?style=for-the-badge" alt="公式サイト" />
  </a>
  &nbsp;
  <a href="https://ko-fi.com/irvingngr" target="_blank">
    <img src="https://img.shields.io/badge/☕%20Ko--fi%20で応援する-5864FF?style=for-the-badge&logo=ko-fi&logoColor=white" alt="Ko-fi で応援する" />
  </a>
</p>

---

## ✨ 主な機能

### 1. 📊 ハードウェアモニター、My Rig & カスタム フローティング FPS オーバーレイ
- **リアルタイム テレメトリ**: **CPU**（全体/コア別負荷、クロック、温度）、**GPU**（NVIDIA / AMD / Intel 負荷、温度、コアクロック、64-bit DXGI VRAM）、**RAM**、**ストレージ**（容量、温度、Read/Write MB/s）、**稼働時間**を60秒グラフ付きで監視。
- **My Rig ハードウェア一覧 & サイドバー常時表示**: 構成パーツの詳細表示とワンクリック **スペックコピー** に対応。
- **カスタム FPS & ハードウェア HUD**:
  - ゼロインジェクションの **Windows ETW (DXGI / D3D9 / DxgKrnl)** により **FPS・フレームタイム(ms)・1% Low** を安全に計測（アンチチート対応）。
  - **4種類のレイアウト**（横長・縦長・コンパクトボックス・コンパクトバー）、透明度スライダー (`10% – 100%`)、**クリックスルー固定**、ホットキー **`Ctrl+Shift+M`** に対応。

### 2. 🛡 アプリグループ化 & 条件付きタスクブロッカー
- **統合アプリグループ**: 1つまたは複数のアプリをグループ化し、**常時遮断**・**親アプリ終了時に遮断**・**親アプリ起動中のみ遮断（ゲーム/集中モード）** のルールを設定可能。

### 3. 🌐 Hosts 管理、🚀 スタートアップ(+ タスクスケジューラ) & 🎛 サービス最適化
- **Windows サービス最適化 *(Easy Service Optimizer 後継)* & 32言語対応**: Windows 10/11 (`25H2` まで)、ESO `[Services_NT10.0]` 全 `111` ルール、および OEM/サードパーティ製サービスを内蔵。**5つのプロファイル (`Default / Safe / Tweaked / Extreme / Custom`)**、**カスタムサービスグループ**（2段カード＋ワンクリック開始/停止）、**全サービス読み取り**、**レジストリ ACL ロック保護**、ESO `.ini` インポート / `.reg` バックアップ、CLI (`/A`, `/R`, `/G=1..5`)、**32言語フラッグ切り替え**に対応。
- **Hosts ファイル管理 (管理者)** & **スタートアップ / タスクスケジューラ管理**をネイティブ搭載。

### 4. 🔥 Windows ファイアウォール ブロッカー
- 有効な `.exe` ファイアウォール遮断ルールを色分けカードで一覧表示し、フォルダ内の `.exe` を再帰スキャンしてワンクリックで遮断・解除できます。

### 5. ✨ ネイティブ Windows ビジュアル Mod *(ゼロインジェクション — アンチチート & Defender 安全)*
1. **半透明ウィンドウ**: DWM `Acrylic Blur` / `Mica` / `Tabbed` / `Translucent Glass`（除外リスト & フルスクリーン自動スキップ付き）。
2. **タスクバー自動非表示（ホバー表示）**: マルチモニター対応で滑らかにフェード。
3. **ユニバーサル メディアコントロール**: ブラウザ（YouTube、Spotify Web など）やデスクトップアプリを SMTC 経由で操作し、アルバムアートに応じた動的カラーに対応。
4. **Gamer Dock (macOS 風ドック)**: 60fps ホバー拡大アニメーション・位置ロック対応。
5. **Windows アイコン エクスプローラー**: 19個の `%SystemRoot%\System32\*.dll` からアイコンをプレビューサイズ調整 (`32–128 px`) 付きで視覚的に探し、ワンクリックでパスをコピー。

### 6. ⚙ 超軽量フットプリント & システムツール
- **超軽量動作**: **Gamer CP の全機能を同時に稼働させても**メモリ使用量は **約 100 MB RAM**・**CPU ~0.1%**（単一ポータブル実行ファイルのサイズは **約 250 MB**）で動作します。

---

## 📸 スクリーンショット

### ユニバーサル メディアコントロール（アルバムアート連動カラー）
<p align="center">
  <img src="docs/screenshots/11-taskbar-overlays-ruby.png" alt="メディアコントロール 例1" width="100%" />
</p>
<p align="center">
  <img src="docs/screenshots/12-taskbar-overlays-olive.png" alt="メディアコントロール 例2" width="100%" />
</p>

### Windows サービス最適化（5プロファイル・カスタムグループ・ACL ロック）
<p align="center">
  <img src="docs/screenshots/27.png" alt="Windows サービス最適化" width="85%" />
</p>
<p align="center">
  <img src="docs/screenshots/28.png" alt="カスタムサービスグループ設定モーダル" width="85%" />
</p>

### メインダッシュボード & アイコン エクスプローラー
<p align="center">
  <img src="docs/screenshots/01-hardware-monitor-dashboard.png" alt="ハードウェアモニター ダッシュボード" width="100%" />
</p>

| Windows アイコン エクスプローラー (`System32\*.dll`) | Windows アイコン変更ダイアログ |
| :---: | :---: |
| <img src="docs/screenshots/26-win-icon-explorer.png" alt="Windows アイコン エクスプローラー" width="100%" /> | <img src="docs/screenshots/25-change-icon-win-dialog.png" alt="Windows アイコン変更ダイアログ" width="380" /> |

---

## 📦 ダウンロード & ビルド

### ポータブル版のダウンロード
[**Releases**](https://github.com/irvingngr/gamercp/releases) ページから単一実行ファイル (`GamerCP.exe`) を直接ダウンロードできます（インストール不要）。

### ソースからビルド (.NET 8 SDK)
```powershell
dotnet publish GamerCP.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:PublishReadyToRun=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=false -o publish
```

---

## 👤 クレジット & ライセンス

- **開発・保守**: **Irving Ngr** 🇻🇪 ([GitHub](https://github.com/irvingngr) · [Ko-fi](https://ko-fi.com/irvingngr))
- **バージョン**: `v1.1.24`
- **ライセンス**: [MIT License](LICENSE)
