using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace GamerCP.Services;

public class LocalizationService : INotifyPropertyChanged
{
    public static LocalizationService Instance { get; } = new();

    private string _currentLanguage = "en"; // Starts in English by default

    public string CurrentLanguage
    {
        get => _currentLanguage;
        set
        {
            string normalized = (value?.ToLowerInvariant() == "es") ? "es" : "en";
            if (_currentLanguage == normalized) return;
            _currentLanguage = normalized;
            OnPropertyChanged(string.Empty); // Refresh all bindings
            LanguageChanged?.Invoke(_currentLanguage);
        }
    }

    public bool IsSpanish => _currentLanguage == "es";
    public event Action<string>? LanguageChanged;

    public void ToggleLanguage() => CurrentLanguage = IsSpanish ? "en" : "es";

    // Header & Window
    public string AppTitle => "Gamer CP";
    public string AppSubtitle => IsSpanish ? "v1.1.22 Panel de Control Gamer" : "v1.1.22 Gamer Control Panel";
    public string HeaderUpdateTooltip => IsSpanish
        ? "Nueva versión disponible en GitHub — Clic para descargar y actualizar automáticamente"
        : "New version available on GitHub — Click to download and update automatically";
    public string ProtectionActive => IsSpanish ? "Bloqueo Activo" : "Blocker On";
    public string EnginePaused => IsSpanish ? "Bloqueo Pausado" : "Blocker Off";
    public string HeaderToggleTooltip => IsSpanish
        ? "Clic izquierdo: Activar/pausar bloqueo · Clic derecho: Ir a Tareas Bloqueadas"
        : "Left-click: Toggle process blocker · Right-click: Open Blocked Tasks";
    public string IslandHeaderTooltip => IsSpanish
        ? "Clic izquierdo: Activar/desactivar Media Controls · Clic derecho: Ir a ajustes de Media Controls"
        : "Left-click: Toggle Media Controls · Right-click: Open Media Controls settings";
    public string OverlayHeaderBtn => IsSpanish ? "📊 Overlay FPS" : "📊 FPS Overlay";
    public string OverlayHeaderTooltip => IsSpanish
        ? "Clic izquierdo: Mostrar/ocultar Overlay FPS (Ctrl+Shift+M) · Clic derecho: Ir a ajustes del Overlay"
        : "Left-click: Toggle FPS Overlay (Ctrl+Shift+M) · Right-click: Open FPS Overlay settings";
    public string FlagTooltip => IsSpanish ? "Idioma: Español (Clic para cambiar a Inglés)" : "Language: English (Click to switch to Spanish)";
    public string MinTooltip => IsSpanish ? "Minimizar" : "Minimize";
    public string MaxTooltip => IsSpanish ? "Maximizar / Restaurar" : "Maximize / Restore";
    public string CloseTooltip => IsSpanish ? "Cerrar a Bandeja" : "Close to Tray";

    // Sidebar Navigation
    public string NavMonitor => IsSpanish ? "Monitor de Hardware" : "Hardware Monitor";
    public string NavBlockedTasks => IsSpanish ? "Tareas y Grupos" : "Blocked Tasks";
    public string NavFirewall => IsSpanish ? "Firewall Blocker" : "Firewall Blocker";
    public string NavWindowsMods => IsSpanish ? "Mods de Windows" : "Windows Mods";
    public string NavStartup => IsSpanish ? "Inicio de Windows" : "Windows Startup";
    public string NavHosts => IsSpanish ? "Archivo Hosts" : "Hosts Manager";
    public string NavPreferences => IsSpanish ? "Preferencias" : "Preferences";
    public string NavAbout => IsSpanish ? "Acerca de" : "About";
    public string SidebarRigHeader => IsSpanish ? "MI EQUIPO (RIG)" : "MY RIG";
    public string SidebarRigTooltip => IsSpanish
        ? "Clic para abrir el inventario completo en Mi Equipo"
        : "Click to open full hardware inventory in My Rig";
    public string SessionSummaryHeader => IsSpanish ? "ESTADO EN VIVO" : "LIVE TELEMETRY";
    public string ActiveRulesLabel => IsSpanish ? "Grupos Activos" : "Active Groups";
    public string BlockedCountLabel => IsSpanish ? "Tareas Bloqueadas" : "Blocked Tasks";
    public string FirewallBlockedCountLabel => IsSpanish ? "Firewall Bloqueados" : "Firewall Blocked";
    public string SupportKofiBtn => IsSpanish ? "☕ Apóyame en Ko-fi" : "☕ Support me on Ko-fi";

