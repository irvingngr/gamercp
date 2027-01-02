using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using GamerCP.Models;
using GamerCP.Services;
using GamerCP.Services.Mods;
using GamerCP.Windows;
using Forms = System.Windows.Forms;

namespace GamerCP;

public partial class MainWindow : Window
{
    private const string KofiUrl = "https://ko-fi.com/irvingngr";
    private const string GithubRepoUrl = "https://github.com/irvingngr/gamercp";

    // Global Hotkey Win32 (Ctrl+Shift+M -> Toggle FPS Overlay) + live Windows accent sync
    private const int WM_HOTKEY = 0x0312;
    private const int WM_DWMCOLORIZATIONCOLORCHANGED = 0x0320;
    private const int HOTKEY_TOGGLE_OVERLAY = 9001;
    private const uint MOD_CONTROL = 0x0002;
    private const uint MOD_SHIFT = 0x0004;
    private const uint VK_M = 0x4D;

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    // Core Services
    private readonly ConfigService _configService = new();
    private readonly StartupManagerService _startupService = new();
    private readonly HostsFileService _hostsService = new();
    private readonly FirewallService _firewallService = new();
    private readonly HardwareMonitorService _hwMonitor = new();
    private readonly DeviceBatteryMonitorService _batteryMonitor = new();
    private readonly ProcessBlockerEngine _engine;
    private readonly LocalizationService _loc = LocalizationService.Instance;

    // 4 Native Zero-Injection Windows Mods + Floating FPS Overlay + Custom WPF System Tray Flyouts
    private readonly TranslucentWindowsMod _translucentMod = new();
    private readonly TaskbarHoverFadeMod _taskbarHoverMod = new();
    private readonly FpsOverlayWindow _fpsOverlay = new();
    private readonly MediaIslandWindow _mediaIsland = new();
    private readonly GamerDockWindow _gamerDock = new();
    private readonly TrayHoverPopupWindow _trayHoverPopup = new();
    private readonly TrayContextMenuWindow _trayContextMenu = new();
    private WindowsIconsExplorerWindow? _iconsExplorerWindow;

    private readonly bool _isWindowsStartupLaunch;
    private SplashScreen? _splash;

    // Observable Data Collections
    private readonly ObservableCollection<TaskGroup> _taskGroups = new();
    private readonly ObservableCollection<BlockedTaskItem> _ungroupedTasks = new();
    private readonly ObservableCollection<FirewallExeItem> _firewallItems = new();
    private readonly ObservableCollection<StartupEntry> _startupEntries = new();
    private readonly ObservableCollection<HostEntryItem> _hostEntries = new();
    private readonly ObservableCollection<string> _translucentBypassApps = new();
    private List<ActiveProcessInfo> _cachedActiveProcesses = new();

    private ICollectionView? _taskGroupsView;
    private ICollectionView? _ungroupedTasksView;
    private ICollectionView? _firewallItemsView;
    private ICollectionView? _startupEntriesView;
    private ICollectionView? _hostEntriesView;

    private AppPersistedState _state = new();
    private bool _isInitializing = true;
    private bool _isReallyClosing;
    private byte _pendingAcrylicAlpha = 102;
    private uint _pendingAcrylicTintBgr = 0x56260E;
    private bool _pendingLiquidGlassMode;
    private HwndSource? _hwndSource;

    // Rule Editor modal context
    private TaskGroup? _editingGroup;
    private BlockedTaskItem? _editingSingleTask;
    private string? _modalPreferredGroupId;

    // Expanded System Tray controls (custom WPF hover popup + dark rounded context menu)
    private Forms.NotifyIcon? _trayIcon;
    private DispatcherTimer? _trayHoverTimer;
    private DateTime _lastTrayMouseMoveUtc = DateTime.MinValue;
    private DateTime _trayHoverEnterUtc = DateTime.MinValue;
    private System.Drawing.Point _lastTrayCursorPx;

    // Self-updater, Firewall count & CPU MSR driver state
    private UpdateCheckResult? _availableUpdate;
    private bool _isUpdating;
    private bool _pawnIoInstalled = HardwareMonitorService.IsPawnIoInstalled();
    private HardwareSnapshot? _lastHwSnap;
    private int _firewallBlockedCount;
    private bool _fwShowingFolderScan;
    private bool _fwIsLoading;

    public MainWindow(bool isWindowsStartupLaunch = false, SplashScreen? splash = null)
    {
        _isWindowsStartupLaunch = isWindowsStartupLaunch;
        _splash = splash;

        // Pre-load saved state BEFORE InitializeComponent so SourceInitialized applies the exact saved Crystal Opacity on first frame!
        _state = _configService.LoadState();
        _loc.CurrentLanguage = _state.Preferences.Language;

        InitializeComponent();

        _engine = new ProcessBlockerEngine(_configService.LogFilePath);
        _engine.ProcessBlocked += OnProcessBlocked;
        _engine.CountsChanged += OnEngineCountsChanged;
        _loc.LanguageChanged += OnLanguageChanged;

        _hwMonitor.MetricsUpdated += OnHardwareMetricsUpdated;
        _batteryMonitor.BatteriesUpdated += batteries => Dispatcher.BeginInvoke(() =>
        {
            if (_trayHoverPopup.IsVisible)
            {
                RefreshTrayHoverPopupData(_lastHwSnap);
                _trayHoverPopup.ShowNearCursor(_lastTrayCursorPx);
            }
            if (_trayContextMenu.IsVisible)
                _trayContextMenu.UpdateLiveBatteries(batteries, _lastHwSnap);
        });
        _hwMonitor.AlertTriggered += msg => Dispatcher.InvokeAsync(() =>
        {
            string prefix = _loc.IsSpanish ? "[Alerta]" : "[Alert]";
            LogActivity($"{prefix} {msg}");
            if (_state.Preferences.ShowNotificationWhenBlocked)
                _trayIcon?.ShowBalloonTip(2500, "Gamer CP", msg, Forms.ToolTipIcon.Warning);
        });

        _fpsOverlay.PositionChanged += (_, _) => SaveAllConfig();
        _fpsOverlay.HiddenByDoubleClick += () =>
        {
            _state.Preferences.Overlay.Enabled = false;
            SyncOverlayControlsFromPrefs();
            SaveAllConfig();
        };

        _mediaIsland.PositionChanged += (_, _) => SaveAllConfig();
        _mediaIsland.OpenSettingsRequested += () => Dispatcher.Invoke(() =>
        {
            BringToFrontFromSecondInstance();
            NavWindowsMods.IsChecked = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => ModIslandMediaCard?.BringIntoView());
        });
        _gamerDock.PositionChanged += (_, _) => SaveAllConfig();

        // Apply Acrylic Blur right at SourceInitialized, re-apply on ContentRendered (ApplicationIdle) & IsVisibleChanged
        SourceInitialized += MainWindow_SourceInitialized;
        ContentRendered += MainWindow_ContentRendered;
        IsVisibleChanged += MainWindow_IsVisibleChanged;

