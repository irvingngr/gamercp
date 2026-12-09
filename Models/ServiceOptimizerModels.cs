using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using GamerCP.Services;
using MediaBrush = System.Windows.Media.Brush;
using MediaColor = System.Windows.Media.Color;
using MediaSolidColorBrush = System.Windows.Media.SolidColorBrush;

namespace GamerCP.Models;

public enum ServiceStartModeOption
{
    KeepCurrent = 1,
    Automatic = 2,
    Manual = 3,
    Disabled = 4,
    AutomaticDelayed = 5
}

public enum ServiceOptimizerProfile
{
    Default = 0,
    Safe = 1,
    Tweaked = 2,
    Extreme = 3,
    Custom = 4
}

public enum ServiceRunState
{
    Unknown = 0,
    NotInstalled = 1,
    Stopped = 2,
    Running = 3,
    Paused = 4,
    StartPending = 5,
    StopPending = 6,
    ContinuePending = 7,
    PausePending = 8
}

public class PersistedServiceRule
{
    public string ServiceName { get; set; } = string.Empty;
    public string DisplayNameHint { get; set; } = string.Empty;
    public string DescriptionHint { get; set; } = string.Empty;
    public string Vendor { get; set; } = "Windows";
    public bool IsMarked { get; set; } = true;
    public ServiceStartModeOption DefaultStart { get; set; } = ServiceStartModeOption.Manual;
    public ServiceStartModeOption SafeStart { get; set; } = ServiceStartModeOption.Manual;
    public ServiceStartModeOption TweakedStart { get; set; } = ServiceStartModeOption.Manual;
    public ServiceStartModeOption ExtremeStart { get; set; } = ServiceStartModeOption.Manual;
    public ServiceStartModeOption CustomStart { get; set; } = ServiceStartModeOption.KeepCurrent;
    public ServiceStartModeOption BackupStart { get; set; } = ServiceStartModeOption.KeepCurrent;
    public bool IsUserAdded { get; set; }
    public bool IsHiddenByUser { get; set; }
    public bool IsCriticalWarning { get; set; }

    public ServiceStartModeOption GetTargetFor(ServiceOptimizerProfile profile) => profile switch
    {
        ServiceOptimizerProfile.Default => DefaultStart,
        ServiceOptimizerProfile.Safe => SafeStart,
        ServiceOptimizerProfile.Tweaked => TweakedStart,
        ServiceOptimizerProfile.Extreme => ExtremeStart,
        ServiceOptimizerProfile.Custom => CustomStart,
        _ => SafeStart
    };

    public void SetTargetFor(ServiceOptimizerProfile profile, ServiceStartModeOption mode)
    {
        switch (profile)
        {
            case ServiceOptimizerProfile.Default:
                DefaultStart = mode;
                break;
            case ServiceOptimizerProfile.Safe:
                SafeStart = mode;
                break;
            case ServiceOptimizerProfile.Tweaked:
                TweakedStart = mode;
                break;
            case ServiceOptimizerProfile.Extreme:
                ExtremeStart = mode;
                break;
            case ServiceOptimizerProfile.Custom:
                CustomStart = mode;
                break;
        }
    }

    public PersistedServiceRule Clone() => new()
    {
        ServiceName = ServiceName,
        DisplayNameHint = DisplayNameHint,
        DescriptionHint = DescriptionHint,
        Vendor = Vendor,
        IsMarked = IsMarked,
        DefaultStart = DefaultStart,
        SafeStart = SafeStart,
        TweakedStart = TweakedStart,
        ExtremeStart = ExtremeStart,
        CustomStart = CustomStart,
        BackupStart = BackupStart,
        IsUserAdded = IsUserAdded,
        IsHiddenByUser = IsHiddenByUser,
        IsCriticalWarning = IsCriticalWarning
    };
}

public class ServiceCustomGroup
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public bool IsBuiltIn { get; set; }
    public List<string> ServiceNames { get; set; } = new();
    public ServiceStartModeOption EnableMode { get; set; } = ServiceStartModeOption.Manual;
}

