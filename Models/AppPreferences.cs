namespace GamerCP.Models;

public class OverlaySettings
{
    public bool Enabled { get; set; } = false;
    public int OpacityPercent { get; set; } = 85; // 10..100
    public double PosX { get; set; } = -1;
    public double PosY { get; set; } = -1;
    public bool ClickThrough { get; set; } = false;
    public string LayoutMode { get; set; } = "Horizontal"; // Horizontal, Vertical, Compact
    public int FontSize { get; set; } = 12; // 10..18
    public string BackgroundStyle { get; set; } = "Glass"; // Glass, Transparent, Solid
    public bool HotkeyEnabled { get; set; } = true; // Ctrl+Shift+M

    // Customizable visible metrics
    public bool ShowFps { get; set; } = true;
    public bool ShowFrameTime { get; set; } = true;
    public bool ShowCpu { get; set; } = true;
    public bool ShowCpuTemp { get; set; } = true;
    public bool ShowGpu { get; set; } = true;
    public bool ShowGpuTemp { get; set; } = true;
    public bool ShowVram { get; set; } = false;
    public bool ShowRam { get; set; } = true;
    public bool ShowDisk { get; set; } = false;
    public bool ShowClock { get; set; } = false;
}

public class WindowsModsSettings
{
    // 1. Translucent Windows (Native DWM SetWinEventHook — zero DLL injection)
    public bool TranslucentWindowsEnabled { get; set; } = false;
    public string TranslucentEffect { get; set; } = "AcrylicBlur"; // AcrylicBlur, LiquidGlass, Acrylic, Mica, Tabbed, Glass
    public int TranslucentBlurTint { get; set; } = 75; // 0..100 (WCA Acrylic Blur tint density — recommended 75%)
    public int TranslucentOpacity { get; set; } = 100; // 20..100 (100% = pure DWM blur, <100% adds LWA_ALPHA)
    public bool TranslucentExcludeFullscreen { get; set; } = true;
    public string TranslucentExclusions { get; set; } = "obs64.exe, vlc.exe, potplayermini64.exe, Illustrator.exe";

    // 2. Taskbar Auto-Hide (Show on Hover — native Win32 layered fade inspired by Windhawk)
    public bool TaskbarHoverFadeEnabled { get; set; } = false;
    public int TaskbarHiddenOpacity { get; set; } = 30; // 0..100
    public int TaskbarHideDelayMs { get; set; } = 50;   // 0..3000
    public int TaskbarFadeDurationMs { get; set; } = 200; // 0..1000

    // 3. Island Media Controls (Native SMTC Dynamic Island pill)
    public bool IslandMediaEnabled { get; set; } = false;
    public string IslandPosition { get; set; } = "TaskbarRight"; // TaskbarLeft, TaskbarCenter, TaskbarRight, TopCenter
    public double IslandPosX { get; set; } = -1;
    public double IslandPosY { get; set; } = -1;
    public int IslandOpacity { get; set; } = 88; // 25..100
    public bool IslandAutoHideWhenIdle { get; set; } = true;
    public bool IslandShowAlbumArt { get; set; } = true;
    public bool IslandDynamicAlbumColor { get; set; } = true;
    public bool IslandClickThrough { get; set; } = false;

    // 4. Taskbar Dock Animation (Safe Native Floating LiquidGlass2 Gamer Dock)
    public bool GamerDockEnabled { get; set; } = false;
    public string DockAnimationCurve { get; set; } = "Cosine"; // Cosine, Linear, Exponential
    public int DockMaxScalePercent { get; set; } = 135; // 110..180
    public int DockEffectRadiusPx { get; set; } = 100;  // 60..220
    public string DockSizePreset { get; set; } = "Large"; // Small, Medium, Large
    public bool DockLockPosition { get; set; } = false;
    public double DockPosX { get; set; } = -1;
    public double DockPosY { get; set; } = -1;
    public string DockPosition { get; set; } = "Bottom"; // Bottom, Top
    public int DockOpacity { get; set; } = 88; // 25..100
    public List<string> DockPinnedApps { get; set; } = new();
}

public class AppPreferences
{
    // Language ("en" default, or "es")
    public string Language { get; set; } = "en";

    // General & Startup Options
    public bool LaunchAtWindowsStartup { get; set; } = true;
    public bool StartMinimizedOnWindowsStartup { get; set; } = true;
    public bool ShowInForegroundOnStart { get; set; } = false;
    public bool MinimizeToTrayOnClose { get; set; } = true;

    // Log Options
    public bool EnableLogOnFile { get; set; } = false;
    public bool WarnIfLogExceedsSize { get; set; } = false;
    public double MaxLogSizeMb { get; set; } = 15.0;
    public string DefaultLogEditor { get; set; } = "notepad.exe";

    // Process Blocker Engine Options
    public bool StartMonitoringOnAppStart { get; set; } = true;
    public bool ShowNotificationWhenBlocked { get; set; } = true;
    public bool ShowNotificationWhenConnectionBlocked { get; set; } = true;
    public int NotificationDurationSeconds { get; set; } = 4;
    public bool MonitorModeOnly { get; set; } = false;
    public bool FastRealtimeCheck { get; set; } = true;
    public int ScanIntervalMs { get; set; } = 350;

    // Crystal Appearance Defaults: 40% Opacity (0.40) + Windows Blue
    public double GlassOpacity { get; set; } = 0.40;
    public string AccentTheme { get; set; } = "WindowsBlue"; // WindowsBlue, PurpleNebula, MidnightDark, ArcticCyan, WindowsAccent, LiquidGlass

    // Hardware Monitor Settings (PulseMonitor parity)
    public int MonitorPollMs { get; set; } = 1000; // 250..5000
    public int AlertTempC { get; set; } = 85;
    public int AlertCpuPct { get; set; } = 90;
    public int AlertGpuPct { get; set; } = 95;
    public int AlertRamPct { get; set; } = 90;
    public int AlertDiskFreePct { get; set; } = 10;
    public string AlertSound { get; set; } = "none"; // none, beep

    // Dashboard Widget Toggles
    public bool DashShowCpu { get; set; } = true;
    public bool DashShowGpu { get; set; } = true;
    public bool DashShowRam { get; set; } = true;
    public bool DashShowFps { get; set; } = true;
    public bool DashShowCharts { get; set; } = true;
    public bool DashShowDrives { get; set; } = true;

    // Floating FPS Overlay Settings
    public OverlaySettings Overlay { get; set; } = new();

    // Native Windows Mods Settings
    public WindowsModsSettings Mods { get; set; } = new();
}
