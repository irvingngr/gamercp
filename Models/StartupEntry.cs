using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using GamerCP.Services;

namespace GamerCP.Models;

public enum StartupEntryKind
{
    RegistryRun,
    RegistryRun32,
    StartupFolderUser,
    StartupFolderCommon,
    PackagedApp,
    ScheduledTask
}

public class StartupEntry : INotifyPropertyChanged
{
    private bool _isEnabled;
    private string _name = string.Empty;
    private string _valueName = string.Empty;
    private string _command = string.Empty;
    private string _executablePath = string.Empty;
    private string _sourceLocation = string.Empty;
    private string _registryKeyPath = string.Empty;
    private string _approvedRegistryKeyPath = string.Empty;
    private string _packageFamilyName = string.Empty;
    private StartupEntryKind _entryKind = StartupEntryKind.RegistryRun;
    private bool _isCurrentUser = true;
    private bool _isStartupFolder;
    private ImageSource? _icon;

    public bool IsEnabled
    {
        get => _isEnabled;
        set { _isEnabled = value; OnPropertyChanged(); OnPropertyChanged(nameof(StatusText)); }
    }

    public string Name
    {
        get => _name;
        set { _name = value; OnPropertyChanged(); }
    }

    /// <summary>
    /// Exact identifier in the backing store (Registry value name, Startup folder filename, or UWP StartupTask ID).
    /// </summary>
    public string ValueName
    {
        get => _valueName;
        set { _valueName = value; OnPropertyChanged(); }
    }

    public string Command
    {
        get => _command;
        set { _command = value; OnPropertyChanged(); }
    }

    public string ExecutablePath
    {
        get => _executablePath;
        set { _executablePath = value; OnPropertyChanged(); }
    }

    public string SourceLocation
    {
        get => _sourceLocation;
        set { _sourceLocation = value; OnPropertyChanged(); }
    }

    public string RegistryKeyPath
    {
        get => _registryKeyPath;
        set { _registryKeyPath = value; OnPropertyChanged(); }
    }

    public string ApprovedRegistryKeyPath
    {
        get => _approvedRegistryKeyPath;
        set { _approvedRegistryKeyPath = value; OnPropertyChanged(); }
    }

    public string PackageFamilyName
    {
        get => _packageFamilyName;
        set { _packageFamilyName = value; OnPropertyChanged(); }
    }

    public string TaskSchedulerPath { get; set; } = string.Empty;

    private static SolidColorBrush FreezeBrush(byte a, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }

    private static readonly System.Windows.Media.Brush NormalRowBgBrush = FreezeBrush(0x18, 0xFF, 0xFF, 0xFF);
    private static readonly System.Windows.Media.Brush TaskRowBgBrush = FreezeBrush(0x1C, 0xF5, 0x9E, 0x0B);
    private static readonly System.Windows.Media.Brush NormalRowBorder = FreezeBrush(0x1E, 0xFF, 0xFF, 0xFF);
    private static readonly System.Windows.Media.Brush TaskRowBorder = FreezeBrush(0xE0, 0xF5, 0x9E, 0x0B);
    private static readonly System.Windows.Media.Brush NormalBadgeBg = FreezeBrush(0x24, 0xFF, 0xFF, 0xFF);
    private static readonly System.Windows.Media.Brush TaskBadgeBg = FreezeBrush(0x36, 0xF5, 0x9E, 0x0B);
    private static readonly System.Windows.Media.Brush NormalBadgeFg = FreezeBrush(0xFF, 0xCB, 0xD5, 0xE1);
    private static readonly System.Windows.Media.Brush TaskBadgeFg = FreezeBrush(0xFF, 0xFC, 0xD3, 0x4D);

    public StartupEntryKind EntryKind
    {
        get => _entryKind;
        set
        {
            _entryKind = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsUwpApp));
            OnPropertyChanged(nameof(IsScheduledTask));
            OnPropertyChanged(nameof(CanDelete));
            OnPropertyChanged(nameof(DeleteButtonVisibility));
            OnPropertyChanged(nameof(RowBackground));
            OnPropertyChanged(nameof(RowBorderBrush));
            OnPropertyChanged(nameof(RowBorderThickness));
            OnPropertyChanged(nameof(SourceBadgeBackground));
            OnPropertyChanged(nameof(SourceBadgeForeground));
        }
    }

    public bool IsCurrentUser
    {
        get => _isCurrentUser;
        set { _isCurrentUser = value; OnPropertyChanged(); }
    }

    public bool IsStartupFolder
    {
        get => _isStartupFolder;
        set { _isStartupFolder = value; OnPropertyChanged(); }
    }

    public bool IsUwpApp => EntryKind == StartupEntryKind.PackagedApp;

    public bool IsScheduledTask => EntryKind == StartupEntryKind.ScheduledTask;

    public System.Windows.Media.Brush RowBackground => IsScheduledTask ? TaskRowBgBrush : NormalRowBgBrush;

    public System.Windows.Media.Brush RowBorderBrush => IsScheduledTask ? TaskRowBorder : NormalRowBorder;

    public Thickness RowBorderThickness => IsScheduledTask ? new Thickness(3, 1, 1, 1) : new Thickness(1);

    public System.Windows.Media.Brush SourceBadgeBackground => IsScheduledTask ? TaskBadgeBg : NormalBadgeBg;

    public System.Windows.Media.Brush SourceBadgeForeground => IsScheduledTask ? TaskBadgeFg : NormalBadgeFg;

    public bool CanDelete => EntryKind != StartupEntryKind.PackagedApp;

    public Visibility DeleteButtonVisibility => CanDelete ? Visibility.Visible : Visibility.Hidden;

    public ImageSource? Icon
    {
        get => _icon;
        set { _icon = value; OnPropertyChanged(); }
    }

    public string StatusText
    {
        get
        {
            bool es = LocalizationService.Instance.IsSpanish;
            return IsEnabled
                ? (es ? "Habilitado" : "Enabled")
                : (es ? "Deshabilitado" : "Disabled");
        }
    }

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(StatusText));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public class ActiveProcessInfo
{
    public string ProcessName { get; set; } = string.Empty;
    public int Id { get; set; }
    public string Description { get; set; } = string.Empty;
    public string ExecutablePath { get; set; } = string.Empty;
    public string MemoryText { get; set; } = string.Empty;
    public ImageSource? Icon { get; set; }
}