public class ServicesOptimizerState
{
    public bool HasImportedCatalog { get; set; }
    public bool ShowAllWindowsServices { get; set; }
    public bool HideUninstalledServices { get; set; } = true;
    public ServiceOptimizerProfile ActiveProfile { get; set; } = ServiceOptimizerProfile.Safe;
    public Dictionary<string, PersistedServiceRule> CustomRules { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, ServiceStartModeOption> InitialBackups { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<ServiceCustomGroup> CustomGroups { get; set; } = new();
    public DateTime? LastAppliedUtc { get; set; }
}

public class ServiceCustomGroupViewModel : INotifyPropertyChanged
{
    private static readonly MediaBrush SelectedBg = Freeze(MediaColor.FromArgb(0x45, 0x3B, 0x82, 0xF6));
    private static readonly MediaBrush NormalBg = Freeze(MediaColor.FromArgb(0x18, 0xFF, 0xFF, 0xFF));
    private static readonly MediaBrush SelectedBorder = Freeze(MediaColor.FromArgb(0xD0, 0x60, 0xA5, 0xFA));
    private static readonly MediaBrush NormalBorder = Freeze(MediaColor.FromArgb(0x28, 0xFF, 0xFF, 0xFF));

    private bool _isSelected;
    private int _installedCount;
    private int _enabledCount;
    private int _disabledCount;

    public ServiceCustomGroup Model { get; }

    public string Id => Model.Id;
    public string Name => Model.Name;
    public string Description => Model.Description;
    public bool IsBuiltIn => Model.IsBuiltIn;
    public List<string> ServiceNames => Model.ServiceNames;

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CardBackground));
            OnPropertyChanged(nameof(CardBorder));
        }
    }

    public int InstalledCount => _installedCount;
    public int EnabledCount => _enabledCount;
    public int DisabledCount => _disabledCount;

    public string SummaryText => _installedCount == 0
        ? $"{Model.ServiceNames.Count} svc"
        : $"{_enabledCount}/{_installedCount} ON";

    public MediaBrush CardBackground => _isSelected ? SelectedBg : NormalBg;
    public MediaBrush CardBorder => _isSelected ? SelectedBorder : NormalBorder;

    public string EnableTooltip => LocalizationService.Instance.SvcGroupEnableTooltip;
    public string DisableTooltip => LocalizationService.Instance.SvcGroupDisableTooltip;

    public ServiceCustomGroupViewModel(ServiceCustomGroup model)
    {
        Model = model;
    }

    public void RefreshCounts(IEnumerable<ServiceItemViewModel> allServices)
    {
        var set = new HashSet<string>(Model.ServiceNames.Select(WindowsServicesCatalog.NormalizeBaseServiceName), StringComparer.OrdinalIgnoreCase);
        int installed = 0, enabled = 0, disabled = 0;

        foreach (var item in allServices)
        {
            if (!item.IsInstalled) continue;
            string norm = WindowsServicesCatalog.NormalizeBaseServiceName(item.ServiceName);
            if (!set.Contains(norm) && !set.Contains(item.ServiceName)) continue;

            installed++;
            if (item.CurrentStartMode == ServiceStartModeOption.Disabled)
                disabled++;
            else
                enabled++;
        }

        _installedCount = installed;
        _enabledCount = enabled;
        _disabledCount = disabled;
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(InstalledCount));
        OnPropertyChanged(nameof(EnabledCount));
        OnPropertyChanged(nameof(DisabledCount));
        OnPropertyChanged(nameof(SummaryText));
        OnPropertyChanged(nameof(EnableTooltip));
        OnPropertyChanged(nameof(DisableTooltip));
    }

    private static MediaBrush Freeze(MediaColor c)
    {
        var b = new MediaSolidColorBrush(c);
        b.Freeze();
        return b;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? prop = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
}

