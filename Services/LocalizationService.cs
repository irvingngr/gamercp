using System.Collections.Concurrent;
using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace GamerCP.Services;

public class LocalizationService : INotifyPropertyChanged
{
    public static LocalizationService Instance { get; } = new();

    private static readonly ConcurrentDictionary<string, Dictionary<string, string>> LocaleCache =
        new(StringComparer.OrdinalIgnoreCase);

    private string _currentLanguage = "en";

    public string CurrentLanguage
    {
        get => _currentLanguage;
        set
        {
            string normalized = FlagDrawingHelper.NormalizeCode(value);
            if (string.Equals(_currentLanguage, normalized, StringComparison.OrdinalIgnoreCase)) return;
            _currentLanguage = normalized;
            OnPropertyChanged(string.Empty);
            LanguageChanged?.Invoke(_currentLanguage);
        }
    }

    public bool IsSpanish => string.Equals(_currentLanguage, "es", StringComparison.OrdinalIgnoreCase);
    public LanguageOption CurrentLanguageOption => FlagDrawingHelper.GetOption(_currentLanguage);
    public event Action<string>? LanguageChanged;

    public void ToggleLanguage() => CurrentLanguage = IsSpanish ? "en" : "es";

    public string T(string key, string fallback)
    {
        if (string.Equals(_currentLanguage, "en", StringComparison.OrdinalIgnoreCase))
            return fallback;

        var dict = GetOrLoadLocale(_currentLanguage);
        if (dict.TryGetValue(key, out var val) && !string.IsNullOrWhiteSpace(val))
            return val;

        return fallback;
    }

    public string Format(string key, string fallbackFormat, params object[] args)
    {
        string fmt = T(key, fallbackFormat);
        try
        {
            return string.Format(fmt, args);
        }
        catch
        {
            return string.Format(fallbackFormat, args);
        }
    }

