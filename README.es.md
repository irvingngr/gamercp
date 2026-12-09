<p align="center">
  <a href="README.md">English</a> · <strong>Español</strong> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.ko.md">한국어</a> · <a href="README.ja.md">日本語</a>
</p>

<p align="center">
  <img src="Assets/logo.png" alt="Logo de Gamer CP" width="160" height="160" />
</p>

<h1 align="center">Gamer CP — Panel de Control Gamer</h1>

<p align="center">
  <strong>Panel de control ligero y ultrarrápido todo-en-uno para Windows 10 y Windows 11 (~100 MB de RAM y ~0.1% de CPU para toda la suite · ~250 MB .exe portátil): Monitor de Hardware en tiempo real, Overlay FPS personalizable, Controles Multimedia universales, Bloqueador de Tareas, Bloqueador de Firewall, Inicio de Windows, Optimizador de Servicios (sucesor de Easy Service Optimizer), Gestor de Hosts, 32 idiomas y Mods Visuales nativos sin inyección.</strong>
</p>

> *"Originalmente creado como una alternativa personal para no tener múltiples herramientas gaming abiertas en mi PC, este proyecto evolucionó en una suite de utilidades todo-en-uno. Compartido en GitHub con la esperanza de que a otros les resulte útil."*
> *(“Originally created as a personal alternative to running multiple gaming tools on my PC, this project has evolved into an all-in-one utility suite. Shared on GitHub in hopes that others find it helpful.”)*

<p align="center">
  <img src="https://img.shields.io/badge/Plataforma-Windows%2010%20%7C%2011%20(x64)-0078D4?style=flat-square&logo=windows" alt="Windows 10/11" />
  <img src="https://img.shields.io/badge/.NET-8.0%20WPF%20ReadyToRun-0284C7?style=flat-square&logo=dotnet" alt=".NET 8.0" />
  <img src="https://img.shields.io/badge/Versi%C3%B3n-1.1.24-38BDF8?style=flat-square&logo=github" alt="v1.1.24" />
  <img src="https://img.shields.io/badge/RAM-~100%20MB%20Suite%20Completa-22C55E?style=flat-square" alt="~100 MB RAM" />
  <img src="https://img.shields.io/badge/Peso-~250%20MB%20.exe%20Port%C3%A1til-0EA5E9?style=flat-square" alt="~250 MB Portable .exe" />
  <img src="https://img.shields.io/badge/Anti--Cheat-Cero%20Inyecci%C3%B3n-10B981?style=flat-square" alt="Zero Injection" />
  <img src="https://img.shields.io/badge/Licencia-MIT-FBBF24?style=flat-square" alt="MIT License" />
</p>

<p align="center">
  <a href="https://irvingngr.github.io/gamercp/" target="_blank">
    <img src="https://img.shields.io/badge/🌐%20Sitio%20Web%20Oficial-irvingngr.github.io%2Fgamercp-0284C7?style=for-the-badge" alt="Sitio Web Oficial" />
  </a>
  &nbsp;
  <a href="https://ko-fi.com/irvingngr" target="_blank">
    <img src="https://img.shields.io/badge/☕%20Ap%C3%B3yame%20en%20Ko--fi-5864FF?style=for-the-badge&logo=ko-fi&logoColor=white" alt="Apóyame en Ko-fi" />
  </a>
</p>

---

## ✨ Funciones Principales