    // Search Placeholders per Tab
    public string SearchPlaceholderBlocked => IsSpanish
        ? "Buscar tareas bloqueadas, grupos o aplicaciones padre..."
        : "Search blocked tasks, groups, or parent apps...";
    public string SearchPlaceholderFirewall => IsSpanish
        ? "Filtrar ejecutables escaneados (.exe) por nombre o ruta..."
        : "Filter scanned executables (.exe) by name or path...";
    public string SearchPlaceholderStartup => IsSpanish
        ? "Buscar apps de inicio, registro, Startup, UWP/MSIX o Programador de Tareas..."
        : "Search startup apps, registry, Startup folders, UWP/MSIX or Task Scheduler...";
    public string SearchPlaceholderHosts => IsSpanish
        ? "Buscar entradas, IPs o dominios en el archivo hosts..."
        : "Search hosts entries, IPs, domains or comments...";

    // Hardware Monitor (PulseMonitor Integration)
    public string MonitorViewTitle => IsSpanish ? "Monitor de Hardware y Rendimiento" : "Hardware & Performance Monitor";
    public string MonitorViewSubtitle => IsSpanish
        ? "Telemetría en vivo de CPU, GPU, RAM, Almacenamiento y FPS con visor flotante personalizable."
        : "Real-time CPU, GPU, RAM, Storage & FPS telemetry with customizable floating HUD overlay.";
    public string SubTabDashboard => IsSpanish ? "Dashboard" : "Dashboard";
    public string SubTabCpu => "CPU";
    public string SubTabMemory => IsSpanish ? "Memoria" : "Memory";
    public string SubTabGpu => "GPU";
    public string SubTabStorage => IsSpanish ? "Almacenamiento" : "Storage";
    public string SubTabMyRig => IsSpanish ? "Mi Equipo" : "My Rig";
    public string SubTabOverlay => IsSpanish ? "Visor Overlay FPS" : "FPS Overlay";
    public string CopyRigBtn => IsSpanish ? "📋 Copiar Especificaciones" : "📋 Copy Rig Specs";
    public string RefreshRigBtn => IsSpanish ? "🔄 Detectar Hardware" : "🔄 Refresh Specs";
    public string ToggleOverlayBtn => IsSpanish ? "Mostrar / Ocultar Overlay" : "Toggle Overlay";
    public string ExportCsvBtn => IsSpanish ? "📄 Exportar CSV" : "📄 Export CSV";
    public string UptimeLabel => IsSpanish ? "Tiempo activo" : "System Uptime";
    public string LiveChartsTitle => IsSpanish ? "HISTORIAL EN TIEMPO REAL (60s)" : "LIVE USAGE HISTORY (60s)";
    public string DrivesSectionTitle => IsSpanish ? "UNIDADES DE ALMACENAMIENTO" : "STORAGE DRIVES";
    public string PerCoreTitle => IsSpanish ? "USO POR NÚCLEO" : "PER-CORE LOAD";

    // Overlay Customizer
    public string OverlaySettingsTitle => IsSpanish ? "Configuración del Visor Flotante (FPS / CPU / GPU / RAM)" : "Floating Overlay Customizer (FPS / CPU / GPU / RAM)";
    public string OverlaySettingsSubtitle => IsSpanish
        ? "Overlay siempre visible sin inyección (seguro para anti-cheats). Arrástralo libremente o bloquéalo en click-through."
        : "Always-on-top zero-injection overlay (anti-cheat safe). Drag freely or lock with click-through.";
    public string OverlayEnableLabel => IsSpanish ? "Activar Visor Flotante (Atajo: Ctrl+Shift+M)" : "Enable Floating Overlay (Hotkey: Ctrl+Shift+M)";
    public string OverlayOpacityLabel => IsSpanish ? "Transparencia / Opacidad del Visor:" : "Overlay Opacity / Transparency:";
    public string OverlayClickThroughLabel => IsSpanish ? "Modo Click-Through (los clics atraviesan el overlay en juegos)" : "Click-Through Lock (mouse clicks pass through to games)";
    public string OverlayLayoutLabel => IsSpanish ? "Diseño del Overlay:" : "Overlay Layout:";
    public string OverlayBgLabel => IsSpanish ? "Estilo de Fondo:" : "Background Style:";
    public string OverlayFontSizeLabel => IsSpanish ? "Tamaño de Fuente:" : "Font Size:";
    public string OverlayResetPosBtn => IsSpanish ? "↺ Restablecer Posición" : "↺ Reset Position";
    public string OverlayMetricsHeader => IsSpanish ? "MÉTRICAS VISIBLES EN EL OVERLAY" : "VISIBLE OVERLAY METRICS";