    private static Dictionary<string, string> GetOrLoadLocale(string code)
    {
        return LocaleCache.GetOrAdd(code, c =>
        {
            try
            {
                var asm = Assembly.GetExecutingAssembly();
                string suffix = $".{c}.json";
                string? resName = asm.GetManifestResourceNames()
                    .FirstOrDefault(n => n.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));

                if (resName == null)
                    return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                using Stream? stream = asm.GetManifestResourceStream(resName);
                if (stream == null)
                    return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                using var reader = new StreamReader(stream);
                string json = reader.ReadToEnd();
                var parsed = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
                return parsed != null
                    ? new Dictionary<string, string>(parsed, StringComparer.OrdinalIgnoreCase)
                    : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }
            catch
            {
                return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }
        });
    }

    // Header & Window
    public string AppTitle => "Gamer CP";
    public string AppSubtitle => T(nameof(AppSubtitle), "v1.1.28 Gamer Control Panel");
    public string HeaderUpdateTooltip => T(nameof(HeaderUpdateTooltip),
        "New version available on GitHub — Click to download and update automatically");
    public string ProtectionActive => T(nameof(ProtectionActive), "Blocker On");
    public string EnginePaused => T(nameof(EnginePaused), "Blocker Off");
    public string HeaderToggleTooltip => T(nameof(HeaderToggleTooltip),
        "Left-click: Toggle process blocker · Right-click: Open Blocked Tasks");
    public string IslandHeaderTooltip => T(nameof(IslandHeaderTooltip),
        "Left-click: Toggle Media Controls · Right-click: Open Media Controls settings");
    public string OverlayHeaderBtn => T(nameof(OverlayHeaderBtn), "📊 FPS Overlay");
    public string OverlayHeaderTooltip => T(nameof(OverlayHeaderTooltip),
        "Left-click: Toggle FPS Overlay (Ctrl+Shift+M) · Right-click: Open FPS Overlay settings");
    public string FlagTooltip => Format(nameof(FlagTooltip),
        "Language: {0} (Click to select language)", CurrentLanguageOption.NativeName);
    public string LangSearchPlaceholder => T(nameof(LangSearchPlaceholder), "Search language...");
    public string MinTooltip => T(nameof(MinTooltip), "Minimize");
    public string MaxTooltip => T(nameof(MaxTooltip), "Maximize / Restore");
    public string CloseTooltip => T(nameof(CloseTooltip), "Close to Tray");

    // Sidebar Navigation
    public string NavMonitor => T(nameof(NavMonitor), "Hardware Monitor");
    public string NavBlockedTasks => T(nameof(NavBlockedTasks), "Blocked Tasks");
    public string NavFirewall => T(nameof(NavFirewall), "Firewall Blocker");
    public string NavWindowsMods => T(nameof(NavWindowsMods), "Windows Mods");
    public string NavStartup => T(nameof(NavStartup), "Windows Startup");
    public string NavServicesOptimizer => T(nameof(NavServicesOptimizer), "Services Optimizer");
    public string NavHosts => T(nameof(NavHosts), "Hosts Manager");
    public string NavPreferences => T(nameof(NavPreferences), "Preferences");
    public string NavAbout => T(nameof(NavAbout), "About");
    public string SidebarRigHeader => T(nameof(SidebarRigHeader), "MY RIG");
    public string SidebarRigTooltip => T(nameof(SidebarRigTooltip),
        "Click to open full hardware inventory in My Rig");
    public string SessionSummaryHeader => T(nameof(SessionSummaryHeader), "LIVE TELEMETRY");
    public string ActiveRulesLabel => T(nameof(ActiveRulesLabel), "Active Groups");
    public string BlockedCountLabel => T(nameof(BlockedCountLabel), "Blocked Tasks");
    public string FirewallBlockedCountLabel => T(nameof(FirewallBlockedCountLabel), "Firewall Blocked");
    public string SupportKofiBtn => T(nameof(SupportKofiBtn), "☕ Support me on Ko-fi");

    // Search Placeholders per Tab
    public string SearchPlaceholderBlocked => T(nameof(SearchPlaceholderBlocked),
        "Search blocked tasks, groups, or parent apps...");
    public string SearchPlaceholderFirewall => T(nameof(SearchPlaceholderFirewall),
        "Filter scanned executables (.exe) by name or path...");
    public string SearchPlaceholderStartup => T(nameof(SearchPlaceholderStartup),
        "Search startup apps, registry, Startup folders, UWP/MSIX or Task Scheduler...");
    public string SearchPlaceholderServices => T(nameof(SearchPlaceholderServices),
        "Search services by name, display name, description, vendor or status...");
    public string SearchPlaceholderHosts => T(nameof(SearchPlaceholderHosts),
        "Search hosts entries, IPs, domains or comments...");

    // Hardware Monitor (PulseMonitor Integration)
    public string MonitorViewTitle => T(nameof(MonitorViewTitle), "Hardware & Performance Monitor");
    public string MonitorViewSubtitle => T(nameof(MonitorViewSubtitle),
        "Real-time CPU, GPU, RAM, Storage & FPS telemetry with customizable floating HUD overlay.");
    public string SubTabDashboard => T(nameof(SubTabDashboard), "Dashboard");
    public string SubTabCpu => T(nameof(SubTabCpu), "CPU");
    public string SubTabMemory => T(nameof(SubTabMemory), "Memory");
    public string SubTabGpu => T(nameof(SubTabGpu), "GPU");
    public string SubTabStorage => T(nameof(SubTabStorage), "Storage");
    public string SubTabMyRig => T(nameof(SubTabMyRig), "My Rig");
    public string SubTabOverlay => T(nameof(SubTabOverlay), "FPS Overlay");
    public string CopyRigBtn => T(nameof(CopyRigBtn), "📋 Copy Rig Specs");
    public string RefreshRigBtn => T(nameof(RefreshRigBtn), "🔄 Refresh Specs");
    public string ToggleOverlayBtn => T(nameof(ToggleOverlayBtn), "Toggle Overlay");
    public string ExportCsvBtn => T(nameof(ExportCsvBtn), "📄 Export CSV");
    public string UptimeLabel => T(nameof(UptimeLabel), "System Uptime");
    public string LiveChartsTitle => T(nameof(LiveChartsTitle), "LIVE USAGE HISTORY (60s)");
    public string DrivesSectionTitle => T(nameof(DrivesSectionTitle), "STORAGE DRIVES");
    public string PerCoreTitle => T(nameof(PerCoreTitle), "PER-CORE LOAD");

    // Overlay Customizer
    public string OverlaySettingsTitle => T(nameof(OverlaySettingsTitle),
        "Floating Overlay Customizer (FPS / CPU / GPU / RAM)");
    public string OverlaySettingsSubtitle => T(nameof(OverlaySettingsSubtitle),
        "Always-on-top zero-injection overlay (anti-cheat safe). Drag freely or lock with click-through.");
    public string OverlayEnableLabel => T(nameof(OverlayEnableLabel),
        "Enable Floating Overlay (Hotkey: Ctrl+Shift+M)");
    public string OverlayOpacityLabel => T(nameof(OverlayOpacityLabel),
        "Overlay Opacity / Transparency:");
    public string OverlayClickThroughLabel => T(nameof(OverlayClickThroughLabel),
        "Click-Through Lock (mouse clicks pass through to games)");
    public string OverlayLayoutLabel => T(nameof(OverlayLayoutLabel), "Overlay Layout:");
    public string OverlayBgLabel => T(nameof(OverlayBgLabel), "Background Style:");
    public string OverlayFontSizeLabel => T(nameof(OverlayFontSizeLabel), "Font Size:");
    public string OverlayResetPosBtn => T(nameof(OverlayResetPosBtn), "↺ Reset Position");
    public string OverlayMetricsHeader => T(nameof(OverlayMetricsHeader), "VISIBLE OVERLAY METRICS");

    // View: Blocked Tasks & App Grouping
    public string BlockedViewTitle => T(nameof(BlockedViewTitle), "Blocked Tasks & Grouped Rules");
    public string BlockedViewSubtitle => T(nameof(BlockedViewSubtitle),
        "Group one or multiple apps and assign direct or conditional parent-app rules in one unified view.");
    public string NewGroupBtn => T(nameof(NewGroupBtn), "＋ New Group");
    public string AddTaskBtn => T(nameof(AddTaskBtn), "＋ Add App");
    public string EditGroupRuleBtn => T(nameof(EditGroupRuleBtn), "⚙ Rule");
    public string QuickAddPlaceholder => T(nameof(QuickAddPlaceholder),
        "⚡ Instant search: type a process name (e.g. adobe, chrome, anydesk.exe) and press Enter...");
    public string BlockNowBtn => T(nameof(BlockNowBtn), "Block");
    public string ResetCountersBtn => T(nameof(ResetCountersBtn), "↺ Reset Counts");
    public string DeleteSelectedBtn => T(nameof(DeleteSelectedBtn), "🗑 Delete");
    public string UngroupedSectionTitle => T(nameof(UngroupedSectionTitle), "INDIVIDUAL APPS (UNGROUPED)");
    public string GroupsSectionTitle => T(nameof(GroupsSectionTitle), "APP GROUPS & CONDITIONAL RULES");

    // Rule Mode Options
    public string RuleNameLabel => T(nameof(RuleNameLabel), "Group Name:");
    public string RuleDescLabel => T(nameof(RuleDescLabel), "Description:");
    public string RuleModeLabel => T(nameof(RuleModeLabel), "Blocking Rule:");
    public string ModeOptionAlways => T(nameof(ModeOptionAlways), "Always block (Direct)");
    public string ModeOptionInactive => T(nameof(ModeOptionInactive), "Block when parent app is NOT running");
    public string ModeOptionActive => T(nameof(ModeOptionActive), "Block ONLY while parent app IS running (Gaming Mode)");
    public string AnchorsLabel => T(nameof(AnchorsLabel), "Parent / Anchor App(s) (comma-separated):");
    public string AnchorsHint => T(nameof(AnchorsHint), "E.g.: Photoshop.exe, Illustrator.exe, valorant.exe");
    public string GroupAppsLabel => T(nameof(GroupAppsLabel), "Apps in Group (comma-separated or add via ＋):");
    public string SaveRuleBtn => T(nameof(SaveRuleBtn), "💾 Save Group");
    public string DeleteRuleBtn => T(nameof(DeleteRuleBtn), "🗑 Delete Group");
    public string LastBlockedPrefix => T(nameof(LastBlockedPrefix), "Last:");
    public string NeverBlocked => T(nameof(NeverBlocked), "Never");

    // Firewall Blocker
    public string FirewallViewTitle => T(nameof(FirewallViewTitle), "Firewall Blocker (Windows Firewall)");
    public string FirewallViewSubtitle => T(nameof(FirewallViewSubtitle),
        "Scan folders recursively for executables (.exe) and block or unblock Inbound & Outbound Windows Firewall rules.");
    public string FwBrowseFolderBtn => T(nameof(FwBrowseFolderBtn), "📁 Browse Folder");
    public string FwScanFolderBtn => T(nameof(FwScanFolderBtn), "🔍 Scan Folder");
    public string FwAddSingleExeBtn => T(nameof(FwAddSingleExeBtn), "＋ Add .exe");
    public string FwLoadManagedBtn => T(nameof(FwLoadManagedBtn), "🛡 View Blocked");
    public string FwRefreshBlockedBtn => T(nameof(FwRefreshBlockedBtn), "🔄 Reload Blocked");
    public string FwSelectAllBtn => T(nameof(FwSelectAllBtn), "☑ Select All");
    public string FwClearListBtn => T(nameof(FwClearListBtn), "✖ Clear List");
    public string FwBlockSelectedBtn => T(nameof(FwBlockSelectedBtn), "🚫 Block Selected");
    public string FwRemoveBlockBtn => T(nameof(FwRemoveBlockBtn), "✅ Remove Block");
    public string FwDirectionBothLabel => T(nameof(FwDirectionBothLabel), "In + Out (Both)");
    public string FwDirectionOutboundLabel => T(nameof(FwDirectionOutboundLabel), "Outbound Only");
    public string FwDirectionInboundLabel => T(nameof(FwDirectionInboundLabel), "Inbound Only");
    public string FwFolderPlaceholder => T(nameof(FwFolderPlaceholder),
        "Select a game or software folder to scan all .exe files...");

    // Windows Native Mods
    public string ModsViewTitle => T(nameof(ModsViewTitle), "Native Windows Mods (Zero-Injection)");
    public string ModsViewSubtitle => T(nameof(ModsViewSubtitle),
        "Toggle native Windows 10/11 visual mods with a single switch. 100% anti-cheat & Windows Defender safe.");
    public string ModTranslucentTitle => T(nameof(ModTranslucentTitle), "Translucent Windows");
    public string ModTranslucentDesc => T(nameof(ModTranslucentDesc),
        "Applies native DWM Acrylic Blur (WCA), Liquid Glass, Acrylic System, Mica, Tabbed, or Translucent Glass, cleanly restoring all windows when disabled.");
    public string ModTranslucentHint => T(nameof(ModTranslucentHint),
        "Tip: Keep Window Opacity at 100% for pure native DWM blur; lower it to blend uniform transparency. Blur Tint (recommended 75%) adjusts Acrylic Blur (WCA) and Liquid Glass density.");
    public string ModBlurTintLabel => T(nameof(ModBlurTintLabel), "Blur Tint (WCA · rec. 75%)");
    public string ModBypassLabel => T(nameof(ModBypassLabel), "Bypassed apps (excluded):");
    public string ModBypassAddBtn => T(nameof(ModBypassAddBtn), "＋ Bypass App");
    public string ModBypassModalTitle => T(nameof(ModBypassModalTitle), "Bypass App from Translucent Windows");
    public string ModTaskbarHoverTitle => T(nameof(ModTaskbarHoverTitle), "Taskbar Auto-Hide (Show on Hover)");
    public string ModTaskbarHoverDesc => T(nameof(ModTaskbarHoverDesc),
        "Smoothly fades the Windows taskbar down to your hidden opacity (default 30%) when idle and reveals it at 100% on mouse hover.");
    public string ModIslandMediaTitle => T(nameof(ModIslandMediaTitle), "Media Controls");
    public string ModIslandMediaDesc => T(nameof(ModIslandMediaDesc),
        "Compact floating media pill with album art, dynamic album colors, progress scrubber, and SMTC playback controls (adaptive Repeat/Shuffle when supported).");
    public string ModDockTitle => T(nameof(ModDockTitle), "Taskbar Dock Animation (Gamer Dock)");
    public string ModDockDesc => T(nameof(ModDockDesc),
        "Floating macOS-style app dock with smooth hover magnification (Cosine / Linear / Exponential), running apps & quick launch shortcuts.");
    public string ModIconsExplorerBtn => T(nameof(ModIconsExplorerBtn), "🖼 Windows Icons");
    public string ModIconsExplorerTooltip => T(nameof(ModIconsExplorerTooltip),
        "Visually browse native Windows icons in %SystemRoot%\\System32 DLLs and copy their path to clipboard");
    public string IconsExplorerTitle => T(nameof(IconsExplorerTitle), "Windows Icons Explorer");
    public string IconsExplorerSubtitle => T(nameof(IconsExplorerSubtitle),
        "Visual icon browser for %SystemRoot%\\System32\\*.dll · Click any icon to copy its path");
    public string IconsExplorerSizeLabel => T(nameof(IconsExplorerSizeLabel), "Size:");
    public string IconsExplorerSearchPlaceholder => T(nameof(IconsExplorerSearchPlaceholder), "Filter DLL or description...");
    public string IconsExplorerLightBgBtn => T(nameof(IconsExplorerLightBgBtn), "☀ Light Tiles");
    public string IconsExplorerDarkBgBtn => T(nameof(IconsExplorerDarkBgBtn), "🌙 Dark Tiles");
    public string IconsExplorerCopyPathBtn => T(nameof(IconsExplorerCopyPathBtn), "📋 Copy path");
    public string IconsExplorerCopyWithIndexBtn => T(nameof(IconsExplorerCopyWithIndexBtn), "Copy with index");
    public string IconsExplorerFooterHint => T(nameof(IconsExplorerFooterHint),
        "Left-click any icon: copies its DLL path (%SystemRoot%\\System32\\...) ready to paste in Change Icon. Right-click: copies path + index.");
    public string IconsExplorerViewAllCatTooltip => T(nameof(IconsExplorerViewAllCatTooltip),
        "Click to view all DLLs in this category");
    public string IconsExplorerLoadingText => T(nameof(IconsExplorerLoadingText), "Extracting icons...");
    public string IconsExplorerEmptyDllText => T(nameof(IconsExplorerEmptyDllText),
        "No icons were found in this DLL on this Windows installation.");
    public string IconsCatMainTitle => T(nameof(IconsCatMainTitle), "Main (Most Complete & Modern)");
    public string IconsCatMainSub => T(nameof(IconsCatMainSub), "Core modern system icon packs");
    public string IconsCatNetTitle => T(nameof(IconsCatNetTitle), "Network, System & Administration");
    public string IconsCatNetSub => T(nameof(IconsCatNetSub), "Networking, devices, security & admin tools");
    public string IconsCatRetroTitle => T(nameof(IconsCatRetroTitle), "Classic / Retro (Windows 95/98 Style)");
    public string IconsCatRetroSub => T(nameof(IconsCatRetroSub), "Nostalgic Windows 3.1 / 95 / 98 icons");

    // Startup Manager
    public string StartupViewTitle => T(nameof(StartupViewTitle), "Windows Startup & Scheduled Tasks Manager");
    public string StartupViewSubtitle => T(nameof(StartupViewSubtitle),
        "Enable, disable, or sort startup items across 64/32-bit Registry, Startup folders, UWP/MSIX apps & Task Scheduler.");
    public string RefreshBtn => T(nameof(RefreshBtn), "🔄 Refresh");
    public string AddStartupBtn => T(nameof(AddStartupBtn), "＋ Add to Startup");
    public string StartupSortLabel => T(nameof(StartupSortLabel), "Sort:");

    // Services Optimizer (ESO Next-Gen)
    public string ServicesViewTitle => T(nameof(ServicesViewTitle), "Windows Services Optimizer");
    public string ServicesViewSubtitle => T(nameof(ServicesViewSubtitle),
        "Optimize Windows 10/11 & 3rd-party services safely with presets, custom groups, ESO .ini import & Registry lock protection.");
    public string SvcProfileDefault => T(nameof(SvcProfileDefault), "Default");
    public string SvcProfileSafe => T(nameof(SvcProfileSafe), "Safe");
    public string SvcProfileTweaked => T(nameof(SvcProfileTweaked), "Tweaked");
    public string SvcProfileExtreme => T(nameof(SvcProfileExtreme), "Extreme");
    public string SvcProfileCustom => T(nameof(SvcProfileCustom), "Custom");
    public string SvcProfileCustomTooltip => T(nameof(SvcProfileCustomTooltip),
        "Your personal profile — keeps current Windows startup states unless you edit specific services");
    public string SvcApplyBtn => T(nameof(SvcApplyBtn), "🚀 Apply Marked");
    public string SvcRestoreBtn => T(nameof(SvcRestoreBtn), "↩ Restore Backup");
    public string SvcResetListBtn => T(nameof(SvcResetListBtn), "↺ Reset List");
    public string SvcImportIniBtn => T(nameof(SvcImportIniBtn), "📥 Import ESO .ini");
    public string SvcExportIniBtn => T(nameof(SvcExportIniBtn), "💾 Export .ini");
    public string SvcExportRegBtn => T(nameof(SvcExportRegBtn), "📄 Export .reg");
    public string SvcOpenConfigFolderBtn => T(nameof(SvcOpenConfigFolderBtn), "📂 Config Folder");
    public string SvcOpenServicesMscBtn => T(nameof(SvcOpenServicesMscBtn), "🛠 services.msc");
    public string SvcAddServiceBtn => T(nameof(SvcAddServiceBtn), "＋ Add Service");
    public string SvcNewGroupBtn => T(nameof(SvcNewGroupBtn), "＋ New Group");
    public string SvcReadAllToggle => T(nameof(SvcReadAllToggle), "Read All Windows Services");
    public string SvcHideUninstalledToggle => T(nameof(SvcHideUninstalledToggle), "Hide Not Installed");
    public string SvcCheckAllBtn => T(nameof(SvcCheckAllBtn), "☑ Mark All");
    public string SvcUncheckAllBtn => T(nameof(SvcUncheckAllBtn), "☐ Unmark All");
    public string SvcProtectMarkedBtn => T(nameof(SvcProtectMarkedBtn), "🔒 Protect Marked");
    public string SvcUnprotectMarkedBtn => T(nameof(SvcUnprotectMarkedBtn), "🔓 Unprotect Marked");
    public string SvcToolsBtn => T(nameof(SvcToolsBtn), "🧰 Import / Export ▾");
    public string SvcColService => T(nameof(SvcColService), "Service / Display Name");
    public string SvcColStatus => T(nameof(SvcColStatus), "Status");
    public string SvcColCurrent => T(nameof(SvcColCurrent), "Current");
    public string SvcColTarget => T(nameof(SvcColTarget), "Target");
    public string SvcColDescription => T(nameof(SvcColDescription), "Description");
    public string SvcColProtect => T(nameof(SvcColProtect), "Lock");
    public string SvcColActions => T(nameof(SvcColActions), "Actions");
    public string SvcStatusRunning => T(nameof(SvcStatusRunning), "Running");
    public string SvcStatusStopped => T(nameof(SvcStatusStopped), "Stopped");
    public string SvcStatusPaused => T(nameof(SvcStatusPaused), "Paused");
    public string SvcStatusPending => T(nameof(SvcStatusPending), "Pending");
    public string SvcStatusNotInstalled => T(nameof(SvcStatusNotInstalled), "Not Installed");
    public string SvcStartAuto => T(nameof(SvcStartAuto), "Automatic");
    public string SvcStartAutoDelayed => T(nameof(SvcStartAutoDelayed), "Auto (Delayed)");
    public string SvcStartManual => T(nameof(SvcStartManual), "Manual");
    public string SvcStartDisabled => T(nameof(SvcStartDisabled), "Disabled");
    public string SvcStartUnknown => T(nameof(SvcStartUnknown), "Unknown");
    public string SvcAllGroupsChip => T(nameof(SvcAllGroupsChip), "All Services");
    public string SvcAllGroupsTooltip => T(nameof(SvcAllGroupsTooltip), "Show all services without group filtering");
    public string SvcEditModalTitle => T(nameof(SvcEditModalTitle), "Edit Service Optimization");
    public string SvcAddModalTitle => T(nameof(SvcAddModalTitle), "Add Windows Service to Optimizer");
    public string SvcGroupModalTitle => T(nameof(SvcGroupModalTitle), "Configure Custom Service Group");
    public string SvcProtectCheckboxLabel => T(nameof(SvcProtectCheckboxLabel),
        "🔒 Protect service settings (lock Registry key against changes by Windows/apps)");
    public string SvcEditCurrentStartLabel => T(nameof(SvcEditCurrentStartLabel), "Apply Startup Type Now:");
    public string SvcEditRestoreStartLabel => T(nameof(SvcEditRestoreStartLabel), "Backup / Restore Type:");
    public string SvcEditPresetsHeader => T(nameof(SvcEditPresetsHeader), "PRESET PROFILE TARGETS");
    public string SvcGroupNameLabel => T(nameof(SvcGroupNameLabel), "Group Name:");
    public string SvcGroupDescLabel => T(nameof(SvcGroupDescLabel), "Description:");
    public string SvcGroupServicesLabel => T(nameof(SvcGroupServicesLabel), "Services in Group (comma-separated or pick below):");
    public string SvcSaveBtn => T(nameof(SvcSaveBtn), "💾 Save");
    public string SvcDeleteGroupBtn => T(nameof(SvcDeleteGroupBtn), "🗑 Delete Group");
    public string SvcGroupEnableTooltip => T(nameof(SvcGroupEnableTooltip), "Enable & restore all services in this group");
    public string SvcGroupDisableTooltip => T(nameof(SvcGroupDisableTooltip), "Disable & stop all services in this group");
    public string SvcProtectTooltip => T(nameof(SvcProtectTooltip), "Toggle Registry ACL Protection (Windows Update Blocker style)");
    public string SvcStartTooltip => T(nameof(SvcStartTooltip), "Start Service");
    public string SvcStopTooltip => T(nameof(SvcStopTooltip), "Stop Service");
    public string SvcRestartTooltip => T(nameof(SvcRestartTooltip), "Restart Service");
    public string SvcEditTooltip => T(nameof(SvcEditTooltip), "Edit Service");
    public string SvcRemoveTooltip => T(nameof(SvcRemoveTooltip), "Remove from optimizer list (does not delete Windows service)");

    // Hosts Manager
    public string HostsViewTitle => T(nameof(HostsViewTitle), "Hosts File Manager (Admin)");
    public string HostsViewSubtitle => T(nameof(HostsViewSubtitle),
        "Manage C:\\Windows\\System32\\drivers\\etc\\hosts with instant backup, rollback, and DNS cache flush.");
    public string HostsBackupBtn => T(nameof(HostsBackupBtn), "📦 Backup");
    public string HostsRevertBtn => T(nameof(HostsRevertBtn), "↩ Revert");
    public string HostsSaveBtn => T(nameof(HostsSaveBtn), "💾 Save Hosts");
    public string HostsIpLabel => T(nameof(HostsIpLabel), "Suggested IP:");
    public string HostsDomainLabel => T(nameof(HostsDomainLabel), "Domain:");
    public string HostsCommentLabel => T(nameof(HostsCommentLabel), "Comment (optional):");
    public string HostsAddBtn => T(nameof(HostsAddBtn), "＋ Add");
    public string HostsColIp => T(nameof(HostsColIp), "IP Address");
    public string HostsColDomain => T(nameof(HostsColDomain), "Domain / Hostname");
    public string HostsColComment => T(nameof(HostsColComment), "Comment");

    // Preferences & System Tools
    public string PrefsTitle => T(nameof(PrefsTitle), "Preferences & System Tools");
    public string PrefsSubtitle => T(nameof(PrefsSubtitle),
        "Silent startup, Acrylic Crystal appearance, hardware alerts, process engine settings & quick Windows tools (Win+R replacements).");
    public string GeneralSection => T(nameof(GeneralSection), "GENERAL & SILENT STARTUP");
    public string PrefLaunchStartup => T(nameof(PrefLaunchStartup), "Run Gamer CP on Windows startup");
    public string PrefStartMinimized => T(nameof(PrefStartMinimized),
        "Start silently minimized to System Tray at Windows boot");
    public string PrefShowForeground => T(nameof(PrefShowForeground), "Show window in foreground when launched manually");
    public string PrefMinimizeTray => T(nameof(PrefMinimizeTray), "Minimize to System Tray when closing window");
    public string EngineSection => T(nameof(EngineSection), "PROCESS BLOCKER ENGINE");
    public string PrefStartMonitoring => T(nameof(PrefStartMonitoring), "Auto-enable process blocker on startup");
    public string PrefShowNotification => T(nameof(PrefShowNotification), "Show tray notification when a process is blocked");
    public string PrefMonitorMode => T(nameof(PrefMonitorMode), "Monitor mode only (count & log without terminating)");
    public string PrefRealtime => T(nameof(PrefRealtime), "Low-CPU instant detection (WMI + Fast Win32 Snapshot)");
    public string LogSection => T(nameof(LogSection), "FILE LOGGING");
    public string PrefEnableLog => T(nameof(PrefEnableLog), "Enable activity logging on file (gamercp.log)");
    public string OpenLogBtn => T(nameof(OpenLogBtn), "Open Log");
    public string SavePrefsBtn => T(nameof(SavePrefsBtn), "💾 Save Preferences");
    public string SystemToolsSection => T(nameof(SystemToolsSection),
        "SYSTEM TOOLS (QUICK LAUNCH WITHOUT WIN+R)");
    public string BasicToolsLabel => T(nameof(BasicToolsLabel), "Basic");
    public string AdvancedToolsLabel => T(nameof(AdvancedToolsLabel), "Advanced");

    // PulseMonitor Settings inside Preferences
    public string MonitorPrefsSection => T(nameof(MonitorPrefsSection), "HARDWARE MONITOR & ALERTS (PULSE MONITOR)");
    public string PollRateLabel => T(nameof(PollRateLabel), "Poll Refresh Rate (ms):");
    public string TempAlertLabel => T(nameof(TempAlertLabel), "CPU/GPU Temp Alert (°C):");
    public string CpuAlertLabel => T(nameof(CpuAlertLabel), "CPU Usage Alert (%):");
    public string GpuAlertLabel => T(nameof(GpuAlertLabel), "GPU Usage Alert (%):");
    public string RamAlertLabel => T(nameof(RamAlertLabel), "RAM Usage Alert (%):");
    public string DiskAlertLabel => T(nameof(DiskAlertLabel), "Low Disk Space Alert (%):");
    public string AlertSoundLabel => T(nameof(AlertSoundLabel), "Alert Sound:");
    public string DashWidgetsSection => T(nameof(DashWidgetsSection), "DASHBOARD WIDGETS");

    // Crystal Appearance Card inside Preferences
    public string CrystalTitle => T(nameof(CrystalTitle), "✨ Acrylic Crystal Appearance");
    public string CrystalOpacityLabel => T(nameof(CrystalOpacityLabel), "Crystal Opacity:");
    public string ThemeWindowsBlue => T(nameof(ThemeWindowsBlue), "💠 Windows Blue");
    public string ThemePurpleNebula => T(nameof(ThemePurpleNebula), "🔮 Purple Nebula");
    public string ThemeMidnightDark => T(nameof(ThemeMidnightDark), "🌑 Midnight Dark");
    public string ThemeArcticCyan => T(nameof(ThemeArcticCyan), "❄️ Arctic Cyan");
    public string ThemeWindowsAccent => T(nameof(ThemeWindowsAccent), "🎨 Windows Accent");
    public string ThemeLiquidGlass => T(nameof(ThemeLiquidGlass), "💧 Liquid Glass");
    public string ActivityFeedTitle => T(nameof(ActivityFeedTitle), "Real-Time Activity Log");

    // Modals
    public string ModalTitle => T(nameof(ModalTitle), "Add Application to Blocked Tasks");
    public string ModalSearchLabel => T(nameof(ModalSearchLabel),
        "Executable name or instant filter across running processes:");
    public string BrowseFileBtn => T(nameof(BrowseFileBtn), "📁 Browse (.exe)...");
    public string RefreshActiveBtn => T(nameof(RefreshActiveBtn), "🔄 Refresh");
    public string ColMemory => T(nameof(ColMemory), "Memory");
    public string CancelBtn => T(nameof(CancelBtn), "Cancel");
    public string ConfirmAddBtn => T(nameof(ConfirmAddBtn), "＋ Add");

    // About
    public string AboutHeaderTitle => "Gamer CP v1.1.28 — Gamer Control Panel";
    public string AboutBadgeText => T(nameof(AboutBadgeText), "All-in-One Suite for Windows 10 & Windows 11 (x64)");
    public string AboutDescription => T(nameof(AboutDescription),
        "Gamer CP (Gamer Control Panel) brings together a lightweight, fluid Windows 10/11 suite: real-time hardware monitoring & rig specs with a customizable floating FPS overlay, grouped & conditional process blocking, Windows Firewall Blocker, full Startup & Task Scheduler Manager, Services Optimizer, Hosts Manager, and native zero-injection Windows visual mods.");
    public string AboutCreditsLine => T(nameof(AboutCreditsLine),
        "Built by Irving Ngr with feature inspiration from Win Task Blocker, PulseMonitor (VaultSoft), FirewallBlocker (prince-jacob), Easy Service Optimizer (Sordum) / Black Viper, and community Windhawk mods.");
    public string AboutDisclaimer => T(nameof(AboutDisclaimer),
        "Disclaimer: Provided \"as is\" without warranty. All Windows mods operate natively without DLL injection for maximum anti-cheat & Windows Defender safety.");
    public string CraftedByPrefix => T(nameof(CraftedByPrefix), "Crafted by");
    public string CardVersionHeader => T(nameof(CardVersionHeader), "VERSION");
    public string CardVersionTitle => "v1.1.28";
    public string CardVersionDesc => T(nameof(CardVersionDesc), ".NET 8 WPF ReadyToRun + Native Win32/DWM/ETW/SMTC");
    public string CardAuthorHeader => T(nameof(CardAuthorHeader), "DEVELOPER");
    public string CardAuthorDesc => T(nameof(CardAuthorDesc), "Support ongoing development & new features on Ko-fi");
    public string CheckUpdatesBtn => T(nameof(CheckUpdatesBtn), "🔄 Check for Updates");

    // Optional CPU MSR Driver Hint
    public string CpuPawnIoBannerTitle => T(nameof(CpuPawnIoBannerTitle),
        "Direct CPU Package Thermal Sensor (MSR) not active");
    public string CpuPawnIoBannerDesc => T(nameof(CpuPawnIoBannerDesc),
        "Your BIOS does not expose standard Windows ACPI thermal zones. Install the official Microsoft-signed PawnIO driver (free, open-source & Defender-safe, used by LibreHardwareMonitor & FanControl) to unlock exact CPU package temps & per-core clocks.");
    public string CpuPawnIoInstallBtn => T(nameof(CpuPawnIoInstallBtn), "⬇ Install PawnIO");

    // Keyboard Shortcuts & Quick Actions
    public string ShortcutsSectionHeader => T(nameof(ShortcutsSectionHeader), "KEYBOARD SHORTCUTS & QUICK ACTIONS");
    public string ShortcutToggleOverlay => T(nameof(ShortcutToggleOverlay),
        "Toggle Floating FPS Overlay (global hotkey — works anywhere & in-game)");
    public string ShortcutHeaderRightClick => T(nameof(ShortcutHeaderRightClick),
        "Jump directly to Media Controls, FPS Overlay, or Blocked Tasks settings");
    public string ShortcutOverlayDblClick => T(nameof(ShortcutOverlayDblClick),
        "Quickly hide the Floating FPS Overlay (when unlocked)");
    public string ShortcutQuickAdd => T(nameof(ShortcutQuickAdd),
        "Confirm or clear predictive process search in Blocked Tasks");

    // System Tray
    public string TrayOpenText => T(nameof(TrayOpenText), "Open Gamer CP");
    public string TrayCheckUpdates => T(nameof(TrayCheckUpdates), "Check for Updates...");
    public string TrayExitText => T(nameof(TrayExitText), "Exit Gamer CP");
    public string TrayBlockerToggle => T(nameof(TrayBlockerToggle), "Process Blocker");
    public string TrayOverlayToggle => T(nameof(TrayOverlayToggle), "Floating FPS Overlay");
    public string TrayOverlayLock => T(nameof(TrayOverlayLock), "Lock Overlay (Click-Through)");
    public string TrayIslandLock => T(nameof(TrayIslandLock), "Lock Media Controls (Click-Through)");
    public string TrayModsMenu => T(nameof(TrayModsMenu), "Windows Mods");
    public string TrayNavMenu => T(nameof(TrayNavMenu), "Quick Jump...");
    public string TrayActiveModsSuffix => T(nameof(TrayActiveModsSuffix), "active");
    public string TrayUpdateAvailable => T(nameof(TrayUpdateAvailable), "Update Available");
    public string TrayBlockerOn => T(nameof(TrayBlockerOn), "BLOCKER ON");
    public string TrayBlockerOff => T(nameof(TrayBlockerOff), "BLOCKER OFF");

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