public class ServiceItemViewModel : INotifyPropertyChanged
{
    private static readonly MediaBrush BgRunning = Freeze(MediaColor.FromArgb(0x2A, 0x22, 0xC5, 0x5E));
    private static readonly MediaBrush FgRunning = Freeze(MediaColor.FromRgb(0x4A, 0xDE, 0x80));
    private static readonly MediaBrush BgStopped = Freeze(MediaColor.FromArgb(0x22, 0x94, 0xA3, 0xB8));
    private static readonly MediaBrush FgStopped = Freeze(MediaColor.FromRgb(0xCB, 0xD5, 0xE1));
    private static readonly MediaBrush BgPending = Freeze(MediaColor.FromArgb(0x2A, 0xF5, 0x9E, 0x0B));
    private static readonly MediaBrush FgPending = Freeze(MediaColor.FromRgb(0xFB, 0xBF, 0x24));
    private static readonly MediaBrush BgDisabled = Freeze(MediaColor.FromArgb(0x28, 0xEF, 0x44, 0x44));
    private static readonly MediaBrush FgDisabled = Freeze(MediaColor.FromRgb(0xF8, 0x71, 0x71));
    private static readonly MediaBrush BgAuto = Freeze(MediaColor.FromArgb(0x28, 0x3B, 0x82, 0xF6));
    private static readonly MediaBrush FgAuto = Freeze(MediaColor.FromRgb(0x60, 0xA5, 0xFA));
    private static readonly MediaBrush BgManual = Freeze(MediaColor.FromArgb(0x26, 0xA8, 0x55, 0xF7));
    private static readonly MediaBrush FgManual = Freeze(MediaColor.FromRgb(0xC0, 0x84, 0xFC));
    private static readonly MediaBrush BgLocked = Freeze(MediaColor.FromArgb(0x36, 0xF5, 0x9E, 0x0B));
    private static readonly MediaBrush FgLocked = Freeze(MediaColor.FromRgb(0xFB, 0xBF, 0x24));
    private static readonly MediaBrush BgUnlocked = Freeze(MediaColor.FromArgb(0x16, 0xFF, 0xFF, 0xFF));
    private static readonly MediaBrush FgUnlocked = Freeze(MediaColor.FromRgb(0x94, 0xA3, 0xB8));
    private static readonly MediaBrush BgCritical = Freeze(MediaColor.FromArgb(0x2A, 0xF9, 0x73, 0x16));
    private static readonly MediaBrush FgCritical = Freeze(MediaColor.FromRgb(0xFB, 0x92, 0x3C));

    private bool _isInstalled;
    private ServiceRunState _runState;
    private ServiceStartModeOption _currentStartMode;
    private ServiceStartModeOption _targetStartMode;
    private bool _isProtected;
    private string _displayName = string.Empty;
    private string _description = string.Empty;
    private string _vendor = "Windows";

    public PersistedServiceRule Rule { get; }

    public string ServiceName => Rule.ServiceName;

    public string DisplayName
    {
        get => string.IsNullOrWhiteSpace(_displayName) ? Rule.ServiceName : _displayName;
        set
        {
            if (_displayName == value) return;
            _displayName = value;
            OnPropertyChanged();
        }
    }

    public string Description
    {
        get => _description;
        set
        {
            if (_description == value) return;
            _description = value;
            OnPropertyChanged();
        }
    }

    public string Vendor
    {
        get => _vendor;
        set
        {
            if (_vendor == value) return;
            _vendor = value;
            OnPropertyChanged();
        }
    }

    public bool IsMarked
    {
        get => Rule.IsMarked;
        set
        {
            if (Rule.IsMarked == value) return;
            Rule.IsMarked = value;
            OnPropertyChanged();
        }
    }

    public bool IsInstalled
    {
        get => _isInstalled;
        set
        {
            if (_isInstalled == value) return;
            _isInstalled = value;
            NotifyVisualProps();
        }
    }

    public ServiceRunState RunState
    {
        get => _runState;
        set
        {
            if (_runState == value) return;
            _runState = value;
            NotifyVisualProps();
        }
    }

    public ServiceStartModeOption CurrentStartMode
    {
        get => _currentStartMode;
        set
        {
            if (_currentStartMode == value) return;
            _currentStartMode = value;
            NotifyVisualProps();
        }
    }