    // View: Blocked Tasks & App Grouping (with integrated Conditional Rules)
    public string BlockedViewTitle => IsSpanish ? "Tareas Bloqueadas y Grupos con Reglas" : "Blocked Tasks & Grouped Rules";
    public string BlockedViewSubtitle => IsSpanish
        ? "Agrupa una o varias aplicaciones y configura reglas condicionales o bloqueo directo sin perfiles separados."
        : "Group one or multiple apps and assign direct or conditional parent-app rules in one unified view.";
    public string NewGroupBtn => IsSpanish ? "＋ Nuevo Grupo" : "＋ New Group";
    public string AddTaskBtn => IsSpanish ? "＋ Agregar App" : "＋ Add App";
    public string EditGroupRuleBtn => IsSpanish ? "⚙ Regla" : "⚙ Rule";
    public string QuickAddPlaceholder => IsSpanish
        ? "⚡ Búsqueda instantánea: escribe un proceso (ej. adobe, chrome, anydesk.exe) y presiona Enter..."
        : "⚡ Instant search: type a process name (e.g. adobe, chrome, anydesk.exe) and press Enter...";
    public string BlockNowBtn => IsSpanish ? "Bloquear" : "Block";
    public string ResetCountersBtn => IsSpanish ? "↺ Reiniciar Conteos" : "↺ Reset Counts";
    public string DeleteSelectedBtn => IsSpanish ? "🗑 Eliminar" : "🗑 Delete";
    public string UngroupedSectionTitle => IsSpanish ? "APLICACIONES INDIVIDUALES (SIN GRUPO)" : "INDIVIDUAL APPS (UNGROUPED)";
    public string GroupsSectionTitle => IsSpanish ? "GRUPOS DE APLICACIONES Y REGLAS CONDICIONALES" : "APP GROUPS & CONDITIONAL RULES";

    // Rule Mode Options
    public string RuleNameLabel => IsSpanish ? "Nombre del Grupo:" : "Group Name:";
    public string RuleDescLabel => IsSpanish ? "Descripción:" : "Description:";
    public string RuleModeLabel => IsSpanish ? "Regla de Bloqueo:" : "Blocking Rule:";
    public string ModeOptionAlways => IsSpanish
        ? "Bloquear siempre (Directo)"
        : "Always block (Direct)";
    public string ModeOptionInactive => IsSpanish
        ? "Bloquear cuando el programa padre NO esté abierto"
        : "Block when parent app is NOT running";
    public string ModeOptionActive => IsSpanish
        ? "Bloquear SOLO cuando el programa padre ESTÉ abierto (Modo Juego)"
        : "Block ONLY while parent app IS running (Gaming Mode)";
    public string AnchorsLabel => IsSpanish
        ? "Programa(s) Padre (separados por coma):"
        : "Parent / Anchor App(s) (comma-separated):";
    public string AnchorsHint => IsSpanish
        ? "Ej: Photoshop.exe, Illustrator.exe, valorant.exe"
        : "E.g.: Photoshop.exe, Illustrator.exe, valorant.exe";
    public string GroupAppsLabel => IsSpanish
        ? "Aplicaciones del Grupo (separadas por coma o añade con ＋):"
        : "Apps in Group (comma-separated or add via ＋):";
    public string SaveRuleBtn => IsSpanish ? "💾 Guardar Grupo" : "💾 Save Group";
    public string DeleteRuleBtn => IsSpanish ? "🗑 Eliminar Grupo" : "🗑 Delete Group";
    public string LastBlockedPrefix => IsSpanish ? "Último:" : "Last:";
    public string NeverBlocked => IsSpanish ? "Nunca" : "Never";