### 1. 📊 Monitor de Hardware, Mi Equipo y Overlay FPS Flotante *(Integración PulseMonitor)*
- **Panel de Telemetría en Vivo**: Monitorea **CPU** (carga total, por núcleo, reloj, temperatura), **GPU** (NVIDIA / AMD / Intel: carga, temperatura, reloj, VRAM DXGI de 64 bits), **RAM**, **Almacenamiento** (unidades, capacidad, temperatura y lectura/escritura MB/s) y **Tiempo Activo** con gráficas de historial de 60 segundos.
- **Inventario "Mi Equipo" y Tarjeta en Barra Lateral**: Inspecciona cada componente (CPU, GPU dedicada/integrada, módulos DIMM de RAM con marca/ranura/velocidad, placa base/BIOS, discos NVMe/SSD/HDD, SO y red) con botón **Copiar Especificaciones** y tarjeta **MY RIG** siempre visible.
- **HUD Flotante de FPS y Hardware**:
  - **FPS, Frame Time (ms) y 1% Low** en tiempo real vía **Windows ETW (DXGI / D3D9 / DxgKrnl)** sin inyección de DLLs (seguro para anti-cheats).
  - **4 Diseños Flexibles**: **Horizontal**, **Vertical**, **Compact Box** y **Compact Bar**, con control de opacidad (`10% – 100%`), estilos Cristal/Transparente/Sólido, bloqueo Click-Through y atajo global **`Ctrl+Shift+M`**.
- **Alertas de Hardware y Exportación CSV**: Alertas configurables de temperatura, uso o espacio en disco, tasa de refresco ajustable (`250ms – 5000ms`) y **Exportar a CSV** en un clic.

### 2. 🛡 Tareas Bloqueadas con Agrupación y Reglas Condicionales
- **Agrupación Unificada de Apps**: Agrupa una o varias aplicaciones y asigna reglas condicionales desde **Tareas Bloqueadas**:
  - **Bloquear Siempre**: Interceptación en tiempo real sin excepciones.
  - **Bloquear cuando la App Principal esté Cerrada**: Mantiene cerrados procesos secundarios de Adobe u otras suites mientras Photoshop, Premiere, Illustrator o Acrobat no estén abiertos.
  - **Bloquear cuando la App Principal esté Activa (Modo Gaming)**: Cierra programas pesados en segundo plano automáticamente mientras juegas.
- **Lectura Instantánea de Procesos**: Enumeración nativa Win32 (`CreateToolhelp32Snapshot` + `QueryFullProcessImageNameW`) con descripciones en caché y búsqueda predictiva.

### 3. 🌐 Gestor de Hosts, 🚀 Inicio de Windows (+ Tareas Programadas) y 🎛 Services Optimizer
- **Windows Services Optimizer *(Sucesor de Easy Service Optimizer)* y 32 Idiomas**: Catálogo compilado integrado (Windows 10/11 hasta `25H2`, las `111` reglas ESO `[Services_NT10.0]` y servicios OEM/terceros), **5 Perfiles (`Default / Safe / Tweaked / Extreme / Custom`)**, **Grupos Personalizados** (tarjetas verticales de 2 filas con contador activo y Start/Stop en un clic), interruptor **Leer todos los servicios**, **protección ACL en el Registro**, importador `.ini` de ESO / exportador `.reg`, automatización CLI (`/A`, `/R`, `/G=1..5`) y selector con banderas en **32 idiomas**.
- **Gestor de Archivo Hosts (Admin)**: Edita `C:\Windows\System32\drivers\etc\hosts` con IPs predefinidas (`0.0.0.0`, `127.0.0.1`, `::1`), **Respaldo / Revertir** en un clic y limpieza automática de caché DNS.
- **Inicio de Windows y Programador de Tareas**: Administra claves de Registro 64/32 bits, carpetas de Inicio, apps UWP/MSIX **y tareas del Programador de Tareas** con ordenamiento por estado.

### 4. 🔥 Bloqueador de Firewall *(Gestor de Windows Firewall)*
- Carga automáticamente los bloqueos `.exe` activos en tarjetas codificadas por color (Rojo = **Entr. + Sal.**, Ámbar = **Solo Salida**, Violeta = **Solo Entrada**, Verde = **Permitido**).
- Escanea carpetas recursivamente para encontrar ejecutables `.exe` y bloquear o desbloquear en un clic.