    public ServiceStartModeOption TargetStartMode
    {
        get => _targetStartMode;
        set
        {
            if (_targetStartMode == value) return;
            _targetStartMode = value;
            NotifyVisualProps();
        }
    }

    public bool IsProtected
    {
        get => _isProtected;
        set
        {
            if (_isProtected == value) return;
            _isProtected = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(LockIcon));
            OnPropertyChanged(nameof(LockBadgeBg));
            OnPropertyChanged(nameof(LockBadgeFg));
            OnPropertyChanged(nameof(LockTooltip));
        }
    }

    public bool IsCritical => Rule.IsCriticalWarning;
    public System.Windows.Visibility CriticalBadgeVisibility => IsCritical
        ? System.Windows.Visibility.Visible
        : System.Windows.Visibility.Collapsed;

    public bool HasPendingChange =>
        IsInstalled &&
        TargetStartMode != ServiceStartModeOption.KeepCurrent &&
        CurrentStartMode != TargetStartMode;

    public System.Windows.Visibility DiffVisibility => HasPendingChange
        ? System.Windows.Visibility.Visible
        : System.Windows.Visibility.Collapsed;

    public double RowOpacity => IsInstalled ? 1.0 : 0.55;

    public string StatusText => FormatRunState(RunState, IsInstalled);
    public string CurrentStartText => IsInstalled
        ? FormatStartMode(CurrentStartMode)
        : LocalizationService.Instance.SvcStatusNotInstalled;
    public string TargetStartText => TargetStartMode == ServiceStartModeOption.KeepCurrent
        ? (IsInstalled ? CurrentStartText : "—")
        : FormatStartMode(TargetStartMode);

    public string BackupStartText => Rule.BackupStart == ServiceStartModeOption.KeepCurrent
        ? "—"
        : FormatStartMode(Rule.BackupStart);

    public string LockIcon => IsProtected ? "🔒" : "🔓";
    public string LockTooltip => LocalizationService.Instance.SvcProtectTooltip;
    public string StartTooltip => LocalizationService.Instance.SvcStartTooltip;
    public string StopTooltip => LocalizationService.Instance.SvcStopTooltip;
    public string RestartTooltip => LocalizationService.Instance.SvcRestartTooltip;
    public string EditTooltip => LocalizationService.Instance.SvcEditTooltip;
    public string RemoveTooltip => LocalizationService.Instance.SvcRemoveTooltip;

    public MediaBrush StatusBadgeBg => !IsInstalled
        ? BgStopped
        : RunState switch
        {
            ServiceRunState.Running => BgRunning,
            ServiceRunState.Paused or ServiceRunState.StartPending or ServiceRunState.StopPending
                or ServiceRunState.ContinuePending or ServiceRunState.PausePending => BgPending,
            _ => BgStopped
        };

    public MediaBrush StatusBadgeFg => !IsInstalled
        ? FgStopped
        : RunState switch
        {
            ServiceRunState.Running => FgRunning,
            ServiceRunState.Paused or ServiceRunState.StartPending or ServiceRunState.StopPending
                or ServiceRunState.ContinuePending or ServiceRunState.PausePending => FgPending,
            _ => FgStopped
        };

    public MediaBrush CurrentModeBg => GetModeBg(CurrentStartMode);
    public MediaBrush CurrentModeFg => GetModeFg(CurrentStartMode);
    private ServiceStartModeOption EffectiveTargetVisual =>
        TargetStartMode == ServiceStartModeOption.KeepCurrent && IsInstalled
            ? CurrentStartMode
            : TargetStartMode;
    public MediaBrush TargetModeBg => GetModeBg(EffectiveTargetVisual);
    public MediaBrush TargetModeFg => GetModeFg(EffectiveTargetVisual);
    public MediaBrush LockBadgeBg => IsProtected ? BgLocked : BgUnlocked;
    public MediaBrush LockBadgeFg => IsProtected ? FgLocked : FgUnlocked;
    public MediaBrush CriticalBadgeBg => BgCritical;
    public MediaBrush CriticalBadgeFg => FgCritical;

    public ServiceItemViewModel(PersistedServiceRule rule, ServiceOptimizerProfile activeProfile)
    {
        Rule = rule;
        _displayName = string.IsNullOrWhiteSpace(rule.DisplayNameHint) ? rule.ServiceName : rule.DisplayNameHint;
        _description = rule.DescriptionHint;
        _vendor = string.IsNullOrWhiteSpace(rule.Vendor) ? "Windows" : rule.Vendor;
        _targetStartMode = rule.GetTargetFor(activeProfile);
    }

    public void RefreshLocalization(ServiceOptimizerProfile activeProfile)
    {
        _targetStartMode = Rule.GetTargetFor(activeProfile);
        NotifyVisualProps();
        OnPropertyChanged(nameof(LockTooltip));
        OnPropertyChanged(nameof(StartTooltip));
        OnPropertyChanged(nameof(StopTooltip));
        OnPropertyChanged(nameof(RestartTooltip));
        OnPropertyChanged(nameof(EditTooltip));
        OnPropertyChanged(nameof(RemoveTooltip));
    }

    public static string FormatStartMode(ServiceStartModeOption mode)
    {
        var loc = LocalizationService.Instance;
        return mode switch
        {
            ServiceStartModeOption.Automatic => loc.SvcStartAuto,
            ServiceStartModeOption.AutomaticDelayed => loc.SvcStartAutoDelayed,
            ServiceStartModeOption.Manual => loc.SvcStartManual,
            ServiceStartModeOption.Disabled => loc.SvcStartDisabled,
            ServiceStartModeOption.KeepCurrent => "—",
            _ => loc.SvcStartUnknown
        };
    }

    public static string FormatRunState(ServiceRunState state, bool isInstalled)
    {
        var loc = LocalizationService.Instance;
        if (!isInstalled || state == ServiceRunState.NotInstalled) return loc.SvcStatusNotInstalled;
        return state switch
        {
            ServiceRunState.Running => loc.SvcStatusRunning,
            ServiceRunState.Stopped => loc.SvcStatusStopped,
            ServiceRunState.Paused => loc.SvcStatusPaused,
            ServiceRunState.StartPending or ServiceRunState.StopPending
                or ServiceRunState.ContinuePending or ServiceRunState.PausePending => loc.SvcStatusPending,
            _ => loc.SvcStartUnknown
        };
    }

    private static MediaBrush GetModeBg(ServiceStartModeOption mode) => mode switch
    {
        ServiceStartModeOption.Automatic or ServiceStartModeOption.AutomaticDelayed => BgAuto,
        ServiceStartModeOption.Manual => BgManual,
        ServiceStartModeOption.Disabled => BgDisabled,
        _ => BgStopped
    };

    private static MediaBrush GetModeFg(ServiceStartModeOption mode) => mode switch
    {
        ServiceStartModeOption.Automatic or ServiceStartModeOption.AutomaticDelayed => FgAuto,
        ServiceStartModeOption.Manual => FgManual,
        ServiceStartModeOption.Disabled => FgDisabled,
        _ => FgStopped
    };

    private void NotifyVisualProps()
    {
        OnPropertyChanged(nameof(IsInstalled));
        OnPropertyChanged(nameof(RunState));
        OnPropertyChanged(nameof(CurrentStartMode));
        OnPropertyChanged(nameof(TargetStartMode));
        OnPropertyChanged(nameof(HasPendingChange));
        OnPropertyChanged(nameof(DiffVisibility));
        OnPropertyChanged(nameof(RowOpacity));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(CurrentStartText));
        OnPropertyChanged(nameof(TargetStartText));
        OnPropertyChanged(nameof(BackupStartText));
        OnPropertyChanged(nameof(StatusBadgeBg));
        OnPropertyChanged(nameof(StatusBadgeFg));
        OnPropertyChanged(nameof(CurrentModeBg));
        OnPropertyChanged(nameof(CurrentModeFg));
        OnPropertyChanged(nameof(TargetModeBg));
        OnPropertyChanged(nameof(TargetModeFg));
    }

    private static MediaBrush Freeze(MediaColor c)
    {
        var b = new MediaSolidColorBrush(c);
        b.Freeze();
        return b;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? prop = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
}