    // Firewall Blocker (prince-jacob integration)
    public string FirewallViewTitle => IsSpanish ? "Firewall Blocker (Windows Firewall)" : "Firewall Blocker (Windows Firewall)";
    public string FirewallViewSubtitle => IsSpanish
        ? "Escanea carpetas en busca de ejecutables (.exe) y bloquea o desbloquea su acceso entrante y saliente en el Firewall de Windows."
        : "Scan folders recursively for executables (.exe) and block or unblock Inbound & Outbound Windows Firewall rules.";
    public string FwBrowseFolderBtn => IsSpanish ? "📁 Carpeta..." : "📁 Browse Folder";
    public string FwScanFolderBtn => IsSpanish ? "🔍 Escanear" : "🔍 Scan Folder";
    public string FwAddSingleExeBtn => IsSpanish ? "＋ Archivo .exe" : "＋ Add .exe";
    public string FwLoadManagedBtn => IsSpanish ? "🛡 Ver Bloqueados" : "🛡 View Blocked";
    public string FwRefreshBlockedBtn => IsSpanish ? "🔄 Ver Bloqueados" : "🔄 Reload Blocked";
    public string FwSelectAllBtn => IsSpanish ? "☑ Todo" : "☑ Select All";
    public string FwClearListBtn => IsSpanish ? "✖ Limpiar" : "✖ Clear List";
    public string FwBlockSelectedBtn => IsSpanish ? "🚫 Bloquear Seleccionados" : "🚫 Block Selected";
    public string FwRemoveBlockBtn => IsSpanish ? "✅ Quitar Bloqueo" : "✅ Remove Block";
    public string FwDirectionBothLabel => IsSpanish ? "Entrada + Salida" : "In + Out (Both)";
    public string FwDirectionOutboundLabel => IsSpanish ? "Solo Salida" : "Outbound Only";
    public string FwDirectionInboundLabel => IsSpanish ? "Solo Entrada" : "Inbound Only";
    public string FwFolderPlaceholder => IsSpanish
        ? "Selecciona una carpeta de juegos o programas para escanear todos sus .exe..."
        : "Select a game or software folder to scan all .exe files...";