### 5. ✨ Mods Visuales Nativos de Windows *(Cero Inyección — Seguro para Anti-Cheat y Defender)*
1. **Ventanas Translúcidas**: `Acrylic Blur (WCA + Tint)`, `Acrylic System`, `Mica`, `Tabbed (Mica Alt)` o `Translucent Glass` nativo con lista de exclusiones y pausa automática en pantalla completa.
2. **Ocultar Barra de Tareas Automáticamente**: Atenúa suavemente la barra en uno o múltiples monitores cuando está inactiva y la restaura al 100% al pasar el cursor.
3. **Controles Multimedia Universales**: Barra flotante compacta (`44px`) compatible con navegadores (YouTube, Spotify Web, SoundCloud, Twitch) y apps de escritorio vía SMTC con color dinámico del álbum y bloqueo Click-Through.
4. **Gamer Dock (Barra estilo macOS)**: Dock flotante con tamaños **Pequeño / Mediano / Grande**, animación a 60fps, posicionamiento libre con bloqueo y apps fijadas.
5. **Explorador de Iconos de Windows**: Navegador gráfico integrado para los iconos del sistema en 19 librerías `%SystemRoot%\System32\*.dll` organizadas en **Principales**, **Redes, sistema y administración** y **Clásicos / Retro**, con slider de tamaño (`32–128 px`) y copia al portapapeles en un clic.

### 6. ⚙ Preferencias, Herramientas del Sistema y Consumo Ligero
- **Consumo Ultraligero**: Ejecutar **toda la suite de Gamer CP al mismo tiempo** consume solo **~100 MB de RAM** y **~0.1% de CPU** en un único ejecutable portátil de **~250 MB**, reemplazando múltiples utilidades pesadas.
- **Herramientas Rápidas (Win+R)**, **5 Temas Crystal**, **Actualizador GitHub en 1 Clic** (`⬇ v1.x.x`) y **Bandeja del Sistema Oscura** con baterías de mandos/auriculares (Xbox, DualSense, DualShock 4, Logitech HID++, Bluetooth).

---

## 📸 Capturas de Pantalla

### Controles Multimedia Universales (Color Dinámico del Álbum)
<p align="center">
  <img src="docs/screenshots/11-taskbar-overlays-ruby.png" alt="Controles Multimedia — Ejemplo 1" width="100%" />
</p>
<p align="center">
  <img src="docs/screenshots/12-taskbar-overlays-olive.png" alt="Controles Multimedia — Ejemplo 2" width="100%" />
</p>

### Windows Services Optimizer (5 Perfiles, Grupos y Protección ACL)
<p align="center">
  <img src="docs/screenshots/27.png" alt="Windows Services Optimizer" width="85%" />
</p>
<p align="center">
  <img src="docs/screenshots/28.png" alt="Configurar Grupo de Servicios Personalizado" width="85%" />
</p>

### Vistas Principales y Explorador de Iconos
<p align="center">
  <img src="docs/screenshots/01-hardware-monitor-dashboard.png" alt="Panel de Monitor de Hardware" width="100%" />
</p>

| Explorador de Iconos de Windows (`System32\*.dll`) | Diálogo de Windows Cambiar Icono |
| :---: | :---: |
| <img src="docs/screenshots/26-win-icon-explorer.png" alt="Explorador de Iconos de Windows" width="100%" /> | <img src="docs/screenshots/25-change-icon-win-dialog.png" alt="Diálogo de Cambiar Icono" width="380" /> |

---

## 📦 Descarga y Compilación

### Descargar Versión Portátil
Descarga el ejecutable portátil único (`GamerCP.exe`) directamente desde [**Releases**](https://github.com/irvingngr/gamercp/releases). No requiere instalación.

### Compilar desde el Código Fuente (.NET 8 SDK)
```powershell
dotnet publish GamerCP.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:PublishReadyToRun=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=false -o publish
```

---

## 👤 Créditos y Licencia

- **Creado y Mantenido por**: **Irving Ngr** 🇻🇪 ([GitHub](https://github.com/irvingngr) · [Ko-fi](https://ko-fi.com/irvingngr))
- **Versión**: `v1.1.24`
- **Licencia**: [Licencia MIT](LICENSE)
