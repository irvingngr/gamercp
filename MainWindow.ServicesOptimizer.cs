using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using GamerCP.Models;
using GamerCP.Services;

namespace GamerCP;

public partial class MainWindow
{
    private readonly WindowsServicesOptimizerService _svcOptimizer = new();
    private readonly ObservableCollection<ServiceItemViewModel> _serviceItems = new();
    private readonly ObservableCollection<ServiceCustomGroupViewModel> _serviceGroups = new();
    private readonly ObservableCollection<ServiceItemViewModel> _addableServices = new();
    private readonly ObservableCollection<ServiceItemViewModel> _groupPickerServices = new();

    private ICollectionView? _serviceItemsView;
    private ICollectionView? _addableServicesView;
    private ICollectionView? _groupPickerServicesView;

    private List<WindowsServicesOptimizerService.ScannedSystemService> _lastScannedServices = new();
    private string _activeServiceGroupFilterId = string.Empty;
    private ServiceItemViewModel? _editingServiceVm;
    private ServiceCustomGroup? _editingServiceGroup;
    private bool _isSyncingServiceControls;

    private void InitializeServicesOptimizerUi()
    {
        WindowsServicesOptimizerService.EnsureInitializedState(_state.ServicesOptimizer);

        _serviceItemsView = CollectionViewSource.GetDefaultView(_serviceItems);
        _serviceItemsView.Filter = FilterServiceItem;
        _serviceItemsView.SortDescriptions.Add(new SortDescription(nameof(ServiceItemViewModel.IsInstalled), ListSortDirection.Descending));
        _serviceItemsView.SortDescriptions.Add(new SortDescription(nameof(ServiceItemViewModel.DisplayName), ListSortDirection.Ascending));
        ServicesOptimizerListBox.ItemsSource = _serviceItemsView;

        SvcGroupsItemsControl.ItemsSource = _serviceGroups;

        _addableServicesView = CollectionViewSource.GetDefaultView(_addableServices);
        _addableServicesView.Filter = FilterAddableServiceItem;
        AddSvcInstalledList.ItemsSource = _addableServicesView;

        _groupPickerServicesView = CollectionViewSource.GetDefaultView(_groupPickerServices);
        _groupPickerServicesView.Filter = FilterGroupPickerServiceItem;
        SvcGroupAvailableList.ItemsSource = _groupPickerServicesView;

        SyncServicesOptimizerControlsFromState();
        _ = RefreshServicesOptimizerAsync(forceRescan: true);
    }

    private void SyncServicesOptimizerControlsFromState()
    {
        _isSyncingServiceControls = true;
        try
        {
            var s = _state.ServicesOptimizer;
            ToggleSvcReadAll.IsChecked = s.ShowAllWindowsServices;
            ToggleSvcHideUninstalled.IsChecked = s.HideUninstalledServices;

            SvcProfileDefaultBtn.IsChecked = s.ActiveProfile == ServiceOptimizerProfile.Default;
            SvcProfileSafeBtn.IsChecked = s.ActiveProfile == ServiceOptimizerProfile.Safe;
            SvcProfileTweakedBtn.IsChecked = s.ActiveProfile == ServiceOptimizerProfile.Tweaked;
            SvcProfileExtremeBtn.IsChecked = s.ActiveProfile == ServiceOptimizerProfile.Extreme;
            SvcProfileCustomBtn.IsChecked = s.ActiveProfile == ServiceOptimizerProfile.Custom;

            RebuildServiceGroupsUi();
        }
        finally
        {
            _isSyncingServiceControls = false;
        }
    }

    private async Task RefreshServicesOptimizerAsync(bool forceRescan)
    {
        try
        {
            if (forceRescan || _lastScannedServices.Count == 0)
            {
                _lastScannedServices = await Task.Run(() => _svcOptimizer.ScanAllInstalledServices());
            }

            RebuildServiceItemsFromScan();
        }
        catch (Exception ex)
        {
            LogActivity($"Services Optimizer scan error: {ex.Message}");
        }
    }