    // Windows Native Mods
    public string ModsViewTitle => IsSpanish ? "Mods Nativos de Windows (Sin Inyección)" : "Native Windows Mods (Zero-Injection)";
    public string ModsViewSubtitle => IsSpanish
        ? "Activa o desactiva mejoras visuales nativas de Windows 10/11 con un switch. 100% seguro para anti-cheats y Windows Defender."
        : "Toggle native Windows 10/11 visual mods with a single switch. 100% anti-cheat & Windows Defender safe.";
    public string ModTranslucentTitle => IsSpanish ? "Translucent Windows" : "Translucent Windows";
    public string ModTranslucentDesc => IsSpanish
        ? "Aplica efecto Acrylic Blur (WCA), Acrylic System, Mica, Tabbed o Translucent Glass mediante DWM nativo, restaurando todo al apagar."
        : "Applies native DWM Acrylic Blur (WCA), Acrylic System, Mica, Tabbed, or Translucent Glass, cleanly restoring all windows when disabled.";
    public string ModTranslucentHint => IsSpanish
        ? "Tip: Deja Window Opacity en 100% para conservar el blur DWM puro; bájalo para añadir transparencia uniforme. Blur Tint (recomendado 75%) ajusta la densidad de Acrylic Blur (WCA)."
        : "Tip: Keep Window Opacity at 100% for pure native DWM blur; lower it to blend uniform transparency. Blur Tint (recommended 75%) adjusts Acrylic Blur (WCA) tint density.";
    public string ModBlurTintLabel => IsSpanish
        ? "Blur Tint (WCA · recom. 75%)"
        : "Blur Tint (WCA · rec. 75%)";
    public string ModBypassLabel => IsSpanish
        ? "Programas omitidos (bypass):"
        : "Bypassed apps (excluded):";
    public string ModBypassAddBtn => IsSpanish
        ? "＋ Omitir App"
        : "＋ Bypass App";
    public string ModBypassModalTitle => IsSpanish
        ? "Omitir Programa de Translucent Windows"
        : "Bypass App from Translucent Windows";
    public string ModTaskbarHoverTitle => IsSpanish ? "Taskbar Auto-Hide (Show on Hover)" : "Taskbar Auto-Hide (Show on Hover)";
    public string ModTaskbarHoverDesc => IsSpanish
        ? "Atenúa suavemente la barra de tareas hasta la opacidad oculta (30% por defecto) y la muestra al 100% al pasar el cursor."
        : "Smoothly fades the Windows taskbar down to your hidden opacity (default 30%) when idle and reveals it at 100% on mouse hover.";
    public string ModIslandMediaTitle => IsSpanish ? "Media Controls" : "Media Controls";
    public string ModIslandMediaDesc => IsSpanish
        ? "Píldora flotante compacta con carátula, color dinámico del álbum, barra de progreso y controles SMTC (incluye Repetir/Aleatorio si el reproductor lo soporta)."
        : "Compact floating media pill with album art, dynamic album colors, progress scrubber, and SMTC playback controls (adaptive Repeat/Shuffle when supported).";
    public string ModDockTitle => IsSpanish ? "Taskbar Dock Animation (Gamer Dock)" : "Taskbar Dock Animation (Gamer Dock)";
    public string ModDockDesc => IsSpanish
        ? "Dock flotante estilo macOS con animación suave al pasar el mouse (Cosine / Linear / Exponential), aplicaciones activas y accesos rápidos."
        : "Floating macOS-style app dock with smooth hover magnification (Cosine / Linear / Exponential), running apps & quick launch shortcuts.";
    public string ModIconsExplorerBtn => IsSpanish ? "🖼 Explorador de Iconos" : "🖼 Windows Icons";
    public string ModIconsExplorerTooltip => IsSpanish
        ? "Consulta gráficamente los iconos nativos de las DLL de %SystemRoot%\\System32 y copia su ruta al portapapeles"
        : "Visually browse native Windows icons in %SystemRoot%\\System32 DLLs and copy their path to clipboard";
    public string IconsExplorerTitle => IsSpanish ? "Explorador de Iconos de Windows" : "Windows Icons Explorer";
    public string IconsExplorerSubtitle => IsSpanish
        ? "Biblioteca visual de iconos en %SystemRoot%\\System32\\*.dll · Clic para copiar la ruta"
        : "Visual icon browser for %SystemRoot%\\System32\\*.dll · Click any icon to copy its path";
    public string IconsExplorerSizeLabel => IsSpanish ? "Tamaño:" : "Size:";
    public string IconsExplorerSearchPlaceholder => IsSpanish ? "Filtrar DLL o descripción..." : "Filter DLL or description...";
    public string IconsExplorerLightBgBtn => IsSpanish ? "☀ Fondo Claro" : "☀ Light Tiles";
    public string IconsExplorerDarkBgBtn => IsSpanish ? "🌙 Fondo Oscuro" : "🌙 Dark Tiles";
    public string IconsExplorerCopyPathBtn => IsSpanish ? "📋 Copiar ruta" : "📋 Copy path";
    public string IconsExplorerCopyWithIndexBtn => IsSpanish ? "Copiar con índice" : "Copy with index";
    public string IconsExplorerFooterHint => IsSpanish
        ? "Clic izquierdo en cualquier icono: copia la ruta de su DLL (%SystemRoot%\\System32\\...) lista para pegar en Cambiar icono. Clic derecho: copia ruta + índice."
        : "Left-click any icon: copies its DLL path (%SystemRoot%\\System32\\...) ready to paste in Change Icon. Right-click: copies path + index.";
    public string IconsExplorerViewAllCatTooltip => IsSpanish
        ? "Clic para ver todos los DLL de esta categoría"
        : "Click to view all DLLs in this category";
    public string IconsExplorerLoadingText => IsSpanish ? "Extrayendo iconos..." : "Extracting icons...";
    public string IconsExplorerEmptyDllText => IsSpanish
        ? "No se encontraron iconos en este archivo DLL en esta instalación de Windows."
        : "No icons were found in this DLL on this Windows installation.";

    // Startup Manager
    public string StartupViewTitle => IsSpanish ? "Gestor de Inicio Automático y Tareas Programadas" : "Windows Startup & Scheduled Tasks Manager";
    public string StartupViewSubtitle => IsSpanish
        ? "Habilita, deshabilita u ordena apps de inicio (Registro 64/32-bit, Carpetas Startup, UWP/MSIX y Programador de Tareas)."
        : "Enable, disable, or sort startup items across 64/32-bit Registry, Startup folders, UWP/MSIX apps & Task Scheduler.";
    public string RefreshBtn => IsSpanish ? "🔄 Actualizar" : "🔄 Refresh";
    public string AddStartupBtn => IsSpanish ? "＋ Agregar al Inicio" : "＋ Add to Startup";
    public string StartupSortLabel => IsSpanish ? "Ordenar:" : "Sort:";

