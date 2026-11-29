using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using GamerCP.Services;

namespace GamerCP.Models;

public class FirewallExeItem : INotifyPropertyChanged
{
    private bool _isSelected;
    private string _fileName = string.Empty;
    private string _fullPath = string.Empty;
    private string _directoryPath = string.Empty;
    private bool _isInboundBlocked;
    private bool _isOutboundBlocked;
    private ImageSource? _icon;

    public bool IsSelected
    {
        get => _isSelected;
        set { _isSelected = value; OnPropertyChanged(); }
    }

    public string FileName
    {
        get => _fileName;
        set { _fileName = value; OnPropertyChanged(); }
    }

    public string FullPath
    {
        get => _fullPath;
        set { _fullPath = value; OnPropertyChanged(); }
    }

    public string DirectoryPath
    {
        get => _directoryPath;
        set { _directoryPath = value; OnPropertyChanged(); }
    }

    public bool IsInboundBlocked
    {
        get => _isInboundBlocked;
        set
        {
            _isInboundBlocked = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsBlocked));
            OnPropertyChanged(nameof(StatusText));
        }
    }

    public bool IsOutboundBlocked
    {
        get => _isOutboundBlocked;
        set
        {
            _isOutboundBlocked = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsBlocked));
            OnPropertyChanged(nameof(StatusText));
        }
    }

    public bool IsBlocked => IsInboundBlocked || IsOutboundBlocked;

    public string StatusText
    {
        get
        {
            bool es = LocalizationService.Instance.IsSpanish;
            if (IsInboundBlocked && IsOutboundBlocked)
                return es ? "Bloqueado (In + Out)" : "Blocked (In + Out)";
            if (IsInboundBlocked)
                return es ? "Bloqueado (Entrada)" : "Blocked (Inbound)";
            if (IsOutboundBlocked)
                return es ? "Bloqueado (Salida)" : "Blocked (Outbound)";
            return es ? "Permitido" : "Allowed";
        }
    }

    public ImageSource? Icon
    {
        get => _icon;
        set { _icon = value; OnPropertyChanged(); }
    }

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(StatusText));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