    private void RebuildServiceItemsFromScan()
    {
        var optState = _state.ServicesOptimizer;
        WindowsServicesOptimizerService.EnsureInitializedState(optState);

        var scanMap = new Dictionary<string, WindowsServicesOptimizerService.ScannedSystemService>(StringComparer.OrdinalIgnoreCase);
        var baseMap = new Dictionary<string, List<WindowsServicesOptimizerService.ScannedSystemService>>(StringComparer.OrdinalIgnoreCase);

        foreach (var scanned in _lastScannedServices)
        {
            scanMap[scanned.ServiceName] = scanned;
            string baseName = WindowsServicesCatalog.NormalizeBaseServiceName(scanned.ServiceName);
            if (!baseMap.TryGetValue(baseName, out var list))
            {
                list = new List<WindowsServicesOptimizerService.ScannedSystemService>();
                baseMap[baseName] = list;
            }
            list.Add(scanned);
        }

        _serviceItems.Clear();
        var addedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1. Add all configured/imported rules (expanding per-user _LUID templates if matching installed instances exist)
        foreach (var rule in optState.CustomRules.Values.ToList())
        {
            if (rule.IsHiddenByUser) continue;

            if (scanMap.TryGetValue(rule.ServiceName, out var exact))
            {
                AddViewModelRow(rule, exact);
                addedKeys.Add(exact.ServiceName);
                continue;
            }

            string baseName = WindowsServicesCatalog.NormalizeBaseServiceName(rule.ServiceName);
            if (baseMap.TryGetValue(baseName, out var matches) && matches.Count > 0)
            {
                foreach (var match in matches)
                {
                    if (!addedKeys.Add(match.ServiceName)) continue;
                    var ruleForInstance = optState.CustomRules.TryGetValue(match.ServiceName, out var specific)
                        ? specific
                        : CreateDerivedInstanceRule(match.ServiceName, rule);
                    optState.CustomRules[match.ServiceName] = ruleForInstance;
                    AddViewModelRow(ruleForInstance, match);
                }
            }
            else
            {
                // Not installed on this PC
                var vm = new ServiceItemViewModel(rule, optState.ActiveProfile)
                {
                    IsInstalled = false,
                    RunState = ServiceRunState.NotInstalled,
                    CurrentStartMode = ServiceStartModeOption.KeepCurrent,
                    IsProtected = false
                };
                _serviceItems.Add(vm);
            }
        }

        // 2. When "Read All Windows Services" is enabled, append every remaining Win32 service on this machine
        if (optState.ShowAllWindowsServices)
        {
            foreach (var scanned in _lastScannedServices)
            {
                if (!addedKeys.Add(scanned.ServiceName)) continue;

                if (!optState.CustomRules.TryGetValue(scanned.ServiceName, out var rule))
                {
                    var cat = WindowsServicesCatalog.FindEntry(scanned.ServiceName);
                    rule = new PersistedServiceRule
                    {
                        ServiceName = scanned.ServiceName,
                        DisplayNameHint = scanned.DisplayName,
                        DescriptionHint = scanned.Description,
                        Vendor = scanned.Vendor,
                        IsMarked = false, // Auto-discovered extra OS services start unchecked for safety
                        DefaultStart = scanned.StartMode,
                        SafeStart = cat?.SafeMode ?? scanned.StartMode,
                        TweakedStart = cat?.TweakedMode ?? scanned.StartMode,
                        ExtremeStart = cat?.ExtremeMode ?? scanned.StartMode,
                        BackupStart = optState.InitialBackups.TryGetValue(scanned.ServiceName, out var bkp)
                            ? bkp
                            : ServiceStartModeOption.KeepCurrent,
                        IsCriticalWarning = WindowsServicesCatalog.CriticalServiceNames.Contains(scanned.ServiceName)
                    };
                }

                AddViewModelRow(rule, scanned);
            }
        }

        RefreshGroupCountersAndView();
    }

    private void AddViewModelRow(PersistedServiceRule rule, WindowsServicesOptimizerService.ScannedSystemService scanned)
    {
        var optState = _state.ServicesOptimizer;
        if (!string.IsNullOrWhiteSpace(scanned.DisplayName))
            rule.DisplayNameHint = scanned.DisplayName;
        if (!string.IsNullOrWhiteSpace(scanned.Description) && string.IsNullOrWhiteSpace(rule.DescriptionHint))
            rule.DescriptionHint = scanned.Description;
        if (!string.IsNullOrWhiteSpace(scanned.Vendor))
            rule.Vendor = scanned.Vendor;

        if (rule.BackupStart == ServiceStartModeOption.KeepCurrent &&
            optState.InitialBackups.TryGetValue(scanned.ServiceName, out var savedBkp))
        {
            rule.BackupStart = savedBkp;
        }

        var vm = new ServiceItemViewModel(rule, optState.ActiveProfile)
        {
            DisplayName = scanned.DisplayName,
            Description = string.IsNullOrWhiteSpace(scanned.Description) ? rule.DescriptionHint : scanned.Description,
            Vendor = scanned.Vendor,
            IsInstalled = true,
            RunState = scanned.RunState,
            CurrentStartMode = scanned.StartMode,
            IsProtected = scanned.IsProtected
        };
        _serviceItems.Add(vm);
    }

    private static PersistedServiceRule CreateDerivedInstanceRule(string instanceName, PersistedServiceRule template)
    {
        var clone = template.Clone();
        clone.ServiceName = instanceName;
        return clone;
    }

    private void RebuildServiceGroupsUi()
    {
        _serviceGroups.Clear();
        foreach (var grp in _state.ServicesOptimizer.CustomGroups)
        {
            var gvm = new ServiceCustomGroupViewModel(grp)
            {
                IsSelected = string.Equals(_activeServiceGroupFilterId, grp.Id, StringComparison.OrdinalIgnoreCase)
            };
            _serviceGroups.Add(gvm);
        }
        UpdateAllGroupChipVisual();
    }

    private void UpdateAllGroupChipVisual()
    {
        if (BtnSvcGroupAll == null) return;
        bool allSelected = string.IsNullOrEmpty(_activeServiceGroupFilterId);
        BtnSvcGroupAll.BorderThickness = allSelected ? new Thickness(1.5) : new Thickness(1);
        BtnSvcGroupAll.Opacity = allSelected ? 1.0 : 0.78;
    }

    private void RefreshGroupCountersAndView()
    {
        foreach (var gvm in _serviceGroups)
        {
            gvm.IsSelected = string.Equals(_activeServiceGroupFilterId, gvm.Id, StringComparison.OrdinalIgnoreCase);
            gvm.RefreshCounts(_serviceItems);
        }
        UpdateAllGroupChipVisual();
        _serviceItemsView?.Refresh();
        UpdateServicesSummaryBar();
    }