    // Hosts Manager
    public string HostsViewTitle => IsSpanish ? "Gestor del Archivo Hosts (Admin)" : "Hosts File Manager (Admin)";
    public string HostsViewSubtitle => IsSpanish
        ? "Administra C:\\Windows\\System32\\drivers\\etc\\hosts con respaldo, restauración rápida y limpieza DNS."
        : "Manage C:\\Windows\\System32\\drivers\\etc\\hosts with instant backup, rollback, and DNS cache flush.";
    public string HostsBackupBtn => IsSpanish ? "📦 Respaldar" : "📦 Backup";
    public string HostsRevertBtn => IsSpanish ? "↩ Revertir" : "↩ Revert";
    public string HostsSaveBtn => IsSpanish ? "💾 Guardar Hosts" : "💾 Save Hosts";
    public string HostsIpLabel => IsSpanish ? "IP Sugerida:" : "Suggested IP:";
    public string HostsDomainLabel => IsSpanish ? "Dominio:" : "Domain:";
    public string HostsCommentLabel => IsSpanish ? "Nota (opcional):" : "Comment (optional):";
    public string HostsAddBtn => IsSpanish ? "＋ Agregar" : "＋ Add";
    public string HostsColIp => IsSpanish ? "Dirección IP" : "IP Address";
    public string HostsColDomain => IsSpanish ? "Dominio / Host" : "Domain / Hostname";
    public string HostsColComment => IsSpanish ? "Comentario" : "Comment";

    // Preferences & System Tools
    public string PrefsTitle => IsSpanish ? "Preferencias y Herramientas del Sistema" : "Preferences & System Tools";
    public string PrefsSubtitle => IsSpanish
        ? "Arranque silencioso, Cristal Acrílico, alertas de hardware, motor de procesos y accesos rápidos de Windows (Win+R)."
        : "Silent startup, Acrylic Crystal appearance, hardware alerts, process engine settings & quick Windows tools (Win+R replacements).";
    public string GeneralSection => IsSpanish ? "ARRANQUE Y COMPORTAMIENTO GENERAL" : "GENERAL & SILENT STARTUP";
    public string PrefLaunchStartup => IsSpanish ? "Ejecutar Gamer CP al iniciar Windows" : "Run Gamer CP on Windows startup";
    public string PrefStartMinimized => IsSpanish ? "Iniciar de manera silenciosa en la bandeja del sistema (System Tray)" : "Start silently minimized to System Tray at Windows boot";
    public string PrefShowForeground => IsSpanish ? "Mostrar en primer plano al abrir manualmente" : "Show window in foreground when launched manually";
    public string PrefMinimizeTray => IsSpanish ? "Minimizar al System Tray al cerrar la ventana" : "Minimize to System Tray when closing window";
    public string EngineSection => IsSpanish ? "MOTOR DE BLOQUEO DE PROCESOS" : "PROCESS BLOCKER ENGINE";
    public string PrefStartMonitoring => IsSpanish ? "Iniciar automáticamente con el bloqueador activado" : "Auto-enable process blocker on startup";
    public string PrefShowNotification => IsSpanish ? "Mostrar notificación en bandeja al bloquear un proceso" : "Show tray notification when a process is blocked";
    public string PrefMonitorMode => IsSpanish ? "Modo Solo Monitor (contar y registrar sin cerrar procesos)" : "Monitor mode only (count & log without terminating)";
    public string PrefRealtime => IsSpanish ? "Detección instantánea de bajo consumo (WMI + Win32 Snapshot)" : "Low-CPU instant detection (WMI + Fast Win32 Snapshot)";
    public string LogSection => IsSpanish ? "REGISTRO EN ARCHIVO (LOG)" : "FILE LOGGING";
    public string PrefEnableLog => IsSpanish ? "Guardar historial de actividad en archivo (gamercp.log)" : "Enable activity logging on file (gamercp.log)";
    public string OpenLogBtn => IsSpanish ? "Abrir Log" : "Open Log";
    public string SavePrefsBtn => IsSpanish ? "💾 Guardar Preferencias" : "💾 Save Preferences";
    public string SystemToolsSection => IsSpanish ? "HERRAMIENTAS DEL SISTEMA (ACCESOS DIRECTOS WIN+R)" : "SYSTEM TOOLS (QUICK LAUNCH WITHOUT WIN+R)";
    public string BasicToolsLabel => IsSpanish ? "Básico" : "Basic";
    public string AdvancedToolsLabel => IsSpanish ? "Avanzado" : "Advanced";