        if (_isWindowsStartupLaunch && _state.Preferences.StartMinimizedOnWindowsStartup)
        {
            ShowInTaskbar = false;
            WindowState = WindowState.Minimized;
        }
    }

    private void MainWindow_SourceInitialized(object? sender, EventArgs e)
    {
        ApplyCrystalThemeAndOpacity(_state.Preferences.AccentTheme, _state.Preferences.GlassOpacity, saveNow: false);

        // Hook WndProc for global Ctrl+Shift+M FPS overlay hotkey
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            _hwndSource = HwndSource.FromHwnd(hwnd);
            _hwndSource?.AddHook(WndProcHook);
            if (_state.Preferences.Overlay.HotkeyEnabled)
                RegisterHotKey(hwnd, HOTKEY_TOGGLE_OVERLAY, MOD_CONTROL | MOD_SHIFT, VK_M);
        }
    }

    private IntPtr WndProcHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == HOTKEY_TOGGLE_OVERLAY)
        {
            ToggleFpsOverlay();
            handled = true;
        }
        else if (msg == WM_DWMCOLORIZATIONCOLORCHANGED &&
                 string.Equals(_state.Preferences.AccentTheme, "WindowsAccent", StringComparison.OrdinalIgnoreCase))
        {
            Dispatcher.InvokeAsync(() =>
                ApplyCrystalThemeAndOpacity("WindowsAccent", _state.Preferences.GlassOpacity, saveNow: false));
        }
        return IntPtr.Zero;
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        _isInitializing = true;

        UpdateFlagVisual();

        // Populate TaskGroups & UngroupedTasks
        _taskGroups.Clear();
        foreach (var g in _state.TaskGroups)
            _taskGroups.Add(g);

        _ungroupedTasks.Clear();
        foreach (var t in _state.UngroupedTasks)
            _ungroupedTasks.Add(t);

        // Resolve native icons asynchronously for zero cold-boot delay
        var allTasks = _taskGroups.SelectMany(g => g.Tasks).Concat(_ungroupedTasks);
        IconExtractorService.ResolveIconsInBackgroundAsync(allTasks, Dispatcher);

        // Setup CollectionViews
        _taskGroupsView = CollectionViewSource.GetDefaultView(_taskGroups);
        _taskGroupsView.Filter = FilterTaskGroup;
        TaskGroupsItemsControl.ItemsSource = _taskGroupsView;

        _ungroupedTasksView = CollectionViewSource.GetDefaultView(_ungroupedTasks);
        _ungroupedTasksView.Filter = FilterUngroupedTask;
        UngroupedTasksItemsControl.ItemsSource = _ungroupedTasksView;

        _firewallItemsView = CollectionViewSource.GetDefaultView(_firewallItems);
        _firewallItemsView.Filter = FilterFirewallItem;
        FirewallItemsListBox.ItemsSource = _firewallItemsView;

        _startupEntriesView = CollectionViewSource.GetDefaultView(_startupEntries);
        _startupEntriesView.Filter = FilterStartupEntry;
        StartupItemsListBox.ItemsSource = _startupEntriesView;
        _ = Dispatcher.InvokeAsync(RefreshStartupEntriesList, DispatcherPriority.Background);

        _hostEntriesView = CollectionViewSource.GetDefaultView(_hostEntries);
        _hostEntriesView.Filter = FilterHostEntry;
        HostsEntriesListBox.ItemsSource = _hostEntriesView;
        _ = Dispatcher.InvokeAsync(RefreshHostsEntriesList, DispatcherPriority.Background);

        // Bind Preferences, Overlay, Mods, Language Selector, and Services Optimizer UI
        InitializeLanguageSelector();
        BindPreferencesToUi();
        WirePreferenceDirtyTracking();
        SyncOverlayControlsFromPrefs();
        SyncModsControlsFromPrefs();
        ApplyDashboardWidgetVisibility();
        InitializeServicesOptimizerUi();
        PreviewKeyDown += MainWindow_PreviewKeyDown;

        // Apply Crystal Theme & Opacity (ensures slider & DWM blur match immediately on first open)
        ApplyCrystalThemeAndOpacity(_state.Preferences.AccentTheme, _state.Preferences.GlassOpacity, saveNow: false);

        SetupSystemTray();

        if (_state.Preferences.LaunchAtWindowsStartup)
            StartupManagerService.SetSelfStartup(true, _state.Preferences.StartMinimizedOnWindowsStartup);

        // Start Process Blocker Engine
        _engine.Configure(_taskGroups, _ungroupedTasks, _state.Preferences);
        if (_state.Preferences.StartMonitoringOnAppStart)
            _engine.Start();

        // Start Hardware Monitor + ETW FPS Engine + Connected Device Battery Monitor
        _hwMonitor.Configure(_state.Preferences);
        _hwMonitor.Start();
        _batteryMonitor.Start();

        // Restore FPS Overlay & Active Windows Mods
        _fpsOverlay.ApplySettings(_state.Preferences.Overlay);
        if (_state.Preferences.Overlay.Enabled)
            _fpsOverlay.Show();

        ApplyAllWindowsModsState();

        // Pre-warm active processes snapshot and My Rig WMI specs in background
        _ = Task.Run(() => _cachedActiveProcesses = ProcessBlockerEngine.GetActiveProcessesSnapshot());
        _ = LoadMyRigAsync();

        _isInitializing = false;
        UpdateEngineStatusUi();
        UpdateOverlayStatusUi();
        UpdateIslandStatusUi();
        UpdateTrayCheckStates();

        int totalTaskBlocks = _taskGroups.SelectMany(g => g.Tasks).Sum(t => t.BlockedCount) + _ungroupedTasks.Sum(t => t.BlockedCount);
        LogActivity(_loc.IsSpanish
            ? $"[Sistema] Gamer CP v1.1.28 iniciado ({_taskGroups.Count} grupos, {_ungroupedTasks.Count} tareas individuales, {totalTaskBlocks} bloqueos de tareas)."
            : $"[System] Gamer CP v1.1.28 started ({_taskGroups.Count} groups, {_ungroupedTasks.Count} individual tasks, {totalTaskBlocks} task blocks).");

        _ = LoadBlockedFirewallExecutablesAsync(logToFeed: true, forceReplaceList: true);

        // Silent background check for newer GitHub releases (non-blocking)
        _ = Task.Run(async () =>
        {
            await Task.Delay(4000);
            await Dispatcher.InvokeAsync(() => _ = CheckForUpdatesAsync(userInitiated: false));
        });
    }

    private void MainWindow_ContentRendered(object? sender, EventArgs e)
    {
        ContentRendered -= MainWindow_ContentRendered;

        bool startMinimized = _isWindowsStartupLaunch && _state.Preferences.StartMinimizedOnWindowsStartup;
        if (startMinimized)
        {
            WindowState = WindowState.Minimized;
            ShowInTaskbar = false;
            Hide();
        }
        else
        {
            ShowInTaskbar = true;
            // Re-commit DWM Acrylic Blur after WPF completes initial layered composition pass (permanently fixes first-launch opacity bug)
            Dispatcher.InvokeAsync(
                () => AcrylicWindowHelper.EnableAcrylicBlur(this, _pendingAcrylicAlpha, _pendingAcrylicTintBgr, _pendingLiquidGlassMode),
                DispatcherPriority.ApplicationIdle);
        }

        try
        {
            _splash?.Close(TimeSpan.FromMilliseconds(180));
            _splash = null;
        }
        catch { }
    }

    private void MainWindow_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsVisible)
        {
            Dispatcher.InvokeAsync(
                () => AcrylicWindowHelper.EnableAcrylicBlur(this, _pendingAcrylicAlpha, _pendingAcrylicTintBgr, _pendingLiquidGlassMode),
                DispatcherPriority.Render);
        }
    }

    public void BringToFrontFromSecondInstance()
    {
        ShowInTaskbar = true;
        Show();
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        AcrylicWindowHelper.EnableAcrylicBlur(this, _pendingAcrylicAlpha, _pendingAcrylicTintBgr, _pendingLiquidGlassMode);
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    // ==================== NAVIGATION & SEARCH ====================

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (ViewMonitor == null) return;

        ViewMonitor.Visibility = NavMonitor.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        ViewBlockedTasks.Visibility = NavBlockedTasks.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        ViewFirewall.Visibility = NavFirewall.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        ViewWindowsMods.Visibility = NavWindowsMods.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        ViewStartup.Visibility = NavStartup.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        ViewServicesOptimizer.Visibility = NavServicesOptimizer.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        ViewHosts.Visibility = NavHosts.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        ViewPreferences.Visibility = NavPreferences.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        ViewAbout.Visibility = NavAbout.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

        UpdateSearchBarVisibilityAndPlaceholder();

        if (NavFirewall.IsChecked == true && !_fwShowingFolderScan)
            _ = LoadBlockedFirewallExecutablesAsync(logToFeed: false, forceReplaceList: true);
    }

    private MyRigInfo? _cachedRigInfo;

    private void MonSubTab_Checked(object sender, RoutedEventArgs e)
    {
        if (SubViewDashboard == null) return;
        SubViewDashboard.Visibility = MonTabDashboard.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        SubViewCpu.Visibility = MonTabCpu.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        SubViewMemory.Visibility = MonTabMemory.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        SubViewGpu.Visibility = MonTabGpu.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        SubViewStorage.Visibility = MonTabStorage.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        SubViewMyRig.Visibility = MonTabMyRig.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        SubViewOverlay.Visibility = MonTabOverlay.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

        if (MonTabMyRig.IsChecked == true && _cachedRigInfo == null)
            _ = LoadMyRigAsync();
    }

    private async Task LoadMyRigAsync()
    {
        try
        {
            var rig = await RigInventoryService.CollectRigInfoAsync();
            _cachedRigInfo = rig;
            await Dispatcher.InvokeAsync(() =>
            {
                RigHeaderTitleText.Text = $"{rig.ComputerName} — Hardware Inventory";
                RigOsSummaryText.Text = $"{rig.OsName} · {rig.OsBuild} · {rig.OsArchitecture}";
                RigCpuNameText.Text = rig.CpuName;
                RigCpuDetailsText.Text = rig.CpuDetails;
                RigMoboNameText.Text = $"{rig.MotherboardVendor} {rig.MotherboardModel}".Trim();
                RigBiosText.Text = string.IsNullOrWhiteSpace(rig.BiosInfo) ? "BIOS: —" : $"BIOS: {rig.BiosInfo}";
                RigGpusList.ItemsSource = rig.Gpus;
                RigRamTotalText.Text = rig.TotalRamSummary;
                RigRamList.ItemsSource = rig.RamModules;
                RigStorageList.ItemsSource = rig.StorageDrives;
                RigNetworkText.Text = rig.NetworkAdapters.Count > 0
                    ? "Network: " + string.Join(" · ", rig.NetworkAdapters)
                    : "Network: —";
                RigAudioText.Text = rig.AudioDevices.Count > 0
                    ? "Audio: " + string.Join(" · ", rig.AudioDevices)
                    : "Audio: —";

                // Update compact Left Sidebar MY RIG card
                SideRigCpuText.Text = rig.SidebarCpu;
                SideRigCpuText.ToolTip = rig.SidebarCpuTooltip;
                SideRigGpuText.Text = rig.SidebarGpu;
                SideRigGpuText.ToolTip = rig.SidebarGpuTooltip;
                SideRigRamText.Text = rig.SidebarRam;
                SideRigRamText.ToolTip = rig.SidebarRamTooltip;
                SideRigStorageText.Text = rig.SidebarStorage;
                SideRigStorageText.ToolTip = rig.SidebarStorageTooltip;
            });
        }
        catch { }
    }

    private void SidebarRigCard_Click(object sender, MouseButtonEventArgs e)
    {
        NavMonitor.IsChecked = true;
        MonTabMyRig.IsChecked = true;
        if (_cachedRigInfo == null)
            _ = LoadMyRigAsync();
    }

    private void RefreshMyRig_Click(object sender, RoutedEventArgs e)
    {
        SetStatus(_loc.IsSpanish ? "Detectando componentes del equipo..." : "Scanning system hardware components...");
        _ = LoadMyRigAsync();
    }

    private void CopyMyRig_Click(object sender, RoutedEventArgs e)
    {
        if (_cachedRigInfo == null) return;
        try
        {
            System.Windows.Clipboard.SetText(RigInventoryService.FormatSpecsText(_cachedRigInfo));
            SetStatus(_loc.IsSpanish ? "Especificaciones copiadas al portapapeles." : "Rig specs copied to clipboard.");
        }
        catch { }
    }

    private void UpdateSearchBarVisibilityAndPlaceholder()
    {
        if (GlobalSearchContainer == null) return;

        if (NavBlockedTasks.IsChecked == true)
        {
            GlobalSearchContainer.Visibility = Visibility.Visible;
            GlobalSearchPlaceholder.Text = _loc.SearchPlaceholderBlocked;
        }
        else if (NavFirewall.IsChecked == true)
        {
            GlobalSearchContainer.Visibility = Visibility.Visible;
            GlobalSearchPlaceholder.Text = _loc.SearchPlaceholderFirewall;
        }
        else if (NavStartup.IsChecked == true)
        {
            GlobalSearchContainer.Visibility = Visibility.Visible;
            GlobalSearchPlaceholder.Text = _loc.SearchPlaceholderStartup;
        }
        else if (NavServicesOptimizer.IsChecked == true)
        {
            GlobalSearchContainer.Visibility = Visibility.Visible;
            GlobalSearchPlaceholder.Text = _loc.SearchPlaceholderServices;
        }
        else if (NavHosts.IsChecked == true)
        {
            GlobalSearchContainer.Visibility = Visibility.Visible;
            GlobalSearchPlaceholder.Text = _loc.SearchPlaceholderHosts;
        }
        else
        {
            GlobalSearchContainer.Visibility = Visibility.Collapsed;
        }
    }

    private void GlobalSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        bool hasText = !string.IsNullOrEmpty(GlobalSearchBox.Text);
        GlobalSearchPlaceholder.Visibility = hasText ? Visibility.Collapsed : Visibility.Visible;
        ClearGlobalSearchBtn.Visibility = hasText ? Visibility.Visible : Visibility.Collapsed;

        _taskGroupsView?.Refresh();
        _ungroupedTasksView?.Refresh();
        _firewallItemsView?.Refresh();
        _startupEntriesView?.Refresh();
        _serviceItemsView?.Refresh();
        UpdateServicesSummaryBar();
        _hostEntriesView?.Refresh();
    }

    private void ClearGlobalSearchBtn_Click(object sender, RoutedEventArgs e) => GlobalSearchBox.Text = string.Empty;

    private bool FilterTaskGroup(object obj)
    {
        if (obj is not TaskGroup g) return false;
        string q = GlobalSearchBox?.Text?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(q)) return true;
        return g.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
               g.AnchorProcesses.Any(a => a.Contains(q, StringComparison.OrdinalIgnoreCase)) ||
               g.Tasks.Any(t => t.ProcessName.Contains(q, StringComparison.OrdinalIgnoreCase) || t.Description.Contains(q, StringComparison.OrdinalIgnoreCase));
    }

    private bool FilterUngroupedTask(object obj)
    {
        if (obj is not BlockedTaskItem t) return false;
        string q = GlobalSearchBox?.Text?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(q)) return true;
        return t.ProcessName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
               t.Description.Contains(q, StringComparison.OrdinalIgnoreCase) ||
               t.AnchorProcessesRaw.Contains(q, StringComparison.OrdinalIgnoreCase);
    }

    private bool _fwShowSelectedOnly;

    private bool FilterFirewallItem(object obj)
    {
        if (obj is not FirewallExeItem f) return false;
        if (_fwShowSelectedOnly && !f.IsSelected) return false;
        foreach (var q in new[] { GlobalSearchBox?.Text?.Trim(), FwFilterBox?.Text?.Trim() })
        {
            if (string.IsNullOrEmpty(q)) continue;
            if (!f.FileName.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !f.FullPath.Contains(q, StringComparison.OrdinalIgnoreCase))
                return false;
        }
        return true;
    }

    private void FwFilterBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        bool empty = string.IsNullOrEmpty(FwFilterBox.Text);
        if (FwFilterPlaceholder != null)
            FwFilterPlaceholder.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        if (FwClearFilterBtn != null)
            FwClearFilterBtn.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
        _firewallItemsView?.Refresh();
    }

    private void FwClearFilterBtn_Click(object sender, RoutedEventArgs e)
    {
        FwFilterBox.Text = string.Empty;
        FwFilterBox.Focus();
    }

    private bool FilterStartupEntry(object obj)
    {
        if (obj is not StartupEntry s) return false;
        string q = GlobalSearchBox?.Text?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(q)) return true;
        return s.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
               s.Command.Contains(q, StringComparison.OrdinalIgnoreCase) ||
               s.SourceLocation.Contains(q, StringComparison.OrdinalIgnoreCase) ||
               s.PackageFamilyName.Contains(q, StringComparison.OrdinalIgnoreCase);
    }

    private bool FilterHostEntry(object obj)
    {
        if (obj is not HostEntryItem h) return false;
        string q = GlobalSearchBox?.Text?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(q)) return true;
        return h.Domain.Contains(q, StringComparison.OrdinalIgnoreCase) ||
               h.IpAddress.Contains(q, StringComparison.OrdinalIgnoreCase) ||
               h.Comment.Contains(q, StringComparison.OrdinalIgnoreCase);
    }

    // ==================== HARDWARE MONITOR UI & FLOATING FPS OVERLAY ====================

    private void OnHardwareMetricsUpdated(HardwareSnapshot m)
    {
        Dispatcher.InvokeAsync(() =>
        {
            // Update floating FPS Overlay
            _fpsOverlay.UpdateMetrics(m);

            // Sidebar & Status Bar live telemetry
            string fpsShort = m.Fps >= 1 ? $"{m.Fps:F0}" : "—";
            SideCpuGpuText.Text = $"{m.CpuLoadPercent:F0}% · {m.GpuLoadPercent:F0}%";
            SideRamFpsText.Text = $"{m.RamPercent:F0}% · {fpsShort} FPS";
            StatusBarTelemetryText.Text = $"CPU {m.CpuLoadPercent:F0}% · GPU {m.GpuLoadPercent:F0}% · RAM {m.RamPercent:F0}% ({m.RamUsedGb:F1}/{m.RamTotalGb:F0} GB) · FPS {fpsShort}";

            _lastHwSnap = m;
            if (_trayHoverPopup.IsVisible)
                RefreshTrayHoverPopupData(m);
            if (_trayContextMenu.IsVisible)
                _trayContextMenu.UpdateLiveTelemetry(m);

            // Dashboard KPIs
            DashCpuPctText.Text = $"{m.CpuLoadPercent:F0}%";
            DashCpuBar.Value = m.CpuLoadPercent;
            DashCpuTempText.Text = m.CpuTempC.HasValue ? $"{m.CpuTempC:F0}°C" : "—°C";
            DashCpuSubText.Text = m.CpuClockMhz > 0 ? $"{m.CpuClockMhz:F0} MHz · {m.CpuName}" : m.CpuName;

            DashGpuPctText.Text = $"{m.GpuLoadPercent:F0}%";
            DashGpuBar.Value = m.GpuLoadPercent;
            DashGpuTempText.Text = m.GpuTempC.HasValue ? $"{m.GpuTempC:F0}°C" : "—°C";
            DashGpuSubText.Text = m.GpuVramTotalGb > 0
                ? $"VRAM {m.GpuVramUsedGb:F1} / {m.GpuVramTotalGb:F0} GB"
                : m.GpuName;

            DashRamPctText.Text = $"{m.RamPercent:F0}%";
            DashRamBar.Value = m.RamPercent;
            DashRamTotalText.Text = $"{m.RamTotalGb:F0} GB";
            DashRamSubText.Text = $"{m.RamUsedGb:F1} / {m.RamTotalGb:F1} GB";

            DashFpsText.Text = fpsShort;
            DashFrameTimeText.Text = m.FrameTimeMs > 0.1 ? $"{m.FrameTimeMs:F1} ms" : "— ms";
            DashFpsLowText.Text = m.FpsOnePercentLow >= 1 ? $"1% Low: {m.FpsOnePercentLow:F0} FPS" : "1% Low: —";
            DashFgProcText.Text = string.IsNullOrWhiteSpace(m.ActiveForegroundProcess) ? "ETW Zero-Injection" : m.ActiveForegroundProcess;

            DashUptimeText.Text = $"Uptime: {(int)m.Uptime.TotalHours:D2}:{m.Uptime.Minutes:D2}:{m.Uptime.Seconds:D2}";
            DashDiskIoText.Text = $"Read: {m.DiskReadMbPerSec:F1} MB/s · Write: {m.DiskWriteMbPerSec:F1} MB/s";
            DashDrivesList.ItemsSource = m.Drives;

            // Detailed CPU / Memory / GPU / Storage Sub-Views
            CpuModelText.Text = m.CpuName;
            CpuSpecsText.Text = $"{m.PhysicalCores} Cores / {m.LogicalCores} Threads · {(m.CpuClockMhz > 0 ? $"{m.CpuClockMhz:F0} MHz" : "Live")}";
            CpuBigLoadText.Text = $"{m.CpuLoadPercent:F0}%";
            CpuBigTempText.Text = m.CpuTempC.HasValue ? $"{m.CpuTempC:F0}°C" : "—°C";
            if (CpuPawnIoBanner != null)
                CpuPawnIoBanner.Visibility = (!m.CpuTempC.HasValue && !_pawnIoInstalled) ? Visibility.Visible : Visibility.Collapsed;
            CpuCoresItemsControl.ItemsSource = m.Cores;

            MemBigSummaryText.Text = $"{m.RamUsedGb:F1} / {m.RamTotalGb:F1} GB ({m.RamPercent:F0}%)";
            MemBigBar.Value = m.RamPercent;
            MemUsedCardText.Text = $"{m.RamUsedGb:F1} GB";
            MemAvailCardText.Text = $"{m.RamAvailableGb:F1} GB";
            MemTotalCardText.Text = $"{m.RamTotalGb:F1} GB";

            GpuModelText.Text = m.GpuName;
            GpuDetailLoadText.Text = $"{m.GpuLoadPercent:F0}%";
            GpuDetailTempText.Text = m.GpuTempC.HasValue ? $"{m.GpuTempC:F0}°C" : "—°C";
            GpuDetailClockText.Text = m.GpuClockMhz > 0 ? $"{m.GpuClockMhz:F0} MHz" : "—";
            GpuDetailVramText.Text = m.GpuVramTotalGb > 0 ? $"{m.GpuVramUsedGb:F1} / {m.GpuVramTotalGb:F0} GB" : "N/A";
            GpuDetailVramBar.Value = m.GpuVramPercent;

            StorageReadText.Text = $"{m.DiskReadMbPerSec:F1} MB/s";
            StorageWriteText.Text = $"{m.DiskWriteMbPerSec:F1} MB/s";
            StorageDrivesList.ItemsSource = m.Drives;

            RenderHistoryChart();
        }, DispatcherPriority.Background);
    }

    private void DashHistoryCanvas_SizeChanged(object sender, SizeChangedEventArgs e) => RenderHistoryChart();

    private void RenderHistoryChart()
    {
        if (DashHistoryCanvas == null || DashHistoryCanvas.ActualWidth < 20 || DashHistoryCanvas.ActualHeight < 20)
            return;

        double w = DashHistoryCanvas.ActualWidth;
        double h = DashHistoryCanvas.ActualHeight;

        PointCollection BuildPoints(List<double> values)
        {
            var pts = new PointCollection();
            if (values.Count < 2) return pts;
            double stepX = w / Math.Max(1, values.Count - 1);
            for (int i = 0; i < values.Count; i++)
            {
                double x = i * stepX;
                double pct = Math.Clamp(values[i], 0, 100);
                double y = h - (pct / 100.0) * (h - 10) - 5;
                pts.Add(new System.Windows.Point(x, y));
            }
            return pts;
        }

        lock (_hwMonitor.CpuHistory)
        {
            DashCpuLine.Points = BuildPoints(_hwMonitor.CpuHistory);
            DashGpuLine.Points = BuildPoints(_hwMonitor.GpuHistory);
            DashRamLine.Points = BuildPoints(_hwMonitor.RamHistory);
        }

        if (_dashHistoryHoverPos is System.Windows.Point hoverPos)
            UpdateDashHistoryHover(hoverPos);
    }

    private System.Windows.Point? _dashHistoryHoverPos;

    private void DashHistoryCanvas_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        var pos = e.GetPosition(DashHistoryCanvas);
        _dashHistoryHoverPos = pos;
        UpdateDashHistoryHover(pos);
    }

    private void DashHistoryCanvas_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _dashHistoryHoverPos = null;
        DashHistoryCrosshair.Visibility = Visibility.Collapsed;
        DashCpuDot.Visibility = Visibility.Collapsed;
        DashGpuDot.Visibility = Visibility.Collapsed;
        DashRamDot.Visibility = Visibility.Collapsed;
        DashHistoryTooltip.Visibility = Visibility.Collapsed;
    }

    private void UpdateDashHistoryHover(System.Windows.Point pos)
    {
        double w = DashHistoryCanvas.ActualWidth;
        double h = DashHistoryCanvas.ActualHeight;
        if (w < 20 || h < 20) return;

        int count, idx;
        double cpu, gpu, ram;
        lock (_hwMonitor.CpuHistory)
        {
            count = _hwMonitor.CpuHistory.Count;
            if (count < 2)
            {
                DashHistoryCrosshair.Visibility = Visibility.Collapsed;
                DashCpuDot.Visibility = Visibility.Collapsed;
                DashGpuDot.Visibility = Visibility.Collapsed;
                DashRamDot.Visibility = Visibility.Collapsed;
                DashHistoryTooltip.Visibility = Visibility.Collapsed;
                return;
            }
            double ratio = Math.Clamp(pos.X / w, 0, 1);
            idx = (int)Math.Round(ratio * (count - 1));
            cpu = Math.Clamp(_hwMonitor.CpuHistory[idx], 0, 100);
            gpu = idx < _hwMonitor.GpuHistory.Count ? Math.Clamp(_hwMonitor.GpuHistory[idx], 0, 100) : 0;
            ram = idx < _hwMonitor.RamHistory.Count ? Math.Clamp(_hwMonitor.RamHistory[idx], 0, 100) : 0;
        }

        double stepX = w / Math.Max(1, count - 1);
        double x = idx * stepX;
        double yCpu = h - (cpu / 100.0) * (h - 10) - 5;
        double yGpu = h - (gpu / 100.0) * (h - 10) - 5;
        double yRam = h - (ram / 100.0) * (h - 10) - 5;

        DashHistoryCrosshair.X1 = x;
        DashHistoryCrosshair.X2 = x;
        DashHistoryCrosshair.Y1 = 0;
        DashHistoryCrosshair.Y2 = h;
        DashHistoryCrosshair.Visibility = Visibility.Visible;

        Canvas.SetLeft(DashCpuDot, x - 4);
        Canvas.SetTop(DashCpuDot, yCpu - 4);
        DashCpuDot.Visibility = Visibility.Visible;

        Canvas.SetLeft(DashGpuDot, x - 4);
        Canvas.SetTop(DashGpuDot, yGpu - 4);
        DashGpuDot.Visibility = Visibility.Visible;

        Canvas.SetLeft(DashRamDot, x - 4);
        Canvas.SetTop(DashRamDot, yRam - 4);
        DashRamDot.Visibility = Visibility.Visible;

        int secondsAgo = (count - 1) - idx;
        DashHistoryTooltipTime.Text = secondsAgo == 0
            ? (_loc.IsSpanish ? "Ahora" : "Now")
            : (_loc.IsSpanish ? $"Hace {secondsAgo}s" : $"{secondsAgo}s ago");
        DashHistoryTooltipCpu.Text = $"CPU: {cpu:0.0}%";
        DashHistoryTooltipGpu.Text = $"GPU: {gpu:0.0}%";
        DashHistoryTooltipRam.Text = $"RAM: {ram:0.0}%";

        DashHistoryTooltip.Visibility = Visibility.Visible;
        DashHistoryTooltip.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        double tipW = DashHistoryTooltip.DesiredSize.Width;
        double tipH = DashHistoryTooltip.DesiredSize.Height;
        double tipX = x + 12 + tipW > w ? x - tipW - 12 : x + 12;
        double tipY = Math.Clamp(pos.Y - tipH / 2, 4, Math.Max(4, h - tipH - 4));
        Canvas.SetLeft(DashHistoryTooltip, Math.Max(4, tipX));
        Canvas.SetTop(DashHistoryTooltip, tipY);
    }

    private void ExportMonitorCsv_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            FileName = $"gamercp_stats_{DateTime.Now:yyyyMMdd_HHmmss}.csv",
            Filter = "CSV Files (*.csv)|*.csv"
        };
        if (dlg.ShowDialog() == true)
        {
            try
            {
                HardwareMonitorService.ExportSnapshotToCsv(_hwMonitor.LatestSnapshot, dlg.FileName);
                SetStatus(_loc.IsSpanish ? $"Estadísticas exportadas a {Path.GetFileName(dlg.FileName)}" : $"Stats exported to {Path.GetFileName(dlg.FileName)}");
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show(ex.Message, "Export CSV", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void HeaderIslandToggleBtn_Click(object sender, RoutedEventArgs e)
    {
        bool next = !_state.Preferences.Mods.IslandMediaEnabled;
        _state.Preferences.Mods.IslandMediaEnabled = next;
        bool prevInit = _isInitializing;
        _isInitializing = true;
        ModIslandMediaSwitch.IsChecked = next;
        _isInitializing = prevInit;

        if (next)
            _mediaIsland.StartMod(_state.Preferences.Mods, _state.Preferences.Mods.IslandClickThrough);
        else
            _mediaIsland.StopMod();

        UpdateIslandStatusUi();
        UpdateTrayCheckStates();
        SaveAllConfig();
    }

    private void HeaderIslandToggleBtn_RightClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        NavWindowsMods.IsChecked = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            ModIslandMediaCard?.BringIntoView();
        });
    }

    private void UpdateIslandStatusUi()
    {
        if (HeaderIslandDot == null) return;
        bool on = _state.Preferences.Mods.IslandMediaEnabled;
        HeaderIslandDot.Fill = new SolidColorBrush(on
            ? System.Windows.Media.Color.FromRgb(34, 197, 94)
            : System.Windows.Media.Color.FromRgb(148, 163, 184));
    }

    private void HeaderOverlayToggleBtn_Click(object sender, RoutedEventArgs e) => ToggleFpsOverlay();

    private void HeaderOverlayToggleBtn_RightClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        NavMonitor.IsChecked = true;
        MonTabOverlay.IsChecked = true;
    }

    private void ToggleFpsOverlay()
    {
        var ov = _state.Preferences.Overlay;
        ov.Enabled = !ov.Enabled;
        if (ov.Enabled)
        {
            _fpsOverlay.ApplySettings(ov);
            _fpsOverlay.Show();
            _fpsOverlay.UpdateMetrics(_hwMonitor.LatestSnapshot);
        }
        else
        {
            _fpsOverlay.Hide();
        }
        SyncOverlayControlsFromPrefs();
        UpdateOverlayStatusUi();
        UpdateTrayCheckStates();
        SaveAllConfig();
    }

    private void SyncOverlayControlsFromPrefs()
    {
        bool prevInit = _isInitializing;
        _isInitializing = true;
        var ov = _state.Preferences.Overlay;

        OverlayEnableSwitch.IsChecked = ov.Enabled;
        OverlayOpacitySlider.Value = Math.Clamp(ov.OpacityPercent, 10, 100);
        OverlayOpacityPctText.Text = $"{ov.OpacityPercent}%";
        OverlayClickThroughCheck.IsChecked = ov.ClickThrough;
        OverlayFontSizeSlider.Value = Math.Clamp(ov.FontSize, 10, 18);
        OverlayFontSizeText.Text = $"{ov.FontSize} pt";

        SelectComboByTag(OverlayLayoutCombo, ov.LayoutMode);
        SelectComboByTag(OverlayBgCombo, ov.BackgroundStyle);

        OvMetricFps.IsChecked = ov.ShowFps;
        OvMetricFrameTime.IsChecked = ov.ShowFrameTime;
        OvMetricCpu.IsChecked = ov.ShowCpu;
        OvMetricCpuTemp.IsChecked = ov.ShowCpuTemp;
        OvMetricGpu.IsChecked = ov.ShowGpu;
        OvMetricGpuTemp.IsChecked = ov.ShowGpuTemp;
        OvMetricVram.IsChecked = ov.ShowVram;
        OvMetricRam.IsChecked = ov.ShowRam;
        OvMetricDisk.IsChecked = ov.ShowDisk;
        OvMetricClock.IsChecked = ov.ShowClock;

        _isInitializing = prevInit;
        UpdateOverlayStatusUi();
    }

    private void UpdateOverlayStatusUi()
    {
        bool on = _state.Preferences.Overlay.Enabled;
        HeaderOverlayDot.Fill = new SolidColorBrush(on
            ? System.Windows.Media.Color.FromRgb(34, 197, 94)
            : System.Windows.Media.Color.FromRgb(148, 163, 184));
    }

    private void OverlayOpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (OverlayOpacityPctText == null) return;
        int pct = (int)Math.Round(e.NewValue);
        OverlayOpacityPctText.Text = $"{pct}%";
        if (_isInitializing) return;

        _state.Preferences.Overlay.OpacityPercent = pct;
        _fpsOverlay.ApplySettings(_state.Preferences.Overlay);
        SaveAllConfig();
    }

    private void OverlayFontSizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (OverlayFontSizeText == null) return;
        int sz = (int)Math.Round(e.NewValue);
        OverlayFontSizeText.Text = $"{sz} pt";
        if (_isInitializing) return;

        _state.Preferences.Overlay.FontSize = sz;
        _fpsOverlay.ApplySettings(_state.Preferences.Overlay);
        SaveAllConfig();
    }

    private void OverlayComboChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        ApplyOverlayUiToPrefsAndSave();
    }

    private void OverlaySettingChanged(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        ApplyOverlayUiToPrefsAndSave();
    }

    private void ApplyOverlayUiToPrefsAndSave()
    {
        var ov = _state.Preferences.Overlay;
        ov.Enabled = OverlayEnableSwitch.IsChecked == true;
        ov.ClickThrough = OverlayClickThroughCheck.IsChecked == true;
        ov.LayoutMode = GetSelectedComboTag(OverlayLayoutCombo, "Horizontal");
        ov.BackgroundStyle = GetSelectedComboTag(OverlayBgCombo, "Glass");
        ov.ShowFps = OvMetricFps.IsChecked == true;
        ov.ShowFrameTime = OvMetricFrameTime.IsChecked == true;
        ov.ShowCpu = OvMetricCpu.IsChecked == true;
        ov.ShowCpuTemp = OvMetricCpuTemp.IsChecked == true;
        ov.ShowGpu = OvMetricGpu.IsChecked == true;
        ov.ShowGpuTemp = OvMetricGpuTemp.IsChecked == true;
        ov.ShowVram = OvMetricVram.IsChecked == true;
        ov.ShowRam = OvMetricRam.IsChecked == true;
        ov.ShowDisk = OvMetricDisk.IsChecked == true;
        ov.ShowClock = OvMetricClock.IsChecked == true;

        _fpsOverlay.ApplySettings(ov);
        if (ov.Enabled)
        {
            _fpsOverlay.Show();
            _fpsOverlay.UpdateMetrics(_hwMonitor.LatestSnapshot);
        }
        else
        {
            _fpsOverlay.Hide();
        }

        UpdateOverlayStatusUi();
        UpdateTrayCheckStates();
        SaveAllConfig();
    }

    private void OverlayResetPos_Click(object sender, RoutedEventArgs e)
    {
        _fpsOverlay.ResetPosition();
        SaveAllConfig();
    }

    // ==================== BLOCKED TASKS & INTEGRATED APP GROUPS / RULES ====================

    private void ToggleEngine_Click(object sender, RoutedEventArgs e)
    {
        if (_engine.IsRunning) _engine.Stop();
        else _engine.Start();
        UpdateEngineStatusUi();
        UpdateTrayCheckStates();
        LogActivity(_engine.IsRunning
            ? (_loc.IsSpanish ? "[Tareas] Motor de bloqueo de procesos INICIADO." : "[Tasks] Process blocker engine STARTED.")
            : (_loc.IsSpanish ? "[Tareas] Motor de bloqueo de procesos DETENIDO." : "[Tasks] Process blocker engine STOPPED."));
    }

    private void HeaderEngineToggleBtn_RightClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        NavBlockedTasks.IsChecked = true;
    }

    private void UpdateEngineStatusUi()
    {
        bool active = _engine.IsRunning;
        EngineStatusDot.Fill = new SolidColorBrush(active
            ? System.Windows.Media.Color.FromRgb(34, 197, 94)
            : System.Windows.Media.Color.FromRgb(239, 68, 68));
        EngineStatusLabel.Text = active ? _loc.ProtectionActive : _loc.EnginePaused;
        UpdateCountersUi();
    }

    private void OnProcessBlocked(BlockEventNotification ev)
    {
        Dispatcher.InvokeAsync(() =>
        {
            string prefix = _loc.IsSpanish ? "[Tareas]" : "[Tasks]";
            string tag = ev.WasMonitorOnly
                ? "MONITOR"
                : (_loc.IsSpanish ? "BLOQUEADO" : "BLOCKED");
            LogActivity($"{prefix} [{tag}] {ev.ProcessName} (PID {ev.Pid}) — {ev.Reason}");
            if (_state.Preferences.ShowNotificationWhenBlocked && !ev.WasMonitorOnly)
            {
                string toastTitle = _loc.IsSpanish ? "Ejecución bloqueada" : "Execution Blocked";
                Windows.NotificationToastWindow.ShowToast(
                    toastTitle,
                    $"{ev.ProcessName} ({ev.Reason})",
                    "#EF4444",
                    _state.Preferences.NotificationDurationSeconds);
            }
            UpdateCountersUi();
        });
    }

    private void OnEngineCountsChanged() => Dispatcher.InvokeAsync(UpdateCountersUi);

    private void UpdateCountersUi()
    {
        int totalBlocked = _taskGroups.SelectMany(g => g.Tasks).Sum(t => t.BlockedCount) + _ungroupedTasks.Sum(t => t.BlockedCount);
        SideTotalBlockedText.Text = totalBlocked.ToString();
        SideFirewallBlockedText.Text = _firewallBlockedCount.ToString();
        if (_trayHoverPopup != null && _trayHoverPopup.IsVisible)
            RefreshTrayHoverPopupData(_lastHwSnap);
    }

    private void QuickAddProcessBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        string text = QuickAddProcessBox.Text.Trim();
        QuickAddPlaceholderText.Visibility = string.IsNullOrEmpty(text) ? Visibility.Visible : Visibility.Collapsed;

        if (string.IsNullOrEmpty(text))
        {
            PredictivePopup.IsOpen = false;
            return;
        }

        if (_cachedActiveProcesses.Count == 0)
            _cachedActiveProcesses = ProcessBlockerEngine.GetActiveProcessesSnapshot();

        var matches = _cachedActiveProcesses
            .Where(p => p.ProcessName.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                        p.Description.Contains(text, StringComparison.OrdinalIgnoreCase))
            .DistinctBy(p => p.ProcessName, StringComparer.OrdinalIgnoreCase)
            .Take(10)
            .ToList();

        PredictiveListBox.ItemsSource = matches;
        PredictivePopup.IsOpen = matches.Count > 0;
    }

    private void QuickAddProcessBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            PredictivePopup.IsOpen = false;
            QuickBlockNow_Click(sender, e);
        }
        else if (e.Key == Key.Down && PredictivePopup.IsOpen && PredictiveListBox.Items.Count > 0)
        {
            PredictiveListBox.SelectedIndex = 0;
            PredictiveListBox.Focus();
        }
    }

    private void PredictiveListBox_Pick(object sender, MouseButtonEventArgs e)
    {
        if (PredictiveListBox.SelectedItem is ActiveProcessInfo info)
        {
            AddTaskToTarget(info.ProcessName, info.ExecutablePath, info.Description, targetGroupId: null);
            QuickAddProcessBox.Text = string.Empty;
            PredictivePopup.IsOpen = false;
        }
    }

    private void PredictiveListBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter && PredictiveListBox.SelectedItem is ActiveProcessInfo info)
        {
            AddTaskToTarget(info.ProcessName, info.ExecutablePath, info.Description, targetGroupId: null);
            QuickAddProcessBox.Text = string.Empty;
            PredictivePopup.IsOpen = false;
        }
    }

    private void QuickBlockNow_Click(object sender, RoutedEventArgs e)
    {
        string raw = QuickAddProcessBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(raw)) return;
        AddTaskToTarget(raw, string.Empty, string.Empty, targetGroupId: null);
        QuickAddProcessBox.Text = string.Empty;
    }

    private void AddTaskToTarget(string processName, string exePath, string description, string? targetGroupId)
    {
        string norm = ProcessBlockerEngine.NormalizeExeName(processName);
        if (string.IsNullOrWhiteSpace(norm)) return;

        var newItem = new BlockedTaskItem
        {
            IsEnabled = true,
            ProcessName = norm,
            ExecutablePath = exePath,
            Description = string.IsNullOrWhiteSpace(description) ? BlockedTaskItem.InferDefaultDescription(norm) : description,
            Icon = IconExtractorService.GetFastBadgeOrCachedIcon(norm, exePath)
        };

        if (!string.IsNullOrWhiteSpace(targetGroupId))
        {
            var group = _taskGroups.FirstOrDefault(g => g.Id == targetGroupId);
            if (group != null && !group.Tasks.Any(t => string.Equals(t.ProcessName, norm, StringComparison.OrdinalIgnoreCase)))
            {
                newItem.GroupId = group.Id;
                group.Tasks.Add(newItem);
                group.RefreshSummaries();
            }
        }
        else if (!_ungroupedTasks.Any(t => string.Equals(t.ProcessName, norm, StringComparison.OrdinalIgnoreCase)))
        {
            _ungroupedTasks.Add(newItem);
        }

        IconExtractorService.ResolveIconsInBackgroundAsync(new[] { newItem }, Dispatcher);
        SaveAllConfig();
        _engine.ForceScanNow();
    }

    private void ResetBlockedCounters_Click(object sender, RoutedEventArgs e)
    {
        foreach (var g in _taskGroups)
        {
            g.TotalBlockedByGroup = 0;
            foreach (var t in g.Tasks) t.BlockedCount = 0;
        }
        foreach (var t in _ungroupedTasks) t.BlockedCount = 0;
        UpdateCountersUi();
        SaveAllConfig();
        LogActivity(_loc.IsSpanish
            ? "[Tareas] Contadores de bloqueos de procesos reiniciados a 0."
            : "[Tasks] Process block counters reset to 0.");
    }

    private void GroupToggle_Click(object sender, RoutedEventArgs e)
    {
        SaveAllConfig();
        _engine.ForceScanNow();
    }

    private void TaskItemChanged_Click(object sender, RoutedEventArgs e)
    {
        SaveAllConfig();
        _engine.ForceScanNow();
    }

    private void RemoveTaskFromGroup_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: BlockedTaskItem task })
        {
            var grp = _taskGroups.FirstOrDefault(g => g.Id == task.GroupId || g.Tasks.Contains(task));
            if (grp != null)
            {
                grp.Tasks.Remove(task);
                grp.RefreshSummaries();
                SaveAllConfig();
            }
        }
    }

    private void RemoveUngroupedTask_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: BlockedTaskItem task })
        {
            _ungroupedTasks.Remove(task);
            SaveAllConfig();
        }
    }

    private void DeleteGroup_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: TaskGroup grp })
        {
            _taskGroups.Remove(grp);
            SaveAllConfig();
        }
    }

    private void AddAppToGroup_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: TaskGroup grp })
            OpenAddTaskModal(grp.Id);
    }

    private void OpenAddTaskModal_Click(object sender, RoutedEventArgs e) => OpenAddTaskModal(null);

    private void OpenAddTaskModal(string? preferredGroupId)
    {
        _modalPreferredGroupId = preferredGroupId;
        ModalProcessInput.Text = string.Empty;

        // Populate Target Group combo
        ModalTargetGroupCombo.Items.Clear();
        var noneItem = new ComboBoxItem { Content = _loc.IsSpanish ? "(Individual — Sin Grupo)" : "(Individual — Ungrouped)", Tag = string.Empty };
        ModalTargetGroupCombo.Items.Add(noneItem);
        ComboBoxItem? toSelect = noneItem;

        foreach (var grp in _taskGroups)
        {
            var ci = new ComboBoxItem { Content = grp.Name, Tag = grp.Id };
            ModalTargetGroupCombo.Items.Add(ci);
            if (!string.IsNullOrEmpty(preferredGroupId) && grp.Id == preferredGroupId)
                toSelect = ci;
        }
        ModalTargetGroupCombo.SelectedItem = toSelect;

        AddTaskModalOverlay.Visibility = Visibility.Visible;
        ModalRefreshProcessesAsync();
    }

    private void ModalRefreshProcesses_Click(object sender, RoutedEventArgs e) => ModalRefreshProcessesAsync();

    private void ModalRefreshProcessesAsync()
    {
        _ = Task.Run(() =>
        {
            var snap = ProcessBlockerEngine.GetActiveProcessesSnapshot();
            _cachedActiveProcesses = snap;
            Dispatcher.InvokeAsync(() => FilterModalProcesses());
        });
    }

    private void ModalProcessInput_TextChanged(object sender, TextChangedEventArgs e) => FilterModalProcesses();

    private void FilterModalProcesses()
    {
        string q = ModalProcessInput.Text.Trim();
        var filtered = string.IsNullOrEmpty(q)
            ? _cachedActiveProcesses
            : _cachedActiveProcesses.Where(p =>
                p.ProcessName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                p.Description.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        ModalActiveProcessesList.ItemsSource = filtered;
    }

    private void ModalActiveProcessesList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ModalActiveProcessesList.SelectedItem is ActiveProcessInfo info)
            ModalProcessInput.Text = info.ProcessName;
    }

    private void ModalBrowseExe_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Executables (*.exe)|*.exe|All files (*.*)|*.*" };
        if (dlg.ShowDialog() == true)
        {
            string? targetGroupId = (ModalTargetGroupCombo.SelectedItem as ComboBoxItem)?.Tag as string;
            AddTaskToTarget(Path.GetFileName(dlg.FileName), dlg.FileName, string.Empty, targetGroupId);
            AddTaskModalOverlay.Visibility = Visibility.Collapsed;
        }
    }

    private void ModalConfirmAdd_Click(object sender, RoutedEventArgs e)
    {
        string raw = ModalProcessInput.Text.Trim();
        if (string.IsNullOrWhiteSpace(raw)) return;

        var picked = ModalActiveProcessesList.SelectedItem as ActiveProcessInfo;
        string exePath = picked != null && string.Equals(picked.ProcessName, ProcessBlockerEngine.NormalizeExeName(raw), StringComparison.OrdinalIgnoreCase)
            ? picked.ExecutablePath : string.Empty;
        string desc = picked?.Description ?? string.Empty;
        string? targetGroupId = (ModalTargetGroupCombo.SelectedItem as ComboBoxItem)?.Tag as string;

        AddTaskToTarget(raw, exePath, desc, targetGroupId);
        AddTaskModalOverlay.Visibility = Visibility.Collapsed;
    }

    private void ModalCancelAdd_Click(object sender, RoutedEventArgs e) => AddTaskModalOverlay.Visibility = Visibility.Collapsed;

    private bool _isSyncingRuleModal;

    // Group & Single-App Conditional Rule Editor Modal
    private void OpenNewGroupModal_Click(object sender, RoutedEventArgs e)
    {
        _editingGroup = null;
        _editingSingleTask = null;
        _isSyncingRuleModal = true;
        try
        {
            RuleModalTitleText.Text = _loc.IsSpanish ? "Crear Nuevo Grupo con Regla" : "Create New App Group & Rule";
            RuleModalGroupNameRow.Visibility = Visibility.Visible;
            RuleModalAppsRow.Visibility = Visibility.Visible;
            RuleNameInput.Text = string.Empty;
            SelectComboByTag(RuleModeCombo, "BlockWhenParentInactive");
            RuleAnchorsInput.Text = string.Empty;
            RuleGroupAppsInput.Text = string.Empty;
            if (RuleModalSaveBtn != null) RuleModalSaveBtn.Tag = null;
        }
        finally { _isSyncingRuleModal = false; }
        RuleEditorModalOverlay.Visibility = Visibility.Visible;
    }

    private void EditGroupRule_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: TaskGroup grp }) return;
        _editingGroup = grp;
        _editingSingleTask = null;
        _isSyncingRuleModal = true;
        try
        {
            RuleModalTitleText.Text = (_loc.IsSpanish ? "Editar Regla del Grupo: " : "Edit Group Rule: ") + grp.Name;
            RuleModalGroupNameRow.Visibility = Visibility.Visible;
            RuleModalAppsRow.Visibility = Visibility.Visible;
            RuleNameInput.Text = grp.Name;
            SelectComboByTag(RuleModeCombo, grp.Mode.ToString());
            RuleAnchorsInput.Text = string.Join(", ", grp.AnchorProcesses);
            RuleGroupAppsInput.Text = string.Join(", ", grp.Tasks.Select(t => t.ProcessName));
            if (RuleModalSaveBtn != null) RuleModalSaveBtn.Tag = null;
        }
        finally { _isSyncingRuleModal = false; }
        RuleEditorModalOverlay.Visibility = Visibility.Visible;
    }

    private void EditSingleTaskRule_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: BlockedTaskItem task }) return;
        _editingGroup = null;
        _editingSingleTask = task;
        _isSyncingRuleModal = true;
        try
        {
            RuleModalTitleText.Text = (_loc.IsSpanish ? "Regla Individual: " : "Single App Rule: ") + task.ProcessName;
            RuleModalGroupNameRow.Visibility = Visibility.Collapsed;
            RuleModalAppsRow.Visibility = Visibility.Collapsed;
            SelectComboByTag(RuleModeCombo, task.RuleMode.ToString());
            RuleAnchorsInput.Text = task.AnchorProcessesRaw;
            if (RuleModalSaveBtn != null) RuleModalSaveBtn.Tag = null;
        }
        finally { _isSyncingRuleModal = false; }
        RuleEditorModalOverlay.Visibility = Visibility.Visible;
    }

    private void RuleEditorField_Changed(object sender, TextChangedEventArgs e)
    {
        if (_isSyncingRuleModal || RuleEditorModalOverlay?.Visibility != Visibility.Visible) return;
        if (RuleModalSaveBtn != null) RuleModalSaveBtn.Tag = "Dirty";
    }

    private void RuleEditorCombo_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_isSyncingRuleModal || RuleEditorModalOverlay?.Visibility != Visibility.Visible) return;
        if (RuleModalSaveBtn != null) RuleModalSaveBtn.Tag = "Dirty";
    }

    private void RuleModalCancel_Click(object sender, RoutedEventArgs e)
    {
        if (RuleModalSaveBtn != null) RuleModalSaveBtn.Tag = null;
        RuleEditorModalOverlay.Visibility = Visibility.Collapsed;
    }

    private void RuleModalSave_Click(object sender, RoutedEventArgs e)
    {
        if (RuleModalSaveBtn != null) RuleModalSaveBtn.Tag = null;
        string modeTag = GetSelectedComboTag(RuleModeCombo, "AlwaysBlock");
        TaskRuleMode mode = Enum.TryParse<TaskRuleMode>(modeTag, out var parsed) ? parsed : TaskRuleMode.AlwaysBlock;

        var anchors = RuleAnchorsInput.Text
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(ProcessBlockerEngine.NormalizeExeName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (_editingSingleTask != null)
        {
            _editingSingleTask.RuleMode = mode;
            _editingSingleTask.AnchorProcessesRaw = string.Join(", ", anchors);
            _editingSingleTask.RefreshLocalization();
        }
        else
        {
            string name = RuleNameInput.Text.Trim();
            if (string.IsNullOrWhiteSpace(name))
                name = _loc.IsSpanish ? "Grupo Personalizado" : "Custom Group";

            var appNames = RuleGroupAppsInput.Text
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(ProcessBlockerEngine.NormalizeExeName)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            TaskGroup grp = _editingGroup ?? new TaskGroup { BadgeColor = "#38BDF8", IsEnabled = true };
            grp.Name = name;
            grp.Mode = mode;
            grp.AnchorProcesses.Clear();
            foreach (var a in anchors) grp.AnchorProcesses.Add(a);

            // Sync tasks inside group preserving existing block counts
            var existingMap = grp.Tasks.ToDictionary(t => t.ProcessName, StringComparer.OrdinalIgnoreCase);
            grp.Tasks.Clear();
            foreach (var exe in appNames)
            {
                if (existingMap.TryGetValue(exe, out var old))
                    grp.Tasks.Add(old);
                else
                    grp.Tasks.Add(new BlockedTaskItem
                    {
                        IsEnabled = true,
                        ProcessName = exe,
                        GroupId = grp.Id,
                        Description = BlockedTaskItem.InferDefaultDescription(exe),
                        Icon = IconExtractorService.GetFastBadgeOrCachedIcon(exe)
                    });
            }

            if (_editingGroup == null)
                _taskGroups.Add(grp);

            grp.RefreshSummaries();
            IconExtractorService.ResolveIconsInBackgroundAsync(grp.Tasks, Dispatcher);
        }

        RuleEditorModalOverlay.Visibility = Visibility.Collapsed;
        SaveAllConfig();
        _engine.ForceScanNow();
    }

    // ==================== FIREWALL BLOCKER (PRINCE-JACOB) ====================

    private void FwFolderPathBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (FwFolderPlaceholder != null)
            FwFolderPlaceholder.Visibility = string.IsNullOrEmpty(FwFolderPathBox.Text) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void FwBrowseFolder_Click(object sender, RoutedEventArgs e)
    {
        using var dlg = new Forms.FolderBrowserDialog
        {
            Description = _loc.IsSpanish ? "Selecciona la carpeta a escanear (.exe)" : "Select folder to scan for .exe files"
        };
        if (dlg.ShowDialog() == Forms.DialogResult.OK)
        {
            FwFolderPathBox.Text = dlg.SelectedPath;
            FwFolderPlaceholder.Visibility = Visibility.Collapsed;
            FwScanFolder_Click(sender, e);
        }
    }

    private async Task LoadBlockedFirewallExecutablesAsync(bool logToFeed = false, bool forceReplaceList = true)
    {
        if (_fwIsLoading) return;
        _fwIsLoading = true;
        try
        {
            if (forceReplaceList)
            {
                _fwShowingFolderScan = false;
                SetStatus(_loc.IsSpanish
                    ? "Consultando reglas bloqueadas en Windows Firewall..."
                    : "Loading Windows Firewall blocked executables...");
            }

            var blocked = await _firewallService.GetManagedBlockedExecutablesAsync(includeAllWindowsBlocks: true);
            _firewallBlockedCount = blocked.Count;
            UpdateCountersUi();

            if (forceReplaceList)
            {
                _firewallItems.Clear();
                foreach (var item in blocked)
                    _firewallItems.Add(item);

                IconExtractorService.ResolveFirewallIconsInBackgroundAsync(blocked, Dispatcher);
            }

            UpdateFirewallStatusSummary();

            SetStatus(_loc.IsSpanish
                ? $"Firewall: {_firewallBlockedCount} ejecutables bloqueados activos."
                : $"Firewall: {_firewallBlockedCount} active blocked executables.");

            if (logToFeed)
            {
                int bothCount = blocked.Count(i => i.IsInboundBlocked && i.IsOutboundBlocked);
                int outOnly = blocked.Count(i => !i.IsInboundBlocked && i.IsOutboundBlocked);
                int inOnly = blocked.Count(i => i.IsInboundBlocked && !i.IsOutboundBlocked);
                LogActivity(_loc.IsSpanish
                    ? $"[Firewall] {_firewallBlockedCount} ejecutable(s) bloqueados en Windows Firewall ({bothCount} Ambas, {outOnly} Salida, {inOnly} Entrada)."
                    : $"[Firewall] {_firewallBlockedCount} executable(s) blocked in Windows Firewall ({bothCount} Both, {outOnly} Out, {inOnly} In).");
            }
        }
        finally
        {
            _fwIsLoading = false;
        }
    }

    private void UpdateFirewallStatusSummary()
    {
        if (FwStatusCountText == null) return;

        int total = _firewallItems.Count;
        int bothCount = _firewallItems.Count(i => i.IsInboundBlocked && i.IsOutboundBlocked);
        int outOnly = _firewallItems.Count(i => !i.IsInboundBlocked && i.IsOutboundBlocked);
        int inOnly = _firewallItems.Count(i => i.IsInboundBlocked && !i.IsOutboundBlocked);
        int blockedInView = bothCount + outOnly + inOnly;

        if (_fwShowingFolderScan)
        {
            FwStatusCountText.Text = _loc.IsSpanish
                ? $"{total} .exe · {blockedInView} bloq. (Ambas:{bothCount} Sal:{outOnly} Ent:{inOnly})"
                : $"{total} .exe · {blockedInView} blocked (Both:{bothCount} Out:{outOnly} In:{inOnly})";
        }
        else
        {
            FwStatusCountText.Text = _loc.IsSpanish
                ? $"{blockedInView} bloqueados (Ambas:{bothCount} Sal:{outOnly} Ent:{inOnly})"
                : $"{blockedInView} blocked (Both:{bothCount} Out:{outOnly} In:{inOnly})";
        }
    }

    private async void FwScanFolder_Click(object sender, RoutedEventArgs e)
    {
        string folder = FwFolderPathBox.Text.Trim();
        FwFolderPlaceholder.Visibility = string.IsNullOrEmpty(folder) ? Visibility.Visible : Visibility.Collapsed;

        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            SetStatus(_loc.IsSpanish ? "Carpeta inválida o no encontrada." : "Invalid folder path or folder does not exist.");
            return;
        }

        _fwShowingFolderScan = true;
        SetStatus(_loc.IsSpanish ? "Escaneando archivos .exe y reglas de Firewall..." : "Scanning .exe files and Windows Firewall status...");
        var scanned = await _firewallService.ScanFolderAsync(folder);
        _firewallItems.Clear();
        foreach (var item in scanned) _firewallItems.Add(item);

        IconExtractorService.ResolveFirewallIconsInBackgroundAsync(scanned, Dispatcher);
        UpdateFirewallStatusSummary();

        int blockedInFolder = scanned.Count(i => i.IsInboundBlocked || i.IsOutboundBlocked);
        SetStatus(_loc.IsSpanish
            ? $"Escaneo completo: {_firewallItems.Count} ejecutables encontrados ({blockedInFolder} bloqueados)."
            : $"Scan complete: {_firewallItems.Count} executables found ({blockedInFolder} blocked).");
        LogActivity(_loc.IsSpanish
            ? $"[Firewall] Carpeta escaneada: {scanned.Count} .exe ({blockedInFolder} con bloqueo) en \"{folder}\"."
            : $"[Firewall] Folder scanned: {scanned.Count} .exe ({blockedInFolder} blocked) in \"{folder}\".");
    }

    private async void FwAddSingleExe_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Executables (*.exe)|*.exe" };
        if (dlg.ShowDialog() == true)
        {
            if (!_firewallItems.Any(i => string.Equals(i.FullPath, dlg.FileName, StringComparison.OrdinalIgnoreCase)))
            {
                var (inBlocked, outBlocked) = await Task.Run(() => _firewallService.GetExecutableStatus(dlg.FileName));
                var item = new FirewallExeItem
                {
                    IsSelected = true,
                    FileName = Path.GetFileName(dlg.FileName),
                    FullPath = dlg.FileName,
                    DirectoryPath = Path.GetDirectoryName(dlg.FileName) ?? string.Empty,
                    IsInboundBlocked = inBlocked,
                    IsOutboundBlocked = outBlocked,
                    Icon = IconExtractorService.GetIconForProcess(Path.GetFileName(dlg.FileName), dlg.FileName)
                };
                _firewallItems.Add(item);
                UpdateFirewallStatusSummary();
                LogActivity(_loc.IsSpanish
                    ? $"[Firewall] Ejecutable agregado a la lista: {item.FileName} ({item.StatusText})."
                    : $"[Firewall] Executable added to list: {item.FileName} ({item.StatusText}).");
            }
        }
    }

    private async void FwLoadManaged_Click(object sender, RoutedEventArgs e)
    {
        await LoadBlockedFirewallExecutablesAsync(logToFeed: true, forceReplaceList: true);
    }

    private void FwSelectAll_Click(object sender, RoutedEventArgs e)
    {
        var visibleItems = _firewallItemsView?.Cast<FirewallExeItem>().ToList() ?? _firewallItems.ToList();
        if (visibleItems.Count == 0) return;
        bool anyUnchecked = visibleItems.Any(i => !i.IsSelected);
        foreach (var i in visibleItems) i.IsSelected = anyUnchecked;
    }

    private void ApplyFwDensity(string mode)
    {
        if (FirewallItemsListBox == null) return;
        string key = mode switch
        {
            "Compact" => "FwItemTemplateCompact",
            "Reduced" => "FwItemTemplateReduced",
            _ => "FwItemTemplateNormal"
        };
        if (FirewallItemsListBox.TryFindResource(key) is DataTemplate tpl)
            FirewallItemsListBox.ItemTemplate = tpl;

        var accent = TryFindResource("AccentButtonStyle") as Style;
        var glass = TryFindResource("GlassButtonStyle") as Style;
        if (FwDensityNormalBtn != null && accent != null && glass != null)
            FwDensityNormalBtn.Style = mode == "Normal" ? accent : glass;
        if (FwDensityCompactBtn != null && accent != null && glass != null)
            FwDensityCompactBtn.Style = mode == "Compact" ? accent : glass;
        if (FwDensityReducedBtn != null && accent != null && glass != null)
            FwDensityReducedBtn.Style = mode == "Reduced" ? accent : glass;
    }

    private void FwDensityNormal_Click(object sender, RoutedEventArgs e) => ApplyFwDensity("Normal");
    private void FwDensityCompact_Click(object sender, RoutedEventArgs e) => ApplyFwDensity("Compact");
    private void FwDensityReduced_Click(object sender, RoutedEventArgs e) => ApplyFwDensity("Reduced");

    private void FwShowSelected_Click(object sender, RoutedEventArgs e)
    {
        _fwShowSelectedOnly = !_fwShowSelectedOnly;
        var accent = TryFindResource("AccentButtonStyle") as Style;
        var glass = TryFindResource("GlassButtonStyle") as Style;
        if (FwShowSelectedBtn != null && accent != null && glass != null)
            FwShowSelectedBtn.Style = _fwShowSelectedOnly ? accent : glass;
        _firewallItemsView?.Refresh();
    }

    private async void FwLastUnblocked_Click(object sender, RoutedEventArgs e)
    {
        _fwShowingFolderScan = true;
        var paths = (_state.LastUnblockedFirewallExes ?? new List<string>())
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(50)
            .ToList();

        var items = await Task.Run(() =>
        {
            var result = new List<FirewallExeItem>();
            foreach (var p in paths)
            {
                var (inBlocked, outBlocked) = _firewallService.GetExecutableStatus(p);
                string name = Path.GetFileName(p);
                result.Add(new FirewallExeItem
                {
                    IsSelected = false,
                    FileName = string.IsNullOrWhiteSpace(name) ? p : name,
                    FullPath = p,
                    DirectoryPath = Path.GetDirectoryName(p) ?? string.Empty,
                    IsInboundBlocked = inBlocked,
                    IsOutboundBlocked = outBlocked,
                    Icon = IconExtractorService.GetFastBadgeOrCachedIcon(name, p)
                });
            }
            return result;
        });

        _firewallItems.Clear();
        foreach (var item in items) _firewallItems.Add(item);
        IconExtractorService.ResolveFirewallIconsInBackgroundAsync(items, Dispatcher);
        UpdateFirewallStatusSummary();
        SetStatus(_loc.IsSpanish
            ? $"Mostrando los últimos {items.Count} ejecutables desbloqueados (sin duplicados)."
            : $"Showing last {items.Count} unblocked executables (no duplicates).");
    }

    private async void FwBlockSelected_Click(object sender, RoutedEventArgs e)
    {
        var selected = _firewallItems.Where(i => i.IsSelected).ToList();
        if (selected.Count == 0)
        {
            SetStatus(_loc.IsSpanish ? "No hay ejecutables seleccionados." : "No executables selected.");
            return;
        }

        string dirTag = GetSelectedComboTag(FwBlockDirectionCombo, "Both");
        FirewallBlockDirection direction = dirTag switch
        {
            "Outbound" or "OutboundOnly" => FirewallBlockDirection.OutboundOnly,
            "Inbound" or "InboundOnly" => FirewallBlockDirection.InboundOnly,
            _ => FirewallBlockDirection.Both
        };

        int count = await _firewallService.BlockExecutablesAsync(selected, direction);
        await LoadBlockedFirewallExecutablesAsync(logToFeed: false, forceReplaceList: !_fwShowingFolderScan);
        UpdateFirewallStatusSummary();

        string dirLabel = direction switch
        {
            FirewallBlockDirection.OutboundOnly => _loc.IsSpanish ? "Solo Salida" : "Outbound Only",
            FirewallBlockDirection.InboundOnly => _loc.IsSpanish ? "Solo Entrada" : "Inbound Only",
            _ => _loc.IsSpanish ? "Entrada y Salida" : "Inbound & Outbound"
        };
        string sampleNames = string.Join(", ", selected.Take(3).Select(i => i.FileName));
        if (selected.Count > 3) sampleNames += $" +{selected.Count - 3}";

        string msg = _loc.IsSpanish
            ? $"[Firewall] {count} ejecutable(s) bloqueados ({dirLabel}): {sampleNames}."
            : $"[Firewall] {count} executable(s) blocked ({dirLabel}): {sampleNames}.";
        SetStatus(msg);
        LogActivity(msg);
        if (_state.Preferences.ShowNotificationWhenConnectionBlocked && count > 0)
        {
            string toastTitle = _loc.IsSpanish ? "Conexión bloqueada (Firewall)" : "Connection Blocked (Firewall)";
            Windows.NotificationToastWindow.ShowToast(
                toastTitle,
                $"{count} exe ({dirLabel}): {sampleNames}",
                "#8B5CF6",
                _state.Preferences.NotificationDurationSeconds);
        }
    }

    private async void FwRemoveBlock_Click(object sender, RoutedEventArgs e)
    {
        var selected = _firewallItems.Where(i => i.IsSelected).ToList();
        if (selected.Count == 0)
        {
            SetStatus(_loc.IsSpanish ? "No hay ejecutables seleccionados." : "No executables selected.");
            return;
        }

        string sampleNames = string.Join(", ", selected.Take(3).Select(i => i.FileName));
        if (selected.Count > 3) sampleNames += $" +{selected.Count - 3}";

        int count = await _firewallService.RemoveBlocksAsync(selected);
        if (count > 0)
        {
            _state.LastUnblockedFirewallExes ??= new List<string>();
            foreach (var item in selected)
            {
                if (string.IsNullOrWhiteSpace(item.FullPath)) continue;
                _state.LastUnblockedFirewallExes.RemoveAll(x => string.Equals(x, item.FullPath, StringComparison.OrdinalIgnoreCase));
                _state.LastUnblockedFirewallExes.Insert(0, item.FullPath);
            }
            if (_state.LastUnblockedFirewallExes.Count > 50)
                _state.LastUnblockedFirewallExes.RemoveRange(50, _state.LastUnblockedFirewallExes.Count - 50);
            _configService.SaveState(_state);
        }
        await LoadBlockedFirewallExecutablesAsync(logToFeed: false, forceReplaceList: !_fwShowingFolderScan);
        UpdateFirewallStatusSummary();

        string msg = _loc.IsSpanish
            ? $"[Firewall] Bloqueo eliminado de {count} ejecutable(s): {sampleNames}."
            : $"[Firewall] Removed block rules for {count} executable(s): {sampleNames}.";
        SetStatus(msg);
        LogActivity(msg);
    }

    // ==================== 4 NATIVE WINDOWS MODS ====================

    private void SyncModsControlsFromPrefs()
    {
        bool prev = _isInitializing;
        _isInitializing = true;
        var m = _state.Preferences.Mods;

        ModTranslucentSwitch.IsChecked = m.TranslucentWindowsEnabled;
        SelectComboByTag(ModTranslucentEffectCombo, m.TranslucentEffect);
        ModTranslucentBlurTintSlider.Value = Math.Clamp(m.TranslucentBlurTint, 0, 100);
        ModTranslucentBlurTintText.Text = $"{m.TranslucentBlurTint}%";
        ModTranslucentOpacitySlider.Value = Math.Clamp(m.TranslucentOpacity, 20, 100);
        ModTranslucentOpacityText.Text = $"{m.TranslucentOpacity}%";
        ModTranslucentExcludeFsCheck.IsChecked = m.TranslucentExcludeFullscreen;
        UpdateTranslucentControlsState();
        SyncTranslucentBypassChips();

        ModTaskbarHoverSwitch.IsChecked = m.TaskbarHoverFadeEnabled;
        ModTbHiddenOpacitySlider.Value = Math.Clamp(m.TaskbarHiddenOpacity, 0, 100);
        ModTbHiddenOpacityText.Text = $"{m.TaskbarHiddenOpacity}%";
        ModTbHideDelaySlider.Value = Math.Clamp(m.TaskbarHideDelayMs, 0, 2000);
        ModTbHideDelayText.Text = $"{m.TaskbarHideDelayMs} ms";
        ModTbFadeDurationSlider.Value = Math.Clamp(m.TaskbarFadeDurationMs, 0, 800);
        ModTbFadeDurationText.Text = $"{m.TaskbarFadeDurationMs} ms";

        ModIslandMediaSwitch.IsChecked = m.IslandMediaEnabled;
        SelectComboByTag(ModIslandPosCombo, m.IslandPosition);
        ModIslandOpacitySlider.Value = Math.Clamp(m.IslandOpacity, 25, 100);
        ModIslandOpacityText.Text = $"{m.IslandOpacity}%";
        ModIslandAutoHideCheck.IsChecked = m.IslandAutoHideWhenIdle;
        ModIslandAlbumArtCheck.IsChecked = m.IslandShowAlbumArt;
        ModIslandDynamicColorCheck.IsChecked = m.IslandDynamicAlbumColor;
        ModIslandClickThroughCheck.IsChecked = m.IslandClickThrough;

        ModDockSwitch.IsChecked = m.GamerDockEnabled;
        SelectComboByTag(ModDockCurveCombo, m.DockAnimationCurve);
        SelectComboByTag(ModDockSizeCombo, m.DockSizePreset);
        ModDockScaleSlider.Value = Math.Clamp(m.DockMaxScalePercent, 110, 180);
        ModDockScaleText.Text = $"{m.DockMaxScalePercent}%";
        ModDockRadiusSlider.Value = Math.Clamp(m.DockEffectRadiusPx, 60, 220);
        ModDockRadiusText.Text = $"{m.DockEffectRadiusPx} px";
        ModDockLockCheck.IsChecked = m.DockLockPosition;

        _isInitializing = prev;
        UpdateIslandStatusUi();
    }

    private void ApplyAllWindowsModsState()
    {
        var m = _state.Preferences.Mods;
        _translucentMod.SetEnabled(m.TranslucentWindowsEnabled, m);
        _taskbarHoverMod.SetEnabled(m.TaskbarHoverFadeEnabled, m);

        if (m.IslandMediaEnabled) _mediaIsland.StartMod(m, m.IslandClickThrough);
        else _mediaIsland.StopMod();

        if (m.GamerDockEnabled) _gamerDock.StartMod(m);
        else _gamerDock.StopMod();

        UpdateIslandStatusUi();
        UpdateTrayCheckStates();
    }

    private void ModTranslucentSwitch_Click(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _state.Preferences.Mods.TranslucentWindowsEnabled = ModTranslucentSwitch.IsChecked == true;
        _translucentMod.SetEnabled(_state.Preferences.Mods.TranslucentWindowsEnabled, _state.Preferences.Mods);
        UpdateTrayCheckStates();
        SaveAllConfig();
    }

    private void ModTaskbarHoverSwitch_Click(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _state.Preferences.Mods.TaskbarHoverFadeEnabled = ModTaskbarHoverSwitch.IsChecked == true;
        _taskbarHoverMod.SetEnabled(_state.Preferences.Mods.TaskbarHoverFadeEnabled, _state.Preferences.Mods);
        UpdateTrayCheckStates();
        SaveAllConfig();
    }

    private void ModIslandMediaSwitch_Click(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _state.Preferences.Mods.IslandMediaEnabled = ModIslandMediaSwitch.IsChecked == true;
        if (_state.Preferences.Mods.IslandMediaEnabled)
            _mediaIsland.StartMod(_state.Preferences.Mods, _state.Preferences.Mods.IslandClickThrough);
        else
            _mediaIsland.StopMod();
        UpdateIslandStatusUi();
        UpdateTrayCheckStates();
        SaveAllConfig();
    }

    private void ModDockSwitch_Click(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _state.Preferences.Mods.GamerDockEnabled = ModDockSwitch.IsChecked == true;
        if (_state.Preferences.Mods.GamerDockEnabled) _gamerDock.StartMod(_state.Preferences.Mods);
        else _gamerDock.StopMod();
        UpdateTrayCheckStates();
        SaveAllConfig();
    }

    private void ModSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (ModTranslucentBlurTintText != null && ModTranslucentBlurTintSlider != null)
            ModTranslucentBlurTintText.Text = $"{(int)Math.Round(ModTranslucentBlurTintSlider.Value)}%";
        if (ModTranslucentOpacityText != null && ModTranslucentOpacitySlider != null)
            ModTranslucentOpacityText.Text = $"{(int)Math.Round(ModTranslucentOpacitySlider.Value)}%";
        if (ModTbHiddenOpacityText != null && ModTbHiddenOpacitySlider != null)
            ModTbHiddenOpacityText.Text = $"{(int)Math.Round(ModTbHiddenOpacitySlider.Value)}%";
        if (ModTbHideDelayText != null && ModTbHideDelaySlider != null)
            ModTbHideDelayText.Text = $"{(int)Math.Round(ModTbHideDelaySlider.Value)} ms";
        if (ModTbFadeDurationText != null && ModTbFadeDurationSlider != null)
            ModTbFadeDurationText.Text = $"{(int)Math.Round(ModTbFadeDurationSlider.Value)} ms";
        if (ModIslandOpacityText != null && ModIslandOpacitySlider != null)
            ModIslandOpacityText.Text = $"{(int)Math.Round(ModIslandOpacitySlider.Value)}%";
        if (ModDockScaleText != null && ModDockScaleSlider != null)
            ModDockScaleText.Text = $"{(int)Math.Round(ModDockScaleSlider.Value)}%";
        if (ModDockRadiusText != null && ModDockRadiusSlider != null)
            ModDockRadiusText.Text = $"{(int)Math.Round(ModDockRadiusSlider.Value)} px";

        if (_isInitializing) return;
        PushModSettingsFromUi();
    }

    private void UpdateTranslucentControlsState()
    {
        if (ModTranslucentBlurTintPanel == null) return;
        string eff = GetSelectedComboTag(ModTranslucentEffectCombo, "AcrylicBlur");
        bool supportsTint = string.Equals(eff, "AcrylicBlur", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(eff, "LiquidGlass", StringComparison.OrdinalIgnoreCase);
        ModTranslucentBlurTintPanel.IsEnabled = supportsTint;
        ModTranslucentBlurTintPanel.Opacity = supportsTint ? 1.0 : 0.45;
    }

    private void ModSettingChanged(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        UpdateTranslucentControlsState();
        PushModSettingsFromUi();
    }

    private void ModIslandPosCombo_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        _state.Preferences.Mods.IslandPosition = GetSelectedComboTag(ModIslandPosCombo, "TaskbarRight");
        _state.Preferences.Mods.IslandPosX = -1;
        _state.Preferences.Mods.IslandPosY = -1;
        PushModSettingsFromUi();
    }

    private void ModIslandResetPos_Click(object sender, RoutedEventArgs e)
    {
        _mediaIsland.ResetPosition();
        SaveAllConfig();
        SetStatus(_loc.IsSpanish ? "Posición de Media Controls restablecida." : "Media Controls position reset.");
    }

    private void ModDockResetPos_Click(object sender, RoutedEventArgs e)
    {
        _gamerDock.ResetPosition();
        SaveAllConfig();
        SetStatus(_loc.IsSpanish ? "Posición de Gamer Dock restablecida." : "Gamer Dock position reset.");
    }

    private void OpenWindowsIconsExplorer_Click(object sender, RoutedEventArgs e)
    {
        if (_iconsExplorerWindow != null && _iconsExplorerWindow.IsLoaded)
        {
            if (_iconsExplorerWindow.WindowState == WindowState.Minimized)
                _iconsExplorerWindow.WindowState = WindowState.Normal;
            _iconsExplorerWindow.Activate();
            _iconsExplorerWindow.Focus();
            return;
        }

        _iconsExplorerWindow = new WindowsIconsExplorerWindow();
        _iconsExplorerWindow.ApplyCrystalTheme(
            GradStop1.Color, GradStop2.Color, GradStop3.Color,
            _pendingAcrylicAlpha, _pendingAcrylicTintBgr, _pendingLiquidGlassMode);
        _iconsExplorerWindow.Closed += (_, _) => _iconsExplorerWindow = null;
        _iconsExplorerWindow.Show();
    }

    private void SyncTranslucentBypassChips()
    {
        if (ModTranslucentBypassList == null) return;
        if (ModTranslucentBypassList.ItemsSource == null)
            ModTranslucentBypassList.ItemsSource = _translucentBypassApps;

        _translucentBypassApps.Clear();
        string raw = _state.Preferences.Mods.TranslucentExclusions ?? string.Empty;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string part in raw.Split(new[] { ',', ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string exe = ProcessBlockerEngine.NormalizeExeName(part);
            if (!string.IsNullOrWhiteSpace(exe) && seen.Add(exe))
                _translucentBypassApps.Add(exe);
        }
    }

    private void PersistTranslucentBypassList()
    {
        _state.Preferences.Mods.TranslucentExclusions = string.Join(", ", _translucentBypassApps);
        _translucentMod.Configure(_state.Preferences.Mods);
        SaveAllConfig();
    }

    private void AddTranslucentBypassApp(string rawExe)
    {
        string exe = ProcessBlockerEngine.NormalizeExeName(rawExe);
        if (string.IsNullOrWhiteSpace(exe)) return;

        if (!_translucentBypassApps.Any(x => string.Equals(x, exe, StringComparison.OrdinalIgnoreCase)))
        {
            _translucentBypassApps.Add(exe);
            PersistTranslucentBypassList();
            SetStatus(_loc.IsSpanish
                ? $"Programa omitido de Translucent Windows: {exe}"
                : $"Bypassed from Translucent Windows: {exe}");
        }
    }

    private void ModRemoveBypassApp_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string exe }) return;
        var match = _translucentBypassApps.FirstOrDefault(x => string.Equals(x, exe, StringComparison.OrdinalIgnoreCase));
        if (match != null)
        {
            _translucentBypassApps.Remove(match);
            PersistTranslucentBypassList();
            SetStatus(_loc.IsSpanish
                ? $"Programa quitado de la lista de omitidos: {match}"
                : $"Removed from Translucent Windows bypass list: {match}");
        }
    }

    private void ModOpenBypassModal_Click(object sender, RoutedEventArgs e)
    {
        BypassModalInput.Text = string.Empty;
        TranslucentBypassModalOverlay.Visibility = Visibility.Visible;
        BypassModalRefreshAsync();
    }

    private void BypassModalRefresh_Click(object sender, RoutedEventArgs e) => BypassModalRefreshAsync();

    private void BypassModalRefreshAsync()
    {
        _ = Task.Run(() =>
        {
            var snap = ProcessBlockerEngine.GetActiveProcessesSnapshot();
            _cachedActiveProcesses = snap;
            Dispatcher.InvokeAsync(FilterBypassModalProcesses);
        });
    }

    private void BypassModalInput_TextChanged(object sender, TextChangedEventArgs e) => FilterBypassModalProcesses();

    private void FilterBypassModalProcesses()
    {
        string q = BypassModalInput.Text.Trim();
        var filtered = string.IsNullOrEmpty(q)
            ? _cachedActiveProcesses
            : _cachedActiveProcesses.Where(p =>
                p.ProcessName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                p.Description.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        BypassActiveProcessesList.ItemsSource = filtered;
    }

    private void BypassModalList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (BypassActiveProcessesList.SelectedItem is ActiveProcessInfo info)
            BypassModalInput.Text = info.ProcessName;
    }

    private void BypassModalBrowseExe_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Executables (*.exe)|*.exe|All files (*.*)|*.*" };
        if (dlg.ShowDialog() == true)
        {
            AddTranslucentBypassApp(Path.GetFileName(dlg.FileName));
            TranslucentBypassModalOverlay.Visibility = Visibility.Collapsed;
        }
    }

    private void BypassModalConfirm_Click(object sender, RoutedEventArgs e)
    {
        string raw = BypassModalInput.Text.Trim();
        if (string.IsNullOrWhiteSpace(raw)) return;
        AddTranslucentBypassApp(raw);
        TranslucentBypassModalOverlay.Visibility = Visibility.Collapsed;
    }

    private void BypassModalCancel_Click(object sender, RoutedEventArgs e) =>
        TranslucentBypassModalOverlay.Visibility = Visibility.Collapsed;

    private void PushModSettingsFromUi()
    {
        var m = _state.Preferences.Mods;
        m.TranslucentEffect = GetSelectedComboTag(ModTranslucentEffectCombo, "AcrylicBlur");
        m.TranslucentBlurTint = (int)Math.Round(ModTranslucentBlurTintSlider.Value);
        m.TranslucentOpacity = (int)Math.Round(ModTranslucentOpacitySlider.Value);
        m.TranslucentExcludeFullscreen = ModTranslucentExcludeFsCheck.IsChecked == true;
        UpdateTranslucentControlsState();

        m.TaskbarHiddenOpacity = (int)Math.Round(ModTbHiddenOpacitySlider.Value);
        m.TaskbarHideDelayMs = (int)Math.Round(ModTbHideDelaySlider.Value);
        m.TaskbarFadeDurationMs = (int)Math.Round(ModTbFadeDurationSlider.Value);

        m.IslandPosition = GetSelectedComboTag(ModIslandPosCombo, "TaskbarRight");
        m.IslandOpacity = (int)Math.Round(ModIslandOpacitySlider.Value);
        m.IslandAutoHideWhenIdle = ModIslandAutoHideCheck.IsChecked == true;
        m.IslandShowAlbumArt = ModIslandAlbumArtCheck.IsChecked == true;
        m.IslandDynamicAlbumColor = ModIslandDynamicColorCheck.IsChecked == true;
        m.IslandClickThrough = ModIslandClickThroughCheck.IsChecked == true;

        m.DockAnimationCurve = GetSelectedComboTag(ModDockCurveCombo, "Cosine");
        m.DockSizePreset = GetSelectedComboTag(ModDockSizeCombo, "Large");
        m.DockMaxScalePercent = (int)Math.Round(ModDockScaleSlider.Value);
        m.DockEffectRadiusPx = (int)Math.Round(ModDockRadiusSlider.Value);
        m.DockLockPosition = ModDockLockCheck.IsChecked == true;

        _translucentMod.Configure(m);
        _taskbarHoverMod.Configure(m);
        _mediaIsland.ApplySettings(m, m.IslandClickThrough);
        _gamerDock.ApplySettings(m);
        UpdateTrayCheckStates();
        SaveAllConfig();
    }

    private void ModDockPinApp_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Executables (*.exe)|*.exe" };
        if (dlg.ShowDialog() == true)
        {
            if (!_state.Preferences.Mods.DockPinnedApps.Contains(dlg.FileName, StringComparer.OrdinalIgnoreCase))
            {
                _state.Preferences.Mods.DockPinnedApps.Add(dlg.FileName);
                SaveAllConfig();
                if (_state.Preferences.Mods.GamerDockEnabled)
                    _gamerDock.StartMod(_state.Preferences.Mods);
            }
        }
    }

    // ==================== STARTUP MANAGER & HOSTS MANAGER ====================

    private void RefreshStartup_Click(object sender, RoutedEventArgs e) => RefreshStartupEntriesList();

    private void RefreshStartupEntriesList()
    {
        _ = Task.Run(() =>
        {
            var entries = _startupService.GetStartupEntries();
            Dispatcher.InvokeAsync(() =>
            {
                _startupEntries.Clear();
                foreach (var entry in entries) _startupEntries.Add(entry);
                ApplyStartupSort();
            });
        });
    }

    private void StartupSortCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        ApplyStartupSort();
    }

    private void ApplyStartupSort()
    {
        if (_startupEntriesView == null) return;
        string mode = GetSelectedComboTag(StartupSortCombo, "EnabledFirst");
        using (_startupEntriesView.DeferRefresh())
        {
            _startupEntriesView.SortDescriptions.Clear();
            switch (mode)
            {
                case "DisabledFirst":
                    _startupEntriesView.SortDescriptions.Add(new SortDescription(nameof(StartupEntry.IsEnabled), ListSortDirection.Ascending));
                    _startupEntriesView.SortDescriptions.Add(new SortDescription(nameof(StartupEntry.Name), ListSortDirection.Ascending));
                    break;
                case "NameAsc":
                    _startupEntriesView.SortDescriptions.Add(new SortDescription(nameof(StartupEntry.Name), ListSortDirection.Ascending));
                    break;
                default: // EnabledFirst
                    _startupEntriesView.SortDescriptions.Add(new SortDescription(nameof(StartupEntry.IsEnabled), ListSortDirection.Descending));
                    _startupEntriesView.SortDescriptions.Add(new SortDescription(nameof(StartupEntry.Name), ListSortDirection.Ascending));
                    break;
            }
        }
    }

    private void StartupToggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: StartupEntry entry })
        {
            bool desired = entry.IsEnabled;
            bool ok = _startupService.ToggleStartupEntry(entry, desired);
            if (!ok)
            {
                entry.IsEnabled = !desired;
                SetStatus(_loc.IsSpanish ? "No se pudo cambiar el estado (protegido por Windows)." : "Could not toggle startup entry (protected by Windows policy).");
            }
            else
            {
                ApplyStartupSort();
            }
        }
    }

    private void DeleteStartupEntry_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: StartupEntry entry })
        {
            if (_startupService.DeleteStartupEntry(entry))
                _startupEntries.Remove(entry);
        }
    }

    private void AddStartupApp_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Executables (*.exe)|*.exe" };
        if (dlg.ShowDialog() == true)
        {
            string name = Path.GetFileNameWithoutExtension(dlg.FileName);
            if (_startupService.AddCurrentUserStartupEntry(name, dlg.FileName))
                RefreshStartupEntriesList();
        }
    }

    private void RunSystemTool_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string rawCmd } || string.IsNullOrWhiteSpace(rawCmd))
            return;

        try
        {
            string[] parts = rawCmd.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
            string exe = parts[0];
            string args = parts.Length > 1 ? parts[1] : string.Empty;

            Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                Arguments = args,
                UseShellExecute = true
            });
            SetStatus(_loc.IsSpanish ? $"Ejecutando {rawCmd}..." : $"Launched {rawCmd}.");
        }
        catch (Exception ex)
        {
            SetStatus($"Failed to launch {rawCmd}: {ex.Message}");
        }
    }

    private void RefreshHostsEntriesList()
    {
        _ = Task.Run(() =>
        {
            var entries = _hostsService.LoadEntries();
            Dispatcher.InvokeAsync(() =>
            {
                _hostEntries.Clear();
                foreach (var h in entries) _hostEntries.Add(h);
                if (HostsSaveBtn != null) HostsSaveBtn.Tag = null;
            });
        });
    }

    private void HostsAddEntry_Click(object sender, RoutedEventArgs e)
    {
        string ip = HostIpPresetCombo.Text.Trim();
        string domain = HostDomainInput.Text.Trim();
        if (string.IsNullOrWhiteSpace(ip) || string.IsNullOrWhiteSpace(domain)) return;

        _hostEntries.Add(new HostEntryItem
        {
            IsEnabled = true,
            IpAddress = ip,
            Domain = domain,
            Comment = HostCommentInput.Text.Trim()
        });
        HostDomainInput.Text = string.Empty;
        HostCommentInput.Text = string.Empty;
        if (HostsSaveBtn != null) HostsSaveBtn.Tag = "Dirty";
    }

    private void HostsRowToggle_Click(object sender, RoutedEventArgs e)
    {
        if (HostsSaveBtn != null) HostsSaveBtn.Tag = "Dirty";
    }

    private void HostsDeleteEntry_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: HostEntryItem item })
        {
            _hostEntries.Remove(item);
            if (HostsSaveBtn != null) HostsSaveBtn.Tag = "Dirty";
        }
    }

    private void HostsBackup_Click(object sender, RoutedEventArgs e)
    {
        _hostsService.CreateBackup();
        SetStatus(_loc.IsSpanish ? "Respaldo de archivo Hosts creado." : "Hosts file backup created.");
    }

    private void HostsRevert_Click(object sender, RoutedEventArgs e)
    {
        if (_hostsService.RestoreLastBackup())
        {
            RefreshHostsEntriesList();
            if (HostsSaveBtn != null) HostsSaveBtn.Tag = null;
            SetStatus(_loc.IsSpanish ? "Archivo Hosts restaurado desde el respaldo." : "Hosts file restored from backup.");
        }
    }

    private void HostsSave_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _hostsService.SaveEntries(_hostEntries);
            if (HostsSaveBtn != null) HostsSaveBtn.Tag = null;
            SetStatus(_loc.IsSpanish ? "Archivo Hosts guardado y caché DNS limpiada." : "Hosts file saved and DNS cache flushed.");
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(ex.Message, "Hosts Manager", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // ==================== PREFERENCES & CRYSTAL GLASS (OPACITY BUG FIXED) ====================

    private bool _isSyncingPreferencesUi;

    private void WirePreferenceDirtyTracking()
    {
        System.Windows.Controls.CheckBox[] checks =
        [
            PrefLaunchStartup, PrefStartMinimized, PrefShowForeground, PrefMinimizeTray,
            PrefStartMonitoring, PrefShowNotification, PrefMonitorMode, PrefRealtime, PrefEnableLog,
            PrefDashCpu, PrefDashGpu, PrefDashRam, PrefDashFps, PrefDashCharts, PrefDashDrives
        ];
        foreach (var cb in checks)
        {
            cb.Checked += (_, _) => MarkPreferencesDirty();
            cb.Unchecked += (_, _) => MarkPreferencesDirty();
        }

        System.Windows.Controls.TextBox[] boxes =
        [
            PrefPollMsBox, PrefAlertTempBox, PrefAlertCpuBox, PrefAlertGpuBox, PrefAlertRamBox, PrefAlertDiskBox
        ];
        foreach (var tb in boxes)
            tb.TextChanged += (_, _) => MarkPreferencesDirty();

        PrefAlertSoundCombo.SelectionChanged += (_, _) => MarkPreferencesDirty();
    }

    private void MarkPreferencesDirty()
    {
        if (_isInitializing || _isSyncingPreferencesUi) return;
        if (SavePrefsBtn != null) SavePrefsBtn.Tag = "Dirty";
    }

    private void MainWindow_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Escape) return;

        if (ServiceEditorModalOverlay.Visibility == Visibility.Visible)
        {
            SvcEditCancelBtn_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (AddServiceModalOverlay.Visibility == Visibility.Visible)
        {
            AddSvcCancelBtn_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (ServiceGroupModalOverlay.Visibility == Visibility.Visible)
        {
            SvcGroupCancelBtn_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (RuleEditorModalOverlay.Visibility == Visibility.Visible)
        {
            RuleModalCancel_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (TranslucentBypassModalOverlay.Visibility == Visibility.Visible)
        {
            BypassModalCancel_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (AddTaskModalOverlay.Visibility == Visibility.Visible)
        {
            ModalCancelAdd_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }
    }

    private void BindPreferencesToUi()
    {
        _isSyncingPreferencesUi = true;
        try
        {
            var p = _state.Preferences;
            PrefLaunchStartup.IsChecked = p.LaunchAtWindowsStartup;
            PrefStartMinimized.IsChecked = p.StartMinimizedOnWindowsStartup;
            PrefShowForeground.IsChecked = p.ShowInForegroundOnStart;
            PrefMinimizeTray.IsChecked = p.MinimizeToTrayOnClose;
            PrefStartMonitoring.IsChecked = p.StartMonitoringOnAppStart;
            PrefShowNotification.IsChecked = p.ShowNotificationWhenBlocked;
            if (PrefShowConnectionNotification != null) PrefShowConnectionNotification.IsChecked = p.ShowNotificationWhenConnectionBlocked;
            if (PrefNotificationDurationBox != null) PrefNotificationDurationBox.Text = Math.Clamp(p.NotificationDurationSeconds, 1, 30).ToString();
            PrefMonitorMode.IsChecked = p.MonitorModeOnly;
            PrefRealtime.IsChecked = p.FastRealtimeCheck;
            PrefEnableLog.IsChecked = p.EnableLogOnFile;

            PrefPollMsBox.Text = p.MonitorPollMs.ToString();
            PrefAlertTempBox.Text = p.AlertTempC.ToString();
            PrefAlertCpuBox.Text = p.AlertCpuPct.ToString();
            PrefAlertGpuBox.Text = p.AlertGpuPct.ToString();
            PrefAlertRamBox.Text = p.AlertRamPct.ToString();
            PrefAlertDiskBox.Text = p.AlertDiskFreePct.ToString();
            SelectComboByTag(PrefAlertSoundCombo, p.AlertSound);

            PrefDashCpu.IsChecked = p.DashShowCpu;
            PrefDashGpu.IsChecked = p.DashShowGpu;
            PrefDashRam.IsChecked = p.DashShowRam;
            PrefDashFps.IsChecked = p.DashShowFps;
            PrefDashCharts.IsChecked = p.DashShowCharts;
            PrefDashDrives.IsChecked = p.DashShowDrives;

            GlassOpacitySlider.Value = Math.Clamp(p.GlassOpacity, 0.15, 0.95);
            GlassOpacityPercentText.Text = $"{(int)Math.Round(GlassOpacitySlider.Value * 100)}%";
            if (SavePrefsBtn != null) SavePrefsBtn.Tag = null;
        }
        finally
        {
            _isSyncingPreferencesUi = false;
        }
    }

    private void SavePreferences_Click(object sender, RoutedEventArgs e)
    {
        var p = _state.Preferences;
        p.LaunchAtWindowsStartup = PrefLaunchStartup.IsChecked == true;
        p.StartMinimizedOnWindowsStartup = PrefStartMinimized.IsChecked == true;
        p.ShowInForegroundOnStart = PrefShowForeground.IsChecked == true;
        p.MinimizeToTrayOnClose = PrefMinimizeTray.IsChecked == true;
        p.StartMonitoringOnAppStart = PrefStartMonitoring.IsChecked == true;
        p.ShowNotificationWhenBlocked = PrefShowNotification.IsChecked == true;
        if (PrefShowConnectionNotification != null) p.ShowNotificationWhenConnectionBlocked = PrefShowConnectionNotification.IsChecked == true;
        if (PrefNotificationDurationBox != null && int.TryParse(PrefNotificationDurationBox.Text.Trim(), out int notifSec))
            p.NotificationDurationSeconds = Math.Clamp(notifSec, 1, 30);
        p.MonitorModeOnly = PrefMonitorMode.IsChecked == true;
        p.FastRealtimeCheck = PrefRealtime.IsChecked == true;
        p.EnableLogOnFile = PrefEnableLog.IsChecked == true;

        if (int.TryParse(PrefPollMsBox.Text, out int poll)) p.MonitorPollMs = Math.Clamp(poll, 250, 5000);
        if (int.TryParse(PrefAlertTempBox.Text, out int temp)) p.AlertTempC = Math.Clamp(temp, 40, 115);
        if (int.TryParse(PrefAlertCpuBox.Text, out int cpu)) p.AlertCpuPct = Math.Clamp(cpu, 50, 100);
        if (int.TryParse(PrefAlertGpuBox.Text, out int gpu)) p.AlertGpuPct = Math.Clamp(gpu, 50, 100);
        if (int.TryParse(PrefAlertRamBox.Text, out int ram)) p.AlertRamPct = Math.Clamp(ram, 50, 100);
        if (int.TryParse(PrefAlertDiskBox.Text, out int disk)) p.AlertDiskFreePct = Math.Clamp(disk, 1, 50);
        p.AlertSound = GetSelectedComboTag(PrefAlertSoundCombo, "none");

        p.DashShowCpu = PrefDashCpu.IsChecked == true;
        p.DashShowGpu = PrefDashGpu.IsChecked == true;
        p.DashShowRam = PrefDashRam.IsChecked == true;
        p.DashShowFps = PrefDashFps.IsChecked == true;
        p.DashShowCharts = PrefDashCharts.IsChecked == true;
        p.DashShowDrives = PrefDashDrives.IsChecked == true;

        ApplyDashboardWidgetVisibility();
        StartupManagerService.SetSelfStartup(p.LaunchAtWindowsStartup, p.StartMinimizedOnWindowsStartup);
        _hwMonitor.Configure(p);
        SaveAllConfig();
        if (SavePrefsBtn != null) SavePrefsBtn.Tag = null;

        SetStatus(_loc.IsSpanish ? "Preferencias guardadas correctamente." : "Preferences saved successfully.");
    }

    private void ApplyDashboardWidgetVisibility()
    {
        var p = _state.Preferences;
        DashCpuCard.Visibility = p.DashShowCpu ? Visibility.Visible : Visibility.Collapsed;
        DashGpuCard.Visibility = p.DashShowGpu ? Visibility.Visible : Visibility.Collapsed;
        DashRamCard.Visibility = p.DashShowRam ? Visibility.Visible : Visibility.Collapsed;
        DashFpsCard.Visibility = p.DashShowFps ? Visibility.Visible : Visibility.Collapsed;
        DashChartsCard.Visibility = p.DashShowCharts ? Visibility.Visible : Visibility.Collapsed;
        DashDrivesCard.Visibility = p.DashShowDrives ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OpenLogFile_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!File.Exists(_configService.LogFilePath))
                File.WriteAllText(_configService.LogFilePath, string.Empty);
            Process.Start(new ProcessStartInfo { FileName = _configService.LogFilePath, UseShellExecute = true });
        }
        catch { }
    }

    private void GlassOpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (GlassOpacityPercentText != null)
            GlassOpacityPercentText.Text = $"{(int)Math.Round(e.NewValue * 100)}%";
        if (_isInitializing) return;
        ApplyCrystalThemeAndOpacity(_state.Preferences.AccentTheme, e.NewValue, saveNow: true);
    }

    private void ThemeWindowsBlue_Click(object sender, RoutedEventArgs e) =>
        ApplyCrystalThemeAndOpacity("WindowsBlue", GlassOpacitySlider.Value, saveNow: true);

    private void ThemeNebula_Click(object sender, RoutedEventArgs e) =>
        ApplyCrystalThemeAndOpacity("PurpleNebula", GlassOpacitySlider.Value, saveNow: true);

    private void ThemeDark_Click(object sender, RoutedEventArgs e) =>
        ApplyCrystalThemeAndOpacity("MidnightDark", GlassOpacitySlider.Value, saveNow: true);

    private void ThemeCyan_Click(object sender, RoutedEventArgs e) =>
        ApplyCrystalThemeAndOpacity("ArcticCyan", GlassOpacitySlider.Value, saveNow: true);

    private void ThemeWindowsAccent_Click(object sender, RoutedEventArgs e) =>
        ApplyCrystalThemeAndOpacity("WindowsAccent", GlassOpacitySlider.Value, saveNow: true);

    private void ThemeLiquidGlass_Click(object sender, RoutedEventArgs e) =>
        ApplyCrystalThemeAndOpacity("LiquidGlass", GlassOpacitySlider.Value, saveNow: true);

    private void RootWindowGrid_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_pendingLiquidGlassMode || LiquidGlassCursorBrush == null || LiquidGlassCursorSheen == null)
            return;

        double w = RootWindowGrid.ActualWidth;
        double h = RootWindowGrid.ActualHeight;
        if (w <= 0 || h <= 0) return;

        var pt = e.GetPosition(RootWindowGrid);
        var center = new System.Windows.Point(Math.Clamp(pt.X / w, 0.0, 1.0), Math.Clamp(pt.Y / h, 0.0, 1.0));
        LiquidGlassCursorBrush.Center = center;
        LiquidGlassCursorBrush.GradientOrigin = center;
        LiquidGlassCursorSheen.Opacity = 1.0;
    }

    private void RootWindowGrid_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (LiquidGlassCursorSheen != null)
            LiquidGlassCursorSheen.Opacity = 0.0;
    }

    private static LinearGradientBrush CreateGradient(System.Windows.Point start, System.Windows.Point end, params (double Offset, string Hex)[] stops)
    {
        var brush = new LinearGradientBrush { StartPoint = start, EndPoint = end };
        foreach (var (offset, hex) in stops)
        {
            var col = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
            brush.GradientStops.Add(new GradientStop(col, offset));
        }
        return brush;
    }

    private static System.Windows.Media.Color GetWindowsSystemAccentColor()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM");
            object? raw = key?.GetValue("AccentColor");
            if (raw is int signedVal)
            {
                uint val = unchecked((uint)signedVal);
                byte r = (byte)(val & 0xFF);
                byte g = (byte)((val >> 8) & 0xFF);
                byte b = (byte)((val >> 16) & 0xFF);
                if (r + g + b > 24)
                    return System.Windows.Media.Color.FromRgb(r, g, b);
            }
        }
        catch { }

        try
        {
            var glass = SystemParameters.WindowGlassColor;
            if (glass.R + glass.G + glass.B > 24)
                return System.Windows.Media.Color.FromRgb(glass.R, glass.G, glass.B);
        }
        catch { }

        return System.Windows.Media.Color.FromRgb(56, 189, 248);
    }

    private static System.Windows.Media.Color BlendColor(System.Windows.Media.Color a, System.Windows.Media.Color b, double t)
    {
        t = Math.Clamp(t, 0.0, 1.0);
        return System.Windows.Media.Color.FromRgb(
            (byte)Math.Clamp(a.R + (b.R - a.R) * t, 0, 255),
            (byte)Math.Clamp(a.G + (b.G - a.G) * t, 0, 255),
            (byte)Math.Clamp(a.B + (b.B - a.B) * t, 0, 255));
    }

    private void ApplyCrystalThemeAndOpacity(string themeName, double opacity, bool saveNow)
    {
        opacity = Math.Clamp(opacity, 0.15, 0.95);
        byte a = (byte)Math.Clamp(opacity * 255, 38, 242);

        uint tintBgr;
        System.Windows.Media.Color primaryAccent, strongAccent, borderAccent, hoverBorderAccent, softBgAccent, rowSelectBgAccent, btnGradStart, btnGradEnd, modalBg;

        switch (themeName)
        {
            case "LiquidGlass":
            {
                byte aGlass = (byte)Math.Clamp(opacity * 255 * 0.78, 28, 215);
                GradStop1.Color = System.Windows.Media.Color.FromArgb(aGlass, 34, 46, 66);
                GradStop2.Color = System.Windows.Media.Color.FromArgb(aGlass, 22, 32, 48);
                GradStop3.Color = System.Windows.Media.Color.FromArgb(aGlass, 26, 36, 56);
                tintBgr = 0x362C22;
                primaryAccent = System.Windows.Media.Color.FromRgb(224, 242, 254);
                strongAccent = System.Windows.Media.Color.FromRgb(56, 189, 248);
                borderAccent = System.Windows.Media.Color.FromArgb(168, 224, 242, 254);
                hoverBorderAccent = System.Windows.Media.Color.FromArgb(242, 255, 255, 255);
                softBgAccent = System.Windows.Media.Color.FromArgb(56, 186, 230, 253);
                rowSelectBgAccent = System.Windows.Media.Color.FromArgb(70, 56, 189, 248);
                btnGradStart = System.Windows.Media.Color.FromArgb(216, 56, 189, 248);
                btnGradEnd = System.Windows.Media.Color.FromArgb(216, 99, 102, 241);
                modalBg = System.Windows.Media.Color.FromArgb(230, 18, 26, 43);
                break;
            }

            case "WindowsAccent":
            {
                var win = GetWindowsSystemAccentColor();
                double lum = 0.299 * win.R + 0.587 * win.G + 0.114 * win.B;
                // Keep primaryAccent crisp and luminous on dark glass even if the user chose a deep Windows accent
                primaryAccent = lum < 120 ? BlendColor(win, Colors.White, 0.35) : win;
                strongAccent = BlendColor(win, System.Windows.Media.Color.FromRgb(10, 14, 24), 0.18);

                var darkBase = System.Windows.Media.Color.FromRgb(11, 16, 28);
                var g1 = BlendColor(darkBase, win, 0.32);
                var g2 = BlendColor(darkBase, win, 0.22);
                var g3 = BlendColor(darkBase, win, 0.13);

                GradStop1.Color = System.Windows.Media.Color.FromArgb(a, g1.R, g1.G, g1.B);
                GradStop2.Color = System.Windows.Media.Color.FromArgb(a, g2.R, g2.G, g2.B);
                GradStop3.Color = System.Windows.Media.Color.FromArgb(a, g3.R, g3.G, g3.B);
                tintBgr = ((uint)g2.B << 16) | ((uint)g2.G << 8) | g2.R;

                var lightAccent = BlendColor(primaryAccent, Colors.White, 0.32);
                borderAccent = System.Windows.Media.Color.FromArgb(128, primaryAccent.R, primaryAccent.G, primaryAccent.B);
                hoverBorderAccent = System.Windows.Media.Color.FromArgb(215, lightAccent.R, lightAccent.G, lightAccent.B);
                softBgAccent = System.Windows.Media.Color.FromArgb(58, primaryAccent.R, primaryAccent.G, primaryAccent.B);
                rowSelectBgAccent = System.Windows.Media.Color.FromArgb(68, strongAccent.R, strongAccent.G, strongAccent.B);
                btnGradStart = primaryAccent;
                btnGradEnd = BlendColor(strongAccent, System.Windows.Media.Color.FromRgb(8, 12, 24), 0.25);
                var mBg = BlendColor(darkBase, win, 0.16);
                modalBg = System.Windows.Media.Color.FromArgb(242, mBg.R, mBg.G, mBg.B);
                break;
            }

            case "PurpleNebula":
                GradStop1.Color = System.Windows.Media.Color.FromArgb(a, 59, 29, 94);
                GradStop2.Color = System.Windows.Media.Color.FromArgb(a, 43, 25, 77);
                GradStop3.Color = System.Windows.Media.Color.FromArgb(a, 21, 25, 54);
                tintBgr = 0x36192B;
                primaryAccent = System.Windows.Media.Color.FromRgb(192, 132, 252);
                strongAccent = System.Windows.Media.Color.FromRgb(147, 51, 234);
                borderAccent = System.Windows.Media.Color.FromArgb(115, 192, 132, 252);
                hoverBorderAccent = System.Windows.Media.Color.FromArgb(205, 216, 180, 254);
                softBgAccent = System.Windows.Media.Color.FromArgb(56, 168, 85, 247);
                rowSelectBgAccent = System.Windows.Media.Color.FromArgb(64, 168, 85, 247);
                btnGradStart = System.Windows.Media.Color.FromRgb(147, 51, 234);
                btnGradEnd = System.Windows.Media.Color.FromRgb(79, 70, 229);
                modalBg = System.Windows.Media.Color.FromArgb(242, 30, 22, 56);
                break;

            case "MidnightDark":
                GradStop1.Color = System.Windows.Media.Color.FromArgb(a, 18, 22, 34);
                GradStop2.Color = System.Windows.Media.Color.FromArgb(a, 14, 18, 28);
                GradStop3.Color = System.Windows.Media.Color.FromArgb(a, 10, 13, 21);
                tintBgr = 0x1E1410;
                primaryAccent = System.Windows.Media.Color.FromRgb(148, 163, 184);
                strongAccent = System.Windows.Media.Color.FromRgb(71, 85, 105);
                borderAccent = System.Windows.Media.Color.FromArgb(115, 148, 163, 184);
                hoverBorderAccent = System.Windows.Media.Color.FromArgb(210, 203, 213, 225);
                softBgAccent = System.Windows.Media.Color.FromArgb(56, 100, 116, 139);
                rowSelectBgAccent = System.Windows.Media.Color.FromArgb(68, 71, 85, 105);
                btnGradStart = System.Windows.Media.Color.FromRgb(71, 85, 105);
                btnGradEnd = System.Windows.Media.Color.FromRgb(30, 41, 59);
                modalBg = System.Windows.Media.Color.FromArgb(242, 15, 20, 32);
                break;

            case "ArcticCyan":
                GradStop1.Color = System.Windows.Media.Color.FromArgb(a, 14, 58, 78);
                GradStop2.Color = System.Windows.Media.Color.FromArgb(a, 15, 40, 64);
                GradStop3.Color = System.Windows.Media.Color.FromArgb(a, 11, 22, 44);
                tintBgr = 0x4E3A0E;
                primaryAccent = System.Windows.Media.Color.FromRgb(34, 211, 238);
                strongAccent = System.Windows.Media.Color.FromRgb(8, 145, 178);
                borderAccent = System.Windows.Media.Color.FromArgb(115, 34, 211, 238);
                hoverBorderAccent = System.Windows.Media.Color.FromArgb(210, 103, 232, 249);
                softBgAccent = System.Windows.Media.Color.FromArgb(56, 6, 182, 212);
                rowSelectBgAccent = System.Windows.Media.Color.FromArgb(64, 8, 145, 178);
                btnGradStart = System.Windows.Media.Color.FromRgb(8, 145, 178);
                btnGradEnd = System.Windows.Media.Color.FromRgb(15, 118, 110);
                modalBg = System.Windows.Media.Color.FromArgb(242, 11, 31, 46);
                break;

            default:
                themeName = "WindowsBlue";
                GradStop1.Color = System.Windows.Media.Color.FromArgb(a, 16, 48, 104);
                GradStop2.Color = System.Windows.Media.Color.FromArgb(a, 14, 38, 86);
                GradStop3.Color = System.Windows.Media.Color.FromArgb(a, 11, 25, 58);
                tintBgr = 0x56260E;
                primaryAccent = System.Windows.Media.Color.FromRgb(56, 189, 248);
                strongAccent = System.Windows.Media.Color.FromRgb(2, 132, 199);
                borderAccent = System.Windows.Media.Color.FromArgb(115, 56, 189, 248);
                hoverBorderAccent = System.Windows.Media.Color.FromArgb(215, 125, 211, 252);
                softBgAccent = System.Windows.Media.Color.FromArgb(56, 56, 189, 248);
                rowSelectBgAccent = System.Windows.Media.Color.FromArgb(64, 2, 132, 199);
                btnGradStart = System.Windows.Media.Color.FromRgb(2, 132, 199);
                btnGradEnd = System.Windows.Media.Color.FromRgb(29, 78, 216);
                modalBg = System.Windows.Media.Color.FromArgb(242, 12, 25, 56);
                break;
        }

        bool isLiquidGlass = themeName == "LiquidGlass";
        var res = System.Windows.Application.Current.Resources;
        res["ThemeAccentPrimaryBrush"] = new SolidColorBrush(primaryAccent);
        res["ThemeAccentStrongBrush"] = new SolidColorBrush(strongAccent);
        res["ThemeAccentBorderBrush"] = new SolidColorBrush(borderAccent);
        res["ThemeAccentHoverBorderBrush"] = new SolidColorBrush(hoverBorderAccent);
        res["ThemeAccentSoftBgBrush"] = new SolidColorBrush(softBgAccent);
        res["ThemeAccentRowSelectBgBrush"] = new SolidColorBrush(rowSelectBgAccent);
        res["ThemeModalBgBrush"] = new SolidColorBrush(modalBg);
        res["ThemeAccentButtonFillBrush"] = new LinearGradientBrush(btnGradStart, btnGradEnd, new System.Windows.Point(0, 0), new System.Windows.Point(1, 1));

        if (isLiquidGlass)
        {
            var topLeft = new System.Windows.Point(0, 0);
            var botRight = new System.Windows.Point(1, 1);
            var bot = new System.Windows.Point(0, 1);
            var right = new System.Windows.Point(1, 0);

            res["ThemeGlassBorderBrush"] = CreateGradient(topLeft, botRight,
                (0.0, "#E8FFFFFF"), (0.22, "#88A5F3FC"), (0.50, "#38CBD5E1"), (0.78, "#78C4B5FD"), (1.0, "#D8FFFFFF"));
            res["ThemeCardBgBrush"] = CreateGradient(topLeft, bot,
                (0.0, "#30FFFFFF"), (0.18, "#1A1E293B"), (0.85, "#260F172A"), (1.0, "#26CBD5E1"));
            res["ThemeCardBorderBrush"] = CreateGradient(topLeft, botRight,
                (0.0, "#AAFFFFFF"), (0.24, "#46BAE6FD"), (0.50, "#28FFFFFF"), (0.76, "#48DDD6FE"), (1.0, "#8CFFFFFF"));
            res["ThemeTitleBarBgBrush"] = CreateGradient(topLeft, bot,
                (0.0, "#32FFFFFF"), (0.50, "#18FFFFFF"), (1.0, "#0EFFFFFF"));
            res["ThemeSidebarBgBrush"] = CreateGradient(topLeft, right,
                (0.0, "#24FFFFFF"), (0.55, "#121E293B"), (1.0, "#1AFFFFFF"));
            res["ThemeControlBgBrush"] = CreateGradient(topLeft, bot,
                (0.0, "#34FFFFFF"), (0.42, "#181E293B"), (1.0, "#241E293B"));
            res["ThemeControlHoverBgBrush"] = CreateGradient(topLeft, bot,
                (0.0, "#4CFFFFFF"), (0.45, "#2A334155"), (1.0, "#361E293B"));
            res["ThemeControlBorderBrush"] = CreateGradient(topLeft, botRight,
                (0.0, "#9EFFFFFF"), (0.30, "#48BAE6FD"), (0.65, "#3AFFFFFF"), (1.0, "#78FFFFFF"));
            res["ThemePopupBgBrush"] = CreateGradient(topLeft, botRight,
                (0.0, "#E8141D2E"), (0.50, "#DC0E1624"), (1.0, "#EA162033"));
            res["ThemeSpecularSheenBrush"] = CreateGradient(topLeft, bot,
                (0.0, "#3CFFFFFF"), (0.55, "#12FFFFFF"), (1.0, "#00FFFFFF"));
        }
        else
        {
            res["ThemeGlassBorderBrush"] = new SolidColorBrush(borderAccent);
            res["ThemeCardBgBrush"] = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x22, 0x0F, 0x17, 0x2A));
            res["ThemeCardBorderBrush"] = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF));
            res["ThemeTitleBarBgBrush"] = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF));
            res["ThemeSidebarBgBrush"] = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
            res["ThemeControlBgBrush"] = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x28, 0x0F, 0x17, 0x2A));
            res["ThemeControlHoverBgBrush"] = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x40, 0x1E, 0x29, 0x3B));
            res["ThemeControlBorderBrush"] = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x46, 0xFF, 0xFF, 0xFF));
            res["ThemePopupBgBrush"] = new SolidColorBrush(modalBg);
            res["ThemeSpecularSheenBrush"] = System.Windows.Media.Brushes.Transparent;
        }

        if (LiquidGlassBackdropLayer != null)
            LiquidGlassBackdropLayer.Visibility = isLiquidGlass ? Visibility.Visible : Visibility.Collapsed;
        if (LiquidGlassChromeLayer != null)
            LiquidGlassChromeLayer.Visibility = isLiquidGlass ? Visibility.Visible : Visibility.Collapsed;
        if (!isLiquidGlass && LiquidGlassCursorSheen != null)
            LiquidGlassCursorSheen.Opacity = 0.0;
        if (RootGlassBorder != null)
            RootGlassBorder.BorderThickness = isLiquidGlass ? new Thickness(1.5) : new Thickness(1);

        HighlightThemeButton(BtnThemeWindowsBlue, themeName == "WindowsBlue", primaryAccent, borderAccent);
        HighlightThemeButton(BtnThemeNebula, themeName == "PurpleNebula", primaryAccent, borderAccent);
        HighlightThemeButton(BtnThemeDark, themeName == "MidnightDark", primaryAccent, borderAccent);
        HighlightThemeButton(BtnThemeCyan, themeName == "ArcticCyan", primaryAccent, borderAccent);
        HighlightThemeButton(BtnThemeWindowsAccent, themeName == "WindowsAccent", primaryAccent, borderAccent);
        HighlightThemeButton(BtnThemeLiquidGlass, isLiquidGlass, primaryAccent, borderAccent);

        // Sync Media Controls & custom WPF System Tray flyouts with the active Crystal Appearance theme
        var islandBgDark = System.Windows.Media.Color.FromRgb(GradStop3.Color.R, GradStop3.Color.G, GradStop3.Color.B);
        _mediaIsland.SetThemeColors(primaryAccent, islandBgDark, isLiquidGlass);
        _trayHoverPopup.SetAccentColor(primaryAccent, isLiquidGlass);
        _trayContextMenu.SetAccentColor(primaryAccent, isLiquidGlass);
        _iconsExplorerWindow?.ApplyCrystalTheme(GradStop1.Color, GradStop2.Color, GradStop3.Color, a, tintBgr, isLiquidGlass);

        _pendingAcrylicAlpha = a;
        _pendingAcrylicTintBgr = tintBgr;
        _pendingLiquidGlassMode = isLiquidGlass;

        // Always apply directly whenever HWND exists — no longer gated on _isWindowRevealed!
        AcrylicWindowHelper.EnableAcrylicBlur(this, a, tintBgr, isLiquidGlass);

        _state.Preferences.AccentTheme = themeName;
        _state.Preferences.GlassOpacity = opacity;
        if (saveNow) SaveAllConfig();
    }

    private static void HighlightThemeButton(
        System.Windows.Controls.Button? btn,
        bool isActive,
        System.Windows.Media.Color activeColor,
        System.Windows.Media.Color inactiveBorderColor)
    {
        if (btn == null) return;
        btn.BorderBrush = new SolidColorBrush(isActive ? activeColor : inactiveBorderColor);
        btn.BorderThickness = isActive ? new Thickness(1.8) : new Thickness(1);
    }

    // ==================== EXPANDED SYSTEM TRAY ====================

    private void SetupSystemTray()
    {
        try
        {
            System.Drawing.Icon? icon = null;
            try
            {
                var resStream = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"))?.Stream;
                if (resStream != null)
                {
                    using (resStream)
                        icon = new System.Drawing.Icon(resStream);
                }
            }
            catch { }

            if (icon == null && !string.IsNullOrWhiteSpace(Environment.ProcessPath))
            {
                try { icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath); } catch { }
            }

            icon ??= System.Drawing.SystemIcons.Application;

            // Wire custom dark WPF right-click menu events
            _trayContextMenu.OpenAppRequested += BringToFrontFromSecondInstance;
            _trayContextMenu.QuickJumpRequested += section =>
            {
                switch (section)
                {
                    case "Monitor": JumpToSection(NavMonitor); break;
                    case "Blocked": JumpToSection(NavBlockedTasks); break;
                    case "Hosts": JumpToSection(NavHosts); break;
                    case "Startup": JumpToSection(NavStartup); break;
                    case "Services": JumpToSection(NavServicesOptimizer); break;
                    case "Firewall": JumpToSection(NavFirewall); break;
                    case "Mods": JumpToSection(NavWindowsMods); break;
                    case "Preferences": JumpToSection(NavPreferences); break;
                }
            };
            _trayContextMenu.ToggleBlockerRequested += () => ToggleEngine_Click(this, new RoutedEventArgs());
            _trayContextMenu.ToggleOverlayRequested += ToggleFpsOverlay;
            _trayContextMenu.SetOverlayLayoutRequested += mode =>
            {
                _state.Preferences.Overlay.LayoutMode = mode;
                SyncOverlayControlsFromPrefs();
                _fpsOverlay.ApplySettings(_state.Preferences.Overlay);
                SaveAllConfig();
            };
            _trayContextMenu.ToggleOverlayLockRequested += () =>
            {
                _state.Preferences.Overlay.ClickThrough = !_state.Preferences.Overlay.ClickThrough;
                SyncOverlayControlsFromPrefs();
                _fpsOverlay.ApplySettings(_state.Preferences.Overlay);
                UpdateTrayCheckStates();
                SaveAllConfig();
            };
            _trayContextMenu.ToggleModRequested += modKey =>
            {
                switch (modKey)
                {
                    case "Translucent":
                        ModTranslucentSwitch.IsChecked = !_state.Preferences.Mods.TranslucentWindowsEnabled;
                        ModTranslucentSwitch_Click(this, new RoutedEventArgs());
                        break;
                    case "TaskbarHover":
                        ModTaskbarHoverSwitch.IsChecked = !_state.Preferences.Mods.TaskbarHoverFadeEnabled;
                        ModTaskbarHoverSwitch_Click(this, new RoutedEventArgs());
                        break;
                    case "Media":
                        ModIslandMediaSwitch.IsChecked = !_state.Preferences.Mods.IslandMediaEnabled;
                        ModIslandMediaSwitch_Click(this, new RoutedEventArgs());
                        break;
                    case "MediaLock":
                        _state.Preferences.Mods.IslandClickThrough = !_state.Preferences.Mods.IslandClickThrough;
                        ModIslandClickThroughCheck.IsChecked = _state.Preferences.Mods.IslandClickThrough;
                        if (_state.Preferences.Mods.IslandMediaEnabled)
                            _mediaIsland.ApplySettings(_state.Preferences.Mods, _state.Preferences.Mods.IslandClickThrough);
                        UpdateTrayCheckStates();
                        SaveAllConfig();
                        break;
                    case "Dock":
                        ModDockSwitch.IsChecked = !_state.Preferences.Mods.GamerDockEnabled;
                        ModDockSwitch_Click(this, new RoutedEventArgs());
                        break;
                }
            };
            _trayContextMenu.CheckUpdatesRequested += () =>
            {
                if (_availableUpdate != null && _availableUpdate.IsUpdateAvailable)
                    _ = ConfirmAndApplyUpdateAsync(_availableUpdate);
                else
                {
                    JumpToSection(NavAbout);
                    _ = CheckForUpdatesAsync(userInitiated: true);
                }
            };
            _trayContextMenu.OpenKofiRequested += () => OpenUrl(KofiUrl);
            _trayContextMenu.ExitAppRequested += ExitApplicationCleanly;

            // Hover watcher timer for the custom WPF TrayHoverPopupWindow
            _trayHoverTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(85) };
            _trayHoverTimer.Tick += TrayHoverTimer_Tick;

            // Leave Text empty & ContextMenuStrip null so native OS tooltip/WinForms menu never overlap our custom WPF flyouts
            _trayIcon = new Forms.NotifyIcon
            {
                Icon = icon,
                Text = string.Empty,
                Visible = true
            };

            _trayIcon.DoubleClick += (_, _) => Dispatcher.Invoke(() =>
            {
                DismissTrayHoverPopup();
                _trayContextMenu.Dismiss();
                BringToFrontFromSecondInstance();
            });

            _trayIcon.MouseDown += (_, _) => Dispatcher.BeginInvoke(DismissTrayHoverPopup);

            _trayIcon.MouseUp += (_, e) =>
            {
                if (e.Button == Forms.MouseButtons.Right)
                {
                    var pos = Forms.Control.MousePosition;
                    Dispatcher.BeginInvoke(() =>
                    {
                        DismissTrayHoverPopup();
                        _trayContextMenu.ShowAtCursor(pos, BuildTrayMenuSnapshot());
                        _batteryMonitor.TriggerRefreshAsync();
                    });
                }
            };

            _trayIcon.MouseMove += (_, _) =>
            {
                var pos = Forms.Control.MousePosition;
                Dispatcher.BeginInvoke(() =>
                {
                    if (_trayContextMenu.IsVisible)
                    {
                        DismissTrayHoverPopup();
                        return;
                    }

                    _lastTrayCursorPx = pos;
                    _lastTrayMouseMoveUtc = DateTime.UtcNow;
                    if (_trayHoverEnterUtc == DateTime.MinValue)
                        _trayHoverEnterUtc = DateTime.UtcNow;

                    if (_trayHoverTimer != null && !_trayHoverTimer.IsEnabled)
                        _trayHoverTimer.Start();
                });
            };
        }
        catch { }
    }

    private void TrayHoverTimer_Tick(object? sender, EventArgs e)
    {
        if (_trayContextMenu.IsVisible || Forms.Control.MouseButtons != Forms.MouseButtons.None)
        {
            DismissTrayHoverPopup();
            return;
        }

        var cur = Forms.Control.MousePosition;
        int dx = Math.Abs(cur.X - _lastTrayCursorPx.X);
        int dy = Math.Abs(cur.Y - _lastTrayCursorPx.Y);
        double msSinceMove = (DateTime.UtcNow - _lastTrayMouseMoveUtc).TotalMilliseconds;
        double msHovering = (DateTime.UtcNow - _trayHoverEnterUtc).TotalMilliseconds;

        // Cursor moved away from the tray icon -> close popup immediately
        if (dx > 26 || dy > 26 || (msSinceMove > 140 && (dx > 16 || dy > 16)))
        {
            DismissTrayHoverPopup();
            return;
        }

        // Brief dwell threshold (~160ms) so fast cursor swipes across the taskbar never flicker
        if (msHovering >= 160)
        {
            bool wasVisible = _trayHoverPopup.IsVisible;
            RefreshTrayHoverPopupData(_lastHwSnap);
            _trayHoverPopup.ShowNearCursor(_lastTrayCursorPx);
            if (!wasVisible)
                _batteryMonitor.TriggerRefreshAsync();
        }
    }

    private void DismissTrayHoverPopup()
    {
        _trayHoverEnterUtc = DateTime.MinValue;
        _trayHoverTimer?.Stop();
        _trayHoverPopup.HideSmooth();
    }

    private void RefreshTrayHoverPopupData(HardwareSnapshot? m)
    {
        int blockedCount = _taskGroups.SelectMany(g => g.Tasks).Sum(t => t.BlockedCount) + _ungroupedTasks.Sum(t => t.BlockedCount);
        var mods = _state.Preferences.Mods;
        int activeMods = (mods.TranslucentWindowsEnabled ? 1 : 0)
                         + (mods.TaskbarHoverFadeEnabled ? 1 : 0)
                         + (mods.IslandMediaEnabled ? 1 : 0)
                         + (mods.GamerDockEnabled ? 1 : 0);

        _trayHoverPopup.UpdateData(
            m,
            _batteryMonitor.GetCachedBatteries(),
            _engine.IsRunning,
            blockedCount,
            _firewallBlockedCount,
            _state.Preferences.Overlay.Enabled,
            activeMods,
            _loc.IsSpanish);
    }

    private TrayMenuSnapshot BuildTrayMenuSnapshot()
    {
        var mods = _state.Preferences.Mods;
        var ov = _state.Preferences.Overlay;
        return new TrayMenuSnapshot
        {
            Hardware = _lastHwSnap,
            Batteries = _batteryMonitor.GetCachedBatteries(),
            IsSpanish = _loc.IsSpanish,
            VersionText = "v1.1.28",
            AvailableUpdateTag = _availableUpdate is { IsUpdateAvailable: true } ? _availableUpdate.TagName : null,
            BlockerRunning = _engine.IsRunning,
            OverlayEnabled = ov.Enabled,
            OverlayLocked = ov.ClickThrough,
            OverlayLayoutMode = ov.LayoutMode,
            ModTranslucent = mods.TranslucentWindowsEnabled,
            ModTaskbarHover = mods.TaskbarHoverFadeEnabled,
            ModMediaControls = mods.IslandMediaEnabled,
            ModMediaLocked = mods.IslandClickThrough,
            ModGamerDock = mods.GamerDockEnabled
        };
    }

    private void JumpToSection(System.Windows.Controls.RadioButton nav)
    {
        nav.IsChecked = true;
        BringToFrontFromSecondInstance();
    }

    private void UpdateTrayCheckStates()
    {
        if (_trayHoverPopup.IsVisible)
            RefreshTrayHoverPopupData(_lastHwSnap);
    }

    // ==================== LANGUAGE, WINDOW CHROME & CLEAN EXIT ====================

    private System.ComponentModel.ICollectionView? _languageOptionsView;
    private bool _isSyncingLanguageList;

    private void InitializeLanguageSelector()
    {
        if (LanguageOptionsList == null) return;
        _languageOptionsView = System.Windows.Data.CollectionViewSource.GetDefaultView(FlagDrawingHelper.AllLanguages);
        _languageOptionsView.Filter = FilterLanguageOption;
        LanguageOptionsList.ItemsSource = _languageOptionsView;
        UpdateFlagVisual();
    }

    private bool FilterLanguageOption(object obj)
    {
        if (obj is not LanguageOption opt) return false;
        string q = LanguageSearchBox?.Text?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(q)) return true;
        return opt.NativeName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
               opt.EnglishName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
               opt.Code.Contains(q, StringComparison.OrdinalIgnoreCase) ||
               opt.ShortCode.Contains(q, StringComparison.OrdinalIgnoreCase);
    }

    private void LanguageFlagBtn_Click(object sender, RoutedEventArgs e)
    {
        if (LanguageDropdownPopup == null) return;
        bool open = !LanguageDropdownPopup.IsOpen;
        if (open)
        {
            if (LanguageSearchBox != null) LanguageSearchBox.Text = string.Empty;
            if (LanguageSearchPlaceholder != null) LanguageSearchPlaceholder.Visibility = Visibility.Visible;
            _languageOptionsView?.Refresh();
            UpdateFlagVisual();
        }
        LanguageDropdownPopup.IsOpen = open;
        if (open) LanguageSearchBox?.Focus();
    }

    private void LanguageSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (LanguageSearchPlaceholder != null)
            LanguageSearchPlaceholder.Visibility = string.IsNullOrEmpty(LanguageSearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        _languageOptionsView?.Refresh();
    }

    private void LanguageOptionsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isSyncingLanguageList) return;
        if (LanguageOptionsList.SelectedItem is not LanguageOption opt) return;

        if (LanguageDropdownPopup != null)
            LanguageDropdownPopup.IsOpen = false;

        _loc.CurrentLanguage = opt.Code;
        _state.Preferences.Language = _loc.CurrentLanguage;
        SaveAllConfig();
    }

    private void OnLanguageChanged(string lang)
    {
        UpdateFlagVisual();
        if (_trayHoverPopup.IsVisible)
            RefreshTrayHoverPopupData(_lastHwSnap);

        foreach (var g in _taskGroups) g.RefreshSummaries();
        foreach (var t in _ungroupedTasks) t.RefreshLocalization();
        foreach (var f in _firewallItems) f.RefreshLocalization();
        foreach (var s in _startupEntries) s.RefreshLocalization();
        RefreshServicesOptimizerLocalization();

        UpdateSearchBarVisibilityAndPlaceholder();
        UpdateEngineStatusUi();
        UpdateFirewallStatusSummary();
    }

    private void UpdateFlagVisual()
    {
        var current = _loc.CurrentLanguageOption;
        if (CurrentLanguageFlagImage != null)
            CurrentLanguageFlagImage.Source = current.Flag;
        if (LanguageCodeText != null)
            LanguageCodeText.Text = current.ShortCode;

        _isSyncingLanguageList = true;
        try
        {
            foreach (var opt in FlagDrawingHelper.AllLanguages)
                opt.IsSelected = string.Equals(opt.Code, current.Code, StringComparison.OrdinalIgnoreCase);

            if (LanguageOptionsList != null)
                LanguageOptionsList.SelectedItem = current;
        }
        finally
        {
            _isSyncingLanguageList = false;
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) MaximizeWindow_Click(sender, e);
        else try { DragMove(); } catch { }
    }

    private void MinimizeWindow_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void MaximizeWindow_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void CloseWindow_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (!_isReallyClosing && _state.Preferences.MinimizeToTrayOnClose)
        {
            e.Cancel = true;
            ShowInTaskbar = false;
            Hide();
            return;
        }

        CleanupAllResources();
    }

    private void ExitApplicationCleanly()
    {
        _isReallyClosing = true;
        CleanupAllResources();
        System.Windows.Application.Current.Shutdown();
    }

    private void CleanupAllResources()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero) UnregisterHotKey(hwnd, HOTKEY_TOGGLE_OVERLAY);
            _hwndSource?.RemoveHook(WndProcHook);
        }
        catch { }

        try { _engine.Dispose(); } catch { }
        try { _hwMonitor.Dispose(); } catch { }
        try { _batteryMonitor.Dispose(); } catch { }
        try { _translucentMod.Dispose(); } catch { }
        try { _taskbarHoverMod.Dispose(); } catch { }
        try { _mediaIsland.StopMod(); _mediaIsland.Close(); } catch { }
        try { _gamerDock.StopMod(); _gamerDock.Close(); } catch { }
        try { _trayHoverTimer?.Stop(); } catch { }
        try { _trayHoverPopup.Close(); } catch { }
        try { _trayContextMenu.Close(); } catch { }
        try { _fpsOverlay.Close(); } catch { }
        try { _iconsExplorerWindow?.Close(); } catch { }
        try { if (_trayIcon != null) { _trayIcon.Visible = false; _trayIcon.Dispose(); } } catch { }
    }

    private void OpenKofi_Click(object sender, RoutedEventArgs e) => OpenUrl(KofiUrl);
    private void OpenGithub_Click(object sender, RoutedEventArgs e) => OpenUrl(GithubRepoUrl);

    // ==================== IN-APP GITHUB AUTO-UPDATER & PAWNIO HELPER ====================

    private void HeaderUpdateBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_availableUpdate != null && _availableUpdate.IsUpdateAvailable)
            _ = ConfirmAndApplyUpdateAsync(_availableUpdate);
        else
            _ = CheckForUpdatesAsync(userInitiated: true);
    }

    private void CheckForUpdates_Click(object sender, RoutedEventArgs e)
    {
        if (_availableUpdate != null && _availableUpdate.IsUpdateAvailable)
            _ = ConfirmAndApplyUpdateAsync(_availableUpdate);
        else
            _ = CheckForUpdatesAsync(userInitiated: true);
    }

    private async Task CheckForUpdatesAsync(bool userInitiated)
    {
        if (_isUpdating) return;
        bool es = _loc.IsSpanish;

        if (userInitiated)
        {
            AboutUpdateBtn.IsEnabled = false;
            AboutUpdateStatusPanel.Visibility = Visibility.Visible;
            AboutUpdateProgressBar.Visibility = Visibility.Collapsed;
            AboutUpdateStatusText.Text = es
                ? "Consultando GitHub Releases..."
                : "Checking GitHub Releases...";
            SetStatus(AboutUpdateStatusText.Text);
        }

        var result = await AppUpdaterService.CheckForUpdateAsync();

        if (userInitiated)
            AboutUpdateBtn.IsEnabled = true;

        if (!result.Success)
        {
            if (userInitiated)
            {
                AboutUpdateStatusPanel.Visibility = Visibility.Visible;
                AboutUpdateStatusText.Text = es
                    ? $"No se pudo comprobar actualizaciones ({result.ErrorMessage})."
                    : $"Could not check for updates ({result.ErrorMessage}).";
                SetStatus(AboutUpdateStatusText.Text);
            }
            return;
        }

        if (result.IsUpdateAvailable)
        {
            _availableUpdate = result;
            HeaderUpdateLabel.Text = $"⬇ {result.TagName}";
            HeaderUpdateBtn.Visibility = Visibility.Visible;
            AboutUpdateBtn.Content = es
                ? $"⬇ Actualizar a {result.TagName}"
                : $"⬇ Update to {result.TagName}";
            AboutUpdateStatusPanel.Visibility = Visibility.Visible;
            AboutUpdateStatusText.Text = es
                ? $"Nueva versión disponible: {result.TagName} (actual: v{result.CurrentVersion}). Haz clic para descargar y reemplazar el .exe automáticamente."
                : $"New version available: {result.TagName} (current: v{result.CurrentVersion}). Click to download and replace GamerCP.exe automatically.";
            SetStatus(es ? $"Actualización disponible: {result.TagName}" : $"Update available: {result.TagName}");

            if (userInitiated)
                await ConfirmAndApplyUpdateAsync(result);
        }
        else if (userInitiated)
        {
            _availableUpdate = null;
            HeaderUpdateBtn.Visibility = Visibility.Collapsed;
            AboutUpdateStatusPanel.Visibility = Visibility.Visible;
            AboutUpdateStatusText.Text = es
                ? $"Ya tienes la última versión instalada (v{result.CurrentVersion})."
                : $"You are already on the latest version (v{result.CurrentVersion}).";
            SetStatus(AboutUpdateStatusText.Text);
        }
    }

    private async Task ConfirmAndApplyUpdateAsync(UpdateCheckResult info)
    {
        if (_isUpdating) return;
        bool es = _loc.IsSpanish;

        double mb = info.AssetSizeBytes > 0 ? info.AssetSizeBytes / (1024.0 * 1024.0) : 0;
        string sizeHint = mb > 0 ? $" ({mb:F1} MB)" : "";
        string prompt = es
            ? $"¿Deseas actualizar Gamer CP de v{info.CurrentVersion} a {info.TagName}{sizeHint}?\n\nGamer CP descargará el nuevo ejecutable directamente desde GitHub, reemplazará el .exe en su ubicación actual y se reiniciará automáticamente."
            : $"Update Gamer CP from v{info.CurrentVersion} to {info.TagName}{sizeHint}?\n\nGamer CP will download the new portable executable directly from GitHub, replace your current .exe in-place, and relaunch automatically.";

        var answer = System.Windows.MessageBox.Show(
            this,
            prompt,
            es ? "Actualizar Gamer CP" : "Update Gamer CP",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (answer != MessageBoxResult.Yes) return;

        _isUpdating = true;
        HeaderUpdateBtn.IsEnabled = false;
        AboutUpdateBtn.IsEnabled = false;
        AboutUpdateStatusPanel.Visibility = Visibility.Visible;
        AboutUpdateProgressBar.Visibility = Visibility.Visible;
        AboutUpdateProgressBar.Value = 0;

        var progress = new Progress<double>(pct =>
        {
            AboutUpdateProgressBar.Value = pct;
            string msg = es
                ? $"Descargando Gamer CP {info.TagName}... {pct:F0}%"
                : $"Downloading Gamer CP {info.TagName}... {pct:F0}%";
            AboutUpdateStatusText.Text = msg;
            HeaderUpdateLabel.Text = $"⬇ {pct:F0}%";
            SetStatus(msg);
        });

        var (ok, message) = await AppUpdaterService.DownloadAndStageUpdateAsync(info, progress);

        if (ok)
        {
            AboutUpdateStatusText.Text = es
                ? $"Instalando {info.TagName} y reiniciando..."
                : $"Applying {info.TagName} and restarting...";
            SetStatus(AboutUpdateStatusText.Text);
            SaveAllConfig();
            ExitApplicationCleanly();
        }
        else
        {
            _isUpdating = false;
            HeaderUpdateBtn.IsEnabled = true;
            HeaderUpdateLabel.Text = $"⬇ {info.TagName}";
            AboutUpdateBtn.IsEnabled = true;
            AboutUpdateProgressBar.Visibility = Visibility.Collapsed;
            AboutUpdateStatusText.Text = es
                ? $"Error al actualizar: {message}"
                : $"Update failed: {message}";
            SetStatus(AboutUpdateStatusText.Text);
        }
    }

    private async void InstallPawnIo_Click(object sender, RoutedEventArgs e)
    {
        bool es = _loc.IsSpanish;
        CpuPawnIoInstallBtn.IsEnabled = false;
        SetStatus(es
            ? "Descargando instalador oficial de PawnIO desde GitHub..."
            : "Downloading official PawnIO installer from GitHub...");

        var (ok, msg) = await AppUpdaterService.DownloadAndRunPawnIoInstallerAsync();
        CpuPawnIoInstallBtn.IsEnabled = true;

        _pawnIoInstalled = HardwareMonitorService.IsPawnIoInstalled();
        if (_pawnIoInstalled)
        {
            CpuPawnIoBanner.Visibility = Visibility.Collapsed;
            _hwMonitor.ReinitializeSensors();
            SetStatus(es
                ? "PawnIO instalado. Recargando sensores térmicos de CPU..."
                : "PawnIO installed. Reloading direct CPU thermal sensors...");
            LogActivity("PawnIO driver installed — CPU MSR sensors reloaded.");
        }
        else if (!ok)
        {
            SetStatus(es
                ? $"No se pudo ejecutar el instalador automáticamente ({msg}). Abriendo página oficial..."
                : $"Could not launch installer automatically ({msg}). Opening official releases page...");
            OpenUrl(AppUpdaterService.PawnIoReleasesPageUrl);
        }
        else
        {
            SetStatus(es
                ? "Instalador finalizado. Si acabas de instalar PawnIO, reinicia Gamer CP para activar los sensores."
                : "Installer finished. If PawnIO was just installed, relaunch Gamer CP to activate sensors.");
        }
    }

    private static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true }); } catch { }
    }

    private void SetStatus(string message) => StatusBarMessageText.Text = message;

    private void LogActivity(string message)
    {
        string line = $"[{DateTime.Now:HH:mm:ss}] {message}";
        ActivityFeedListBox.Items.Insert(0, line);
        while (ActivityFeedListBox.Items.Count > 150)
            ActivityFeedListBox.Items.RemoveAt(ActivityFeedListBox.Items.Count - 1);
    }

    private void SaveAllConfig()
    {
        _state.TaskGroups = _taskGroups.ToList();
        _state.UngroupedTasks = _ungroupedTasks.ToList();
        _configService.SaveState(_state);
    }

    private static void SelectComboByTag(System.Windows.Controls.ComboBox combo, string tag)
    {
        foreach (var item in combo.Items)
        {
            if (item is ComboBoxItem ci && string.Equals(ci.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedItem = ci;
                return;
            }
        }
        if (combo.Items.Count > 0) combo.SelectedIndex = 0;
    }

    private static string GetSelectedComboTag(System.Windows.Controls.ComboBox combo, string fallback) =>
        (combo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? fallback;
}