    private bool FilterServiceItem(object obj)
    {
        if (obj is not ServiceItemViewModel item) return false;

        if (_state.ServicesOptimizer.HideUninstalledServices && !item.IsInstalled)
            return false;

        if (!string.IsNullOrEmpty(_activeServiceGroupFilterId))
        {
            var grp = _state.ServicesOptimizer.CustomGroups.FirstOrDefault(g => g.Id == _activeServiceGroupFilterId);
            if (grp != null)
            {
                string norm = WindowsServicesCatalog.NormalizeBaseServiceName(item.ServiceName);
                bool inGroup = grp.ServiceNames.Any(s =>
                    s.Equals(item.ServiceName, StringComparison.OrdinalIgnoreCase) ||
                    WindowsServicesCatalog.NormalizeBaseServiceName(s).Equals(norm, StringComparison.OrdinalIgnoreCase));
                if (!inGroup) return false;
            }
        }

        if (NavServicesOptimizer?.IsChecked == true && GlobalSearchBox != null && !string.IsNullOrWhiteSpace(GlobalSearchBox.Text))
        {
            string q = GlobalSearchBox.Text.Trim();
            return item.ServiceName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                   item.DisplayName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                   item.Description.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                   item.Vendor.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                   item.StatusText.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                   item.CurrentStartText.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                   item.TargetStartText.Contains(q, StringComparison.OrdinalIgnoreCase);
        }

        return true;
    }

    private void UpdateServicesSummaryBar()
    {
        if (SvcSummaryText == null) return;
        int totalVisible = _serviceItemsView?.Cast<object>().Count() ?? 0;
        int installed = _serviceItems.Count(s => s.IsInstalled);
        int marked = _serviceItems.Count(s => s.IsInstalled && s.IsMarked);
        int pending = _serviceItems.Count(s => s.IsMarked && s.HasPendingChange);
        int locked = _serviceItems.Count(s => s.IsInstalled && s.IsProtected);
        SvcSummaryText.Text =
            $"Showing {totalVisible} · Installed: {installed} · Marked: {marked} · Pending changes: {pending} · Locked ACL: {locked}";

        if (SvcApplyBtn != null)
            SvcApplyBtn.Tag = pending > 0 ? "Dirty" : null;
    }

    // ==================== PROFILE & TOGGLE HANDLERS ====================

    private void SvcProfileRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (_isSyncingServiceControls || sender is not System.Windows.Controls.RadioButton rb) return;
        var profile = rb.Tag?.ToString() switch
        {
            "Default" => ServiceOptimizerProfile.Default,
            "Tweaked" => ServiceOptimizerProfile.Tweaked,
            "Extreme" => ServiceOptimizerProfile.Extreme,
            "Custom" => ServiceOptimizerProfile.Custom,
            _ => ServiceOptimizerProfile.Safe
        };

        _state.ServicesOptimizer.ActiveProfile = profile;
        foreach (var item in _serviceItems)
            item.RefreshLocalization(profile);