    // PulseMonitor Settings inside Preferences
    public string MonitorPrefsSection => IsSpanish ? "MONITOR DE HARDWARE Y ALERTAS (PULSE MONITOR)" : "HARDWARE MONITOR & ALERTS (PULSE MONITOR)";
    public string PollRateLabel => IsSpanish ? "Intervalo de refresco (ms):" : "Poll Refresh Rate (ms):";
    public string TempAlertLabel => IsSpanish ? "Alerta Temperatura CPU/GPU (°C):" : "CPU/GPU Temp Alert (°C):";
    public string CpuAlertLabel => IsSpanish ? "Alerta Uso CPU (%):" : "CPU Usage Alert (%):";
    public string GpuAlertLabel => IsSpanish ? "Alerta Uso GPU (%):" : "GPU Usage Alert (%):";
    public string RamAlertLabel => IsSpanish ? "Alerta Uso RAM (%):" : "RAM Usage Alert (%):";
    public string DiskAlertLabel => IsSpanish ? "Alerta Espacio Libre Disco (%):" : "Low Disk Space Alert (%):";
    public string AlertSoundLabel => IsSpanish ? "Sonido de Alerta:" : "Alert Sound:";
    public string DashWidgetsSection => IsSpanish ? "WIDGETS VISIBLES EN DASHBOARD" : "DASHBOARD WIDGETS";

    // Crystal Appearance Card inside Preferences
    public string CrystalTitle => IsSpanish ? "✨ Apariencia Cristal Acrílico" : "✨ Acrylic Crystal Appearance";
    public string CrystalOpacityLabel => IsSpanish ? "Opacidad del Cristal:" : "Crystal Opacity:";
    public string ThemeWindowsBlue => IsSpanish ? "💠 Azul Windows" : "💠 Windows Blue";
    public string ThemePurpleNebula => IsSpanish ? "🔮 Nebulosa Púrpura" : "🔮 Purple Nebula";
    public string ThemeMidnightDark => IsSpanish ? "🌑 Cristal Oscuro" : "🌑 Midnight Dark";
    public string ThemeArcticCyan => IsSpanish ? "❄️ Cian Ártico" : "❄️ Arctic Cyan";
    public string ThemeWindowsAccent => IsSpanish ? "🎨 Acento de Windows" : "🎨 Windows Accent";
    public string ActivityFeedTitle => IsSpanish ? "Actividad Reciente en Tiempo Real" : "Real-Time Activity Log";

    // Modals
    public string ModalTitle => IsSpanish ? "Agregar Aplicación a Tareas Bloqueadas" : "Add Application to Blocked Tasks";
    public string ModalSearchLabel => IsSpanish
        ? "Nombre del .exe o filtro instantáneo sobre procesos en ejecución:"
        : "Executable name or instant filter across running processes:";
    public string BrowseFileBtn => IsSpanish ? "📁 Desde Archivo (.exe)..." : "📁 Browse (.exe)...";
    public string RefreshActiveBtn => IsSpanish ? "🔄 Refrescar" : "🔄 Refresh";
    public string ColMemory => IsSpanish ? "Memoria" : "Memory";
    public string CancelBtn => IsSpanish ? "Cancelar" : "Cancel";
    public string ConfirmAddBtn => IsSpanish ? "＋ Agregar" : "＋ Add";

    // About
    public string AboutHeaderTitle => "Gamer CP v1.1.22 — Gamer Control Panel";
    public string AboutBadgeText => IsSpanish
        ? "Suite Todo-en-Uno para Windows 10 y Windows 11 (x64)"
        : "All-in-One Suite for Windows 10 & Windows 11 (x64)";
    public string AboutDescription => IsSpanish
        ? "Gamer CP (Gamer Control Panel) reúne en una sola aplicación ligera y fluida: monitoreo de hardware e inventario del equipo en vivo con visor flotante de FPS personalizable, bloqueo inteligente de procesos por grupos y reglas condicionales, Firewall Blocker, gestor de inicio y tareas programadas, editor de Hosts y mods visuales nativos para Windows."
        : "Gamer CP (Gamer Control Panel) brings together a lightweight, fluid Windows 10/11 suite: real-time hardware monitoring & rig specs with a customizable floating FPS overlay, grouped & conditional process blocking, Windows Firewall Blocker, full Startup & Task Scheduler Manager, Hosts Manager, and native zero-injection Windows visual mods.";
    public string AboutCreditsLine => IsSpanish
        ? "Inspirado e integrado con ideas de Win Task Blocker (Irving Ngr), PulseMonitor (VaultSoft), FirewallBlocker (prince-jacob) y mods comunitarios de Windhawk."
        : "Built by Irving Ngr with feature inspiration from Win Task Blocker, PulseMonitor (VaultSoft), FirewallBlocker (prince-jacob), and community Windhawk mods.";
    public string AboutDisclaimer => IsSpanish
        ? "Aviso legal: Este software se proporciona \"tal cual\", sin garantía. Los mods de Windows funcionan de forma nativa sin inyección de DLL para máxima compatibilidad con anti-cheats."
        : "Disclaimer: Provided \"as is\" without warranty. All Windows mods operate natively without DLL injection for maximum anti-cheat & Windows Defender safety.";
    public string CraftedByPrefix => IsSpanish ? "Creado por" : "Crafted by";
    public string CardVersionHeader => IsSpanish ? "VERSIÓN" : "VERSION";
    public string CardVersionTitle => "v1.1.22";
    public string CardVersionDesc => IsSpanish
        ? ".NET 8 WPF ReadyToRun + Win32/DWM/ETW/SMTC Nativo"
        : ".NET 8 WPF ReadyToRun + Native Win32/DWM/ETW/SMTC";
    public string CardAuthorHeader => IsSpanish ? "DESARROLLADOR" : "DEVELOPER";
    public string CardAuthorDesc => IsSpanish
        ? "Apoya el proyecto y futuras actualizaciones en Ko-fi"
        : "Support ongoing development & new features on Ko-fi";
    public string CheckUpdatesBtn => IsSpanish ? "🔄 Buscar Actualizaciones" : "🔄 Check for Updates";