        RefreshGroupCountersAndView();
        SaveAllConfig();
    }

    private void SvcReadAllToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_isSyncingServiceControls) return;
        _state.ServicesOptimizer.ShowAllWindowsServices = ToggleSvcReadAll.IsChecked == true;
        SaveAllConfig();
        _ = RefreshServicesOptimizerAsync(forceRescan: _lastScannedServices.Count == 0);
    }

    private void SvcHideUninstalledToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_isSyncingServiceControls) return;
        _state.ServicesOptimizer.HideUninstalledServices = ToggleSvcHideUninstalled.IsChecked == true;
        SaveAllConfig();
        RefreshGroupCountersAndView();
    }

    private async void SvcRefreshBtn_Click(object sender, RoutedEventArgs e)
    {
        await RefreshServicesOptimizerAsync(forceRescan: true);
    }

    private void SvcCheckAllBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_serviceItemsView == null) return;
        var items = _serviceItemsView.Cast<ServiceItemViewModel>().ToList();
        foreach (var item in items)
        {
            item.IsMarked = true;
            _state.ServicesOptimizer.CustomRules[item.ServiceName] = item.Rule;
        }
        SaveAllConfig();
        UpdateServicesSummaryBar();
    }

    private void SvcUncheckAllBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_serviceItemsView == null) return;
        var items = _serviceItemsView.Cast<ServiceItemViewModel>().ToList();
        foreach (var item in items)
        {
            item.IsMarked = false;
            _state.ServicesOptimizer.CustomRules[item.ServiceName] = item.Rule;
        }
        SaveAllConfig();
        UpdateServicesSummaryBar();
    }

    private void SvcRowMarkCheck_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.CheckBox cb && cb.DataContext is ServiceItemViewModel vm)
            _state.ServicesOptimizer.CustomRules[vm.ServiceName] = vm.Rule;
        SaveAllConfig();
        UpdateServicesSummaryBar();
    }

    // ==================== APPLY / RESTORE / PROTECT BATCH HANDLERS ====================

    private async void SvcApplyBtn_Click(object sender, RoutedEventArgs e)
    {
        var profile = _state.ServicesOptimizer.ActiveProfile;
        var targets = _serviceItems
            .Where(s => s.IsInstalled && s.IsMarked && s.TargetStartMode != ServiceStartModeOption.KeepCurrent)
            .ToList();

        if (targets.Count == 0)
        {
            System.Windows.MessageBox.Show("No installed marked services to apply.", "Services Optimizer",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        // Extra warning if user intentionally marked critical Windows core services to Disabled under Extreme
        var disabledCriticals = targets
            .Where(t => t.IsCritical && t.TargetStartMode == ServiceStartModeOption.Disabled)
            .Select(t => t.ServiceName)
            .ToList();
        if (disabledCriticals.Count > 0)
        {
            var confirmCrit = System.Windows.MessageBox.Show(
                $"Critical system services selected for Disable: {string.Join(", ", disabledCriticals)}.\n\nAre you sure you want to continue?",
                "Critical Services Warning",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (confirmCrit != MessageBoxResult.Yes) return;
        }

        int applied = 0, failed = 0;
        string? firstErr = null;

        await Task.Run(() =>
        {
            foreach (var item in targets)
            {
                // Persist user rules even for auto-discovered services when edited/applied
                _state.ServicesOptimizer.CustomRules[item.ServiceName] = item.Rule;

                var res = _svcOptimizer.ApplyStartupType(item.ServiceName, item.TargetStartMode, _state.ServicesOptimizer);
                if (res.Success) applied++;
                else
                {
                    failed++;
                    firstErr ??= res.Message;
                }
            }
        });

        _state.ServicesOptimizer.LastAppliedUtc = DateTime.UtcNow;
        SaveAllConfig();
        await RefreshServicesOptimizerAsync(forceRescan: true);

        LogActivity($"Services Optimizer ({profile}): Applied {applied} service(s), {failed} failed.");
        if (failed > 0)
        {
            System.Windows.MessageBox.Show(
                $"Applied {applied} service(s); {failed} could not be modified.\n\nFirst error: {firstErr}",
                "Services Optimizer",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private async void SvcRestoreBtn_Click(object sender, RoutedEventArgs e)
    {
        var targets = _serviceItems
            .Where(s => s.IsInstalled && s.IsMarked)
            .Select(s =>
            {
                var backup = _state.ServicesOptimizer.InitialBackups.TryGetValue(s.ServiceName, out var bkp)
                    ? bkp
                    : s.Rule.BackupStart;
                return (Item: s, Backup: backup);
            })
            .Where(x => x.Backup != ServiceStartModeOption.KeepCurrent)
            .ToList();

        if (targets.Count == 0)
        {
            System.Windows.MessageBox.Show(
                "No saved startup backups were found yet for the marked services.\nBackups are captured automatically before your first Apply.",
                "Restore Backup",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        int restored = 0, failed = 0;
        await Task.Run(() =>
        {
            foreach (var t in targets)
            {
                var res = _svcOptimizer.ApplyStartupType(t.Item.ServiceName, t.Backup, null);
                if (res.Success) restored++;
                else failed++;
            }
        });

        SaveAllConfig();
        await RefreshServicesOptimizerAsync(forceRescan: true);
        LogActivity($"Services Optimizer: Restored {restored} service backup(s), {failed} failed.");
    }

    private async void SvcProtectMarkedBtn_Click(object sender, RoutedEventArgs e) => await SetBatchProtectionAsync(true);
    private async void SvcUnprotectMarkedBtn_Click(object sender, RoutedEventArgs e) => await SetBatchProtectionAsync(false);

    private async Task SetBatchProtectionAsync(bool protect)
    {
        var targets = _serviceItems.Where(s => s.IsInstalled && s.IsMarked).ToList();
        if (targets.Count == 0) return;

        int ok = 0, fail = 0;
        await Task.Run(() =>
        {
            foreach (var item in targets)
            {
                var res = _svcOptimizer.SetServiceProtection(item.ServiceName, protect);
                if (res.Success) ok++;
                else fail++;
            }
        });

        await RefreshServicesOptimizerAsync(forceRescan: true);
        LogActivity($"Services ACL {(protect ? "Locked" : "Unlocked")}: {ok} ok, {fail} failed.");
    }

    // ==================== PER-ROW SERVICE ACTIONS ====================

    private async void SvcRowProtect_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button btn || btn.DataContext is not ServiceItemViewModel vm || !vm.IsInstalled)
            return;

        bool targetProtect = !vm.IsProtected;
        var res = await Task.Run(() => _svcOptimizer.SetServiceProtection(vm.ServiceName, targetProtect));
        if (!res.Success)
        {
            System.Windows.MessageBox.Show(res.Message, "Protect Service Settings", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        vm.IsProtected = _svcOptimizer.IsServiceProtected(vm.ServiceName);
        UpdateServicesSummaryBar();
        LogActivity(res.Message);
    }

    private async void SvcRowStart_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button btn || btn.DataContext is not ServiceItemViewModel vm || !vm.IsInstalled)
            return;
        var res = await Task.Run(() => _svcOptimizer.StartService(vm.ServiceName));
        if (!res.Success)
            System.Windows.MessageBox.Show(res.Message, vm.DisplayName, MessageBoxButton.OK, MessageBoxImage.Warning);
        await RefreshServicesOptimizerAsync(forceRescan: true);
    }

    private async void SvcRowStop_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button btn || btn.DataContext is not ServiceItemViewModel vm || !vm.IsInstalled)
            return;
        var res = await Task.Run(() => _svcOptimizer.StopService(vm.ServiceName));
        if (!res.Success)
            System.Windows.MessageBox.Show(res.Message, vm.DisplayName, MessageBoxButton.OK, MessageBoxImage.Warning);
        await RefreshServicesOptimizerAsync(forceRescan: true);
    }

    private async void SvcRowRestart_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button btn || btn.DataContext is not ServiceItemViewModel vm || !vm.IsInstalled)
            return;
        var res = await Task.Run(() => _svcOptimizer.RestartService(vm.ServiceName));
        if (!res.Success)
            System.Windows.MessageBox.Show(res.Message, vm.DisplayName, MessageBoxButton.OK, MessageBoxImage.Warning);
        await RefreshServicesOptimizerAsync(forceRescan: true);
    }

    private void SvcRowEdit_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button btn || btn.DataContext is not ServiceItemViewModel vm)
            return;

        _editingServiceVm = vm;
        _isSyncingServiceControls = true;
        try
        {
            SvcEditTitleText.Text = $"{vm.DisplayName} ({vm.ServiceName})";
            SvcEditDescText.Text = vm.Description;

            SelectModeCombo(SvcEditCurrentModeCombo, vm.IsInstalled ? vm.CurrentStartMode : vm.TargetStartMode, includeKeep: false);
            SelectModeCombo(SvcEditBackupModeCombo, vm.Rule.BackupStart, includeKeep: true);
            SelectModeCombo(SvcEditDefaultCombo, vm.Rule.DefaultStart, includeKeep: true);
            SelectModeCombo(SvcEditSafeCombo, vm.Rule.SafeStart, includeKeep: true);
            SelectModeCombo(SvcEditTweakedCombo, vm.Rule.TweakedStart, includeKeep: true);
            SelectModeCombo(SvcEditExtremeCombo, vm.Rule.ExtremeStart, includeKeep: true);
            SelectModeCombo(SvcEditCustomCombo, vm.Rule.CustomStart, includeKeep: true);

            SvcEditProtectCheck.IsChecked = vm.IsProtected;
            SvcEditProtectCheck.IsEnabled = vm.IsInstalled;
            if (SvcEditSaveBtn != null) SvcEditSaveBtn.Tag = null;
        }
        finally
        {
            _isSyncingServiceControls = false;
        }

        ServiceEditorModalOverlay.Visibility = Visibility.Visible;
    }

    private void SvcEditField_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isSyncingServiceControls || ServiceEditorModalOverlay?.Visibility != Visibility.Visible) return;
        if (SvcEditSaveBtn != null) SvcEditSaveBtn.Tag = "Dirty";
    }

    private void SvcEditField_Changed(object sender, RoutedEventArgs e)
    {
        if (_isSyncingServiceControls || ServiceEditorModalOverlay?.Visibility != Visibility.Visible) return;
        if (SvcEditSaveBtn != null) SvcEditSaveBtn.Tag = "Dirty";
    }

    private async void SvcEditSaveBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_editingServiceVm == null) return;
        var vm = _editingServiceVm;
        var rule = vm.Rule;

        var chosenCurrent = ReadModeCombo(SvcEditCurrentModeCombo, ServiceStartModeOption.Manual);
        rule.BackupStart = ReadModeCombo(SvcEditBackupModeCombo, ServiceStartModeOption.KeepCurrent);
        if (rule.BackupStart != ServiceStartModeOption.KeepCurrent)
            _state.ServicesOptimizer.InitialBackups[rule.ServiceName] = rule.BackupStart;

        rule.DefaultStart = ReadModeCombo(SvcEditDefaultCombo, rule.DefaultStart);
        rule.SafeStart = ReadModeCombo(SvcEditSafeCombo, rule.SafeStart);
        rule.TweakedStart = ReadModeCombo(SvcEditTweakedCombo, rule.TweakedStart);
        rule.ExtremeStart = ReadModeCombo(SvcEditExtremeCombo, rule.ExtremeStart);
        rule.CustomStart = ReadModeCombo(SvcEditCustomCombo, rule.CustomStart);
        rule.IsHiddenByUser = false;
        _state.ServicesOptimizer.CustomRules[rule.ServiceName] = rule;

        bool wantProtect = SvcEditProtectCheck.IsChecked == true;
        bool wasProtected = vm.IsProtected;

        if (SvcEditSaveBtn != null) SvcEditSaveBtn.Tag = null;
        ServiceEditorModalOverlay.Visibility = Visibility.Collapsed;
        _editingServiceVm = null;

        if (vm.IsInstalled)
        {
            await Task.Run(() =>
            {
                if (chosenCurrent != vm.CurrentStartMode)
                    _svcOptimizer.ApplyStartupType(vm.ServiceName, chosenCurrent, _state.ServicesOptimizer, preserveProtectionLock: false);
                if (wantProtect != wasProtected)
                    _svcOptimizer.SetServiceProtection(vm.ServiceName, wantProtect);
                else if (wantProtect)
                    _svcOptimizer.SetServiceProtection(vm.ServiceName, true);
            });
        }

        SaveAllConfig();
        await RefreshServicesOptimizerAsync(forceRescan: true);
    }

    private void SvcEditCancelBtn_Click(object sender, RoutedEventArgs e)
    {
        if (SvcEditSaveBtn != null) SvcEditSaveBtn.Tag = null;
        ServiceEditorModalOverlay.Visibility = Visibility.Collapsed;
        _editingServiceVm = null;
    }

    private void SvcRowRemove_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button btn || btn.DataContext is not ServiceItemViewModel vm)
            return;

        if (_state.ServicesOptimizer.CustomRules.TryGetValue(vm.ServiceName, out var rule))
        {
            rule.IsHiddenByUser = true;
            rule.IsMarked = false;
        }
        else
        {
            vm.Rule.IsHiddenByUser = true;
            vm.Rule.IsMarked = false;
            _state.ServicesOptimizer.CustomRules[vm.ServiceName] = vm.Rule;
        }

        _serviceItems.Remove(vm);
        SaveAllConfig();
        RefreshGroupCountersAndView();
    }

    // ==================== CUSTOM SERVICE GROUPS ====================

    private void SvcGroupAllBtn_Click(object sender, RoutedEventArgs e)
    {
        _activeServiceGroupFilterId = string.Empty;
        RefreshGroupCountersAndView();
    }

    private void SvcGroupChip_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not ServiceCustomGroupViewModel gvm) return;
        _activeServiceGroupFilterId = _activeServiceGroupFilterId == gvm.Id ? string.Empty : gvm.Id;
        RefreshGroupCountersAndView();
    }

    private async void SvcGroupEnableAll_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not FrameworkElement fe || fe.DataContext is not ServiceCustomGroupViewModel gvm) return;
        await ToggleCustomGroupServicesAsync(gvm.Model, enableGroup: true);
    }

    private async void SvcGroupDisableAll_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not FrameworkElement fe || fe.DataContext is not ServiceCustomGroupViewModel gvm) return;
        await ToggleCustomGroupServicesAsync(gvm.Model, enableGroup: false);
    }

    private async Task ToggleCustomGroupServicesAsync(ServiceCustomGroup grp, bool enableGroup)
    {
        var groupSet = new HashSet<string>(
            grp.ServiceNames.Select(WindowsServicesCatalog.NormalizeBaseServiceName),
            StringComparer.OrdinalIgnoreCase);

        var matched = _serviceItems.Where(item =>
            item.IsInstalled &&
            (groupSet.Contains(WindowsServicesCatalog.NormalizeBaseServiceName(item.ServiceName)) ||
             grp.ServiceNames.Contains(item.ServiceName, StringComparer.OrdinalIgnoreCase))).ToList();

        if (matched.Count == 0)
        {
            System.Windows.MessageBox.Show($"No installed services matched group \"{grp.Name}\".", "Service Group",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        int changed = 0;
        await Task.Run(() =>
        {
            foreach (var item in matched)
            {
                if (enableGroup)
                {
                    var target = _state.ServicesOptimizer.InitialBackups.TryGetValue(item.ServiceName, out var bkp) &&
                                 bkp != ServiceStartModeOption.KeepCurrent &&
                                 bkp != ServiceStartModeOption.Disabled
                        ? bkp
                        : (grp.EnableMode == ServiceStartModeOption.Disabled || grp.EnableMode == ServiceStartModeOption.KeepCurrent
                            ? ServiceStartModeOption.Manual
                            : grp.EnableMode);

                    var res = _svcOptimizer.ApplyStartupType(item.ServiceName, target, _state.ServicesOptimizer);
                    if (res.Success) changed++;
                    _svcOptimizer.StartService(item.ServiceName);
                }
                else
                {
                    _svcOptimizer.StopService(item.ServiceName);
                    var res = _svcOptimizer.ApplyStartupType(item.ServiceName, ServiceStartModeOption.Disabled, _state.ServicesOptimizer);
                    if (res.Success) changed++;
                }
            }
        });

        SaveAllConfig();
        await RefreshServicesOptimizerAsync(forceRescan: true);
        string verb = enableGroup ? "Enabled" : "Disabled";
        SetStatus($"Service Group \"{grp.Name}\": {verb} ({changed}/{matched.Count} service(s)).");
        LogActivity($"Service Group \"{grp.Name}\" -> {verb} ({changed}/{matched.Count} service(s)).");
    }

    private void SvcNewGroupBtn_Click(object sender, RoutedEventArgs e)
    {
        OpenServiceGroupEditor(null);
    }

    private void SvcGroupEdit_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not FrameworkElement fe || fe.DataContext is not ServiceCustomGroupViewModel gvm) return;
        OpenServiceGroupEditor(gvm.Model);
    }

    private void OpenServiceGroupEditor(ServiceCustomGroup? group)
    {
        _editingServiceGroup = group;
        _isSyncingServiceControls = true;
        try
        {
            SvcGroupNameBox.Text = group?.Name ?? string.Empty;
            SvcGroupDescBox.Text = group?.Description ?? string.Empty;
            SvcGroupServicesBox.Text = group != null ? string.Join(", ", group.ServiceNames) : string.Empty;
            SelectModeCombo(SvcGroupEnableModeCombo, group?.EnableMode ?? ServiceStartModeOption.Manual, includeKeep: false);
            SvcGroupDeleteBtn.Visibility = group != null ? Visibility.Visible : Visibility.Collapsed;

            _groupPickerServices.Clear();
            foreach (var svc in _serviceItems.Where(s => s.IsInstalled).OrderBy(s => s.DisplayName))
                _groupPickerServices.Add(svc);
            SvcGroupQuickAddBox.Text = string.Empty;
            _groupPickerServicesView?.Refresh();
            if (SvcGroupSaveBtn != null) SvcGroupSaveBtn.Tag = null;
        }
        finally
        {
            _isSyncingServiceControls = false;
        }

        ServiceGroupModalOverlay.Visibility = Visibility.Visible;
    }

    private void SvcGroupField_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isSyncingServiceControls || ServiceGroupModalOverlay?.Visibility != Visibility.Visible) return;
        if (SvcGroupSaveBtn != null) SvcGroupSaveBtn.Tag = "Dirty";
    }

    private void SvcGroupField_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isSyncingServiceControls || ServiceGroupModalOverlay?.Visibility != Visibility.Visible) return;
        if (SvcGroupSaveBtn != null) SvcGroupSaveBtn.Tag = "Dirty";
    }

    private bool FilterGroupPickerServiceItem(object obj)
    {
        if (obj is not ServiceItemViewModel s) return false;
        string q = SvcGroupQuickAddBox?.Text?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(q)) return true;
        return s.ServiceName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
               s.DisplayName.Contains(q, StringComparison.OrdinalIgnoreCase);
    }

    private void SvcGroupQuickAddBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _groupPickerServicesView?.Refresh();
    }

    private void SvcGroupPickService_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not ServiceItemViewModel vm) return;
        var existing = SvcGroupServicesBox.Text
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
        if (!existing.Contains(vm.ServiceName, StringComparer.OrdinalIgnoreCase))
        {
            existing.Add(vm.ServiceName);
            SvcGroupServicesBox.Text = string.Join(", ", existing);
            if (SvcGroupSaveBtn != null) SvcGroupSaveBtn.Tag = "Dirty";
        }
    }

    private void SvcGroupSaveBtn_Click(object sender, RoutedEventArgs e)
    {
        string name = SvcGroupNameBox.Text.Trim();
        if (string.IsNullOrEmpty(name))
        {
            System.Windows.MessageBox.Show("Please enter a group name.", "Service Group", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var svcs = SvcGroupServicesBox.Text
            .Split(new[] { ',', ';', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var enableMode = ReadModeCombo(SvcGroupEnableModeCombo, ServiceStartModeOption.Manual);

        if (_editingServiceGroup != null)
        {
            _editingServiceGroup.Name = name;
            _editingServiceGroup.Description = SvcGroupDescBox.Text.Trim();
            _editingServiceGroup.ServiceNames = svcs;
            _editingServiceGroup.EnableMode = enableMode;
        }
        else
        {
            _state.ServicesOptimizer.CustomGroups.Add(new ServiceCustomGroup
            {
                Id = "user-" + Guid.NewGuid().ToString("N")[..8],
                Name = name,
                Description = SvcGroupDescBox.Text.Trim(),
                IsBuiltIn = false,
                ServiceNames = svcs,
                EnableMode = enableMode
            });
        }

        if (SvcGroupSaveBtn != null) SvcGroupSaveBtn.Tag = null;
        ServiceGroupModalOverlay.Visibility = Visibility.Collapsed;
        _editingServiceGroup = null;
        SaveAllConfig();
        RebuildServiceGroupsUi();
        RefreshGroupCountersAndView();
    }

    private void SvcGroupDeleteBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_editingServiceGroup != null)
        {
            _state.ServicesOptimizer.CustomGroups.Remove(_editingServiceGroup);
            if (_activeServiceGroupFilterId == _editingServiceGroup.Id)
                _activeServiceGroupFilterId = string.Empty;
        }
        if (SvcGroupSaveBtn != null) SvcGroupSaveBtn.Tag = null;
        ServiceGroupModalOverlay.Visibility = Visibility.Collapsed;
        _editingServiceGroup = null;
        SaveAllConfig();
        RebuildServiceGroupsUi();
        RefreshGroupCountersAndView();
    }

    private void SvcGroupCancelBtn_Click(object sender, RoutedEventArgs e)
    {
        if (SvcGroupSaveBtn != null) SvcGroupSaveBtn.Tag = null;
        ServiceGroupModalOverlay.Visibility = Visibility.Collapsed;
        _editingServiceGroup = null;
    }

    // ==================== ADD SERVICE MODAL ====================

    private async void SvcAddServiceBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_lastScannedServices.Count == 0)
            _lastScannedServices = await Task.Run(() => _svcOptimizer.ScanAllInstalledServices());

        _addableServices.Clear();
        var visibleNames = new HashSet<string>(_serviceItems.Select(s => s.ServiceName), StringComparer.OrdinalIgnoreCase);

        foreach (var scanned in _lastScannedServices.OrderBy(s => s.DisplayName))
        {
            if (visibleNames.Contains(scanned.ServiceName)) continue;
            var rule = new PersistedServiceRule
            {
                ServiceName = scanned.ServiceName,
                DisplayNameHint = scanned.DisplayName,
                DescriptionHint = scanned.Description,
                Vendor = scanned.Vendor,
                IsMarked = true,
                DefaultStart = scanned.StartMode,
                SafeStart = scanned.StartMode,
                TweakedStart = ServiceStartModeOption.Manual,
                ExtremeStart = ServiceStartModeOption.Disabled,
                IsUserAdded = true,
                IsCriticalWarning = WindowsServicesCatalog.CriticalServiceNames.Contains(scanned.ServiceName)
            };
            _addableServices.Add(new ServiceItemViewModel(rule, _state.ServicesOptimizer.ActiveProfile)
            {
                DisplayName = scanned.DisplayName,
                Description = scanned.Description,
                Vendor = scanned.Vendor,
                IsInstalled = true,
                RunState = scanned.RunState,
                CurrentStartMode = scanned.StartMode
            });
        }

        AddSvcSearchBox.Text = string.Empty;
        _addableServicesView?.Refresh();
        AddServiceModalOverlay.Visibility = Visibility.Visible;
    }

    private bool FilterAddableServiceItem(object obj)
    {
        if (obj is not ServiceItemViewModel vm) return false;
        string q = AddSvcSearchBox?.Text?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(q)) return true;
        return vm.ServiceName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
               vm.DisplayName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
               vm.Vendor.Contains(q, StringComparison.OrdinalIgnoreCase);
    }

    private void AddSvcSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _addableServicesView?.Refresh();
    }

    private void AddSvcConfirmBtn_Click(object sender, RoutedEventArgs e)
    {
        var selected = AddSvcInstalledList.SelectedItems.Cast<ServiceItemViewModel>().ToList();
        if (selected.Count == 0 && AddSvcInstalledList.SelectedItem is ServiceItemViewModel single)
            selected.Add(single);

        if (selected.Count == 0) return;

        foreach (var vm in selected)
        {
            vm.Rule.IsHiddenByUser = false;
            vm.Rule.IsUserAdded = true;
            _state.ServicesOptimizer.CustomRules[vm.ServiceName] = vm.Rule;
        }

        AddServiceModalOverlay.Visibility = Visibility.Collapsed;
        SaveAllConfig();
        RebuildServiceItemsFromScan();
    }

    private void AddSvcCancelBtn_Click(object sender, RoutedEventArgs e)
    {
        AddServiceModalOverlay.Visibility = Visibility.Collapsed;
    }

    // ==================== IMPORT / EXPORT / RESET / TOOLS MENU ====================

    private void SvcToolsBtn_Click(object sender, RoutedEventArgs e)
    {
        SvcToolsPopup.IsOpen = !SvcToolsPopup.IsOpen;
    }

    private void SvcImportIniBtn_Click(object sender, RoutedEventArgs e)
    {
        SvcToolsPopup.IsOpen = false;
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Import Easy Service Optimizer (.ini)",
            Filter = "INI Service Lists (*.ini)|*.ini|All files (*.*)|*.*"
        };
        if (dlg.ShowDialog(this) != true) return;

        try
        {
            int count = WindowsServicesOptimizerService.ImportEsoIni(dlg.FileName, _state.ServicesOptimizer);
            if (count == 0)
            {
                System.Windows.MessageBox.Show("No valid Easy Service Optimizer [Services_NT*] entries were found in the selected .ini file.",
                    "Import ESO .ini", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            SaveAllConfig();
            RebuildServiceItemsFromScan();
            LogActivity($"Imported {count} ESO service rule(s) into Gamer CP configuration.");
            System.Windows.MessageBox.Show(
                $"Imported {count} service rule(s) cleanly into Gamer CP settings.\nYou no longer need to keep the .ini file alongside Gamer CP.",
                "Import Successful",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"Import error: {ex.Message}", "Import ESO .ini", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void SvcExportIniBtn_Click(object sender, RoutedEventArgs e)
    {
        SvcToolsPopup.IsOpen = false;
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Export Service List (.ini)",
            FileName = "GamerCP_Services.ini",
            Filter = "INI Service Lists (*.ini)|*.ini"
        };
        if (dlg.ShowDialog(this) != true) return;

        try
        {
            WindowsServicesOptimizerService.ExportEsoIni(dlg.FileName, _serviceItems.Select(s => s.Rule));
            LogActivity($"Exported service list to {Path.GetFileName(dlg.FileName)}.");
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"Export error: {ex.Message}", "Export .ini", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void SvcExportRegBtn_Click(object sender, RoutedEventArgs e)
    {
        SvcToolsPopup.IsOpen = false;
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Export Current Services State as Registry Backup (.reg)",
            FileName = $"GamerCP_Services_Backup_{DateTime.Now:yyyyMMdd}.reg",
            Filter = "Windows Registry File (*.reg)|*.reg"
        };
        if (dlg.ShowDialog(this) != true) return;

        try
        {
            WindowsServicesOptimizerService.ExportRegBackup(dlg.FileName, _serviceItems);
            LogActivity($"Exported Registry backup to {Path.GetFileName(dlg.FileName)}.");
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"Export error: {ex.Message}", "Export .reg", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void SvcResetListBtn_Click(object sender, RoutedEventArgs e)
    {
        SvcToolsPopup.IsOpen = false;
        var res = System.Windows.MessageBox.Show(
            "Reset the Services Optimizer list & custom groups back to the built-in Windows 10/11 (25H2) + ESO default catalog?\n(Your initial Windows service backups remain safe.)",
            "Reset Service List",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (res != MessageBoxResult.Yes) return;

        var preservedBackups = _state.ServicesOptimizer.InitialBackups;
        _state.ServicesOptimizer = new ServicesOptimizerState
        {
            InitialBackups = preservedBackups,
            ShowAllWindowsServices = _state.ServicesOptimizer.ShowAllWindowsServices,
            HideUninstalledServices = _state.ServicesOptimizer.HideUninstalledServices,
            ActiveProfile = _state.ServicesOptimizer.ActiveProfile
        };
        WindowsServicesOptimizerService.EnsureInitializedState(_state.ServicesOptimizer);
        _activeServiceGroupFilterId = string.Empty;
        SaveAllConfig();
        SyncServicesOptimizerControlsFromState();
        RebuildServiceItemsFromScan();
        LogActivity("Services Optimizer reset to built-in catalog.");
    }

    private void SvcOpenConfigFolderBtn_Click(object sender, RoutedEventArgs e)
    {
        SvcToolsPopup.IsOpen = false;
        try
        {
            string folder = _configService.ConfigFolderPath;
            if (!Directory.Exists(folder)) Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{_configService.StatePath}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            LogActivity($"Open config folder error: {ex.Message}");
        }
    }

    private void SvcOpenServicesMscBtn_Click(object sender, RoutedEventArgs e)
    {
        SvcToolsPopup.IsOpen = false;
        try
        {
            Process.Start(new ProcessStartInfo("services.msc") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            LogActivity($"Open services.msc error: {ex.Message}");
        }
    }

    private void RefreshServicesOptimizerLocalization()
    {
        foreach (var item in _serviceItems)
            item.RefreshLocalization(_state.ServicesOptimizer.ActiveProfile);
        foreach (var grp in _serviceGroups)
            grp.RefreshCounts(_serviceItems);
        UpdateServicesSummaryBar();
    }

    private static void SelectModeCombo(System.Windows.Controls.ComboBox combo, ServiceStartModeOption mode, bool includeKeep)
    {
        string targetTag = mode.ToString();
        foreach (ComboBoxItem item in combo.Items)
        {
            if (string.Equals(item.Tag?.ToString(), targetTag, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedItem = item;
                return;
            }
        }
        if (combo.Items.Count > 0)
            combo.SelectedIndex = includeKeep ? 0 : 1;
    }

    private static ServiceStartModeOption ReadModeCombo(System.Windows.Controls.ComboBox combo, ServiceStartModeOption fallback)
    {
        if (combo.SelectedItem is ComboBoxItem cbi &&
            Enum.TryParse<ServiceStartModeOption>(cbi.Tag?.ToString(), out var parsed))
            return parsed;
        return fallback;
    }
}