    // Optional CPU MSR Driver Hint (only visible when Windows exposes no ACPI/MSR CPU temp)
    public string CpuPawnIoBannerTitle => IsSpanish
        ? "Sensor térmico directo del CPU (MSR) no disponible en Windows"
        : "Direct CPU Package Thermal Sensor (MSR) not active";
    public string CpuPawnIoBannerDesc => IsSpanish
        ? "Tu placa/BIOS no expone zonas térmicas ACPI estándar. Instala el driver oficial firmado por Microsoft PawnIO (gratis, open-source y seguro para Defender, usado por LibreHardwareMonitor y FanControl) para leer temperatura exacta del paquete CPU y frecuencias por núcleo."
        : "Your BIOS does not expose standard Windows ACPI thermal zones. Install the official Microsoft-signed PawnIO driver (free, open-source & Defender-safe, used by LibreHardwareMonitor & FanControl) to unlock exact CPU package temps & per-core clocks.";
    public string CpuPawnIoInstallBtn => IsSpanish ? "⬇ Instalar PawnIO" : "⬇ Install PawnIO";

    // Keyboard Shortcuts & Quick Actions (displayed in About)
    public string ShortcutsSectionHeader => IsSpanish ? "ATAJOS DE TECLADO Y ACCESOS RÁPIDOS" : "KEYBOARD SHORTCUTS & QUICK ACTIONS";
    public string ShortcutToggleOverlay => IsSpanish
        ? "Mostrar u ocultar el Overlay FPS flotante (atajo global, funciona dentro de juegos)"
        : "Toggle Floating FPS Overlay (global hotkey — works anywhere & in-game)";
    public string ShortcutHeaderRightClick => IsSpanish
        ? "Ir directamente a los ajustes de Media Controls, FPS Overlay o Blocked Tasks"
        : "Jump directly to Media Controls, FPS Overlay, or Blocked Tasks settings";
    public string ShortcutOverlayDblClick => IsSpanish
        ? "Ocultar rápidamente el Overlay FPS flotante (cuando no está bloqueado)"
        : "Quickly hide the Floating FPS Overlay (when unlocked)";
    public string ShortcutQuickAdd => IsSpanish
        ? "Confirmar o limpiar la búsqueda predictiva en Tareas Bloqueadas"
        : "Confirm or clear predictive process search in Blocked Tasks";

    // System Tray
    public string TrayOpenText => IsSpanish ? "Abrir Gamer CP" : "Open Gamer CP";
    public string TrayCheckUpdates => IsSpanish ? "Buscar Actualizaciones..." : "Check for Updates...";
    public string TrayExitText => IsSpanish ? "Salir de Gamer CP" : "Exit Gamer CP";
    public string TrayBlockerToggle => IsSpanish ? "Motor de Bloqueo" : "Process Blocker";
    public string TrayOverlayToggle => IsSpanish ? "Overlay FPS Flotante" : "Floating FPS Overlay";
    public string TrayOverlayLock => IsSpanish ? "Bloquear Overlay (Click-Through)" : "Lock Overlay (Click-Through)";
    public string TrayIslandLock => IsSpanish ? "Bloquear Media Controls (Click-Through)" : "Lock Media Controls (Click-Through)";
    public string TrayModsMenu => IsSpanish ? "Mods de Windows" : "Windows Mods";
    public string TrayNavMenu => IsSpanish ? "Ir a Sección..." : "Quick Jump...";

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
