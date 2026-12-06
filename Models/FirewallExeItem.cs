using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using GamerCP.Services;
using MediaColor = System.Windows.Media.Color;
using MediaBrush = System.Windows.Media.Brush;
using MediaSolidBrush = System.Windows.Media.SolidColorBrush;

namespace GamerCP.Models;

public class FirewallExeItem : INotifyPropertyChanged
{
    // Frozen WPF brushes (safe across background scan threads and UI thread)
    private static MediaSolidBrush MakeFrozenBrush(byte a, byte r, byte g, byte b)
    {
        var brush = new MediaSolidBrush(MediaColor.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }

    private static readonly MediaSolidBrush BothAccentBrush = MakeFrozenBrush(0xFF, 0xF8, 0x71, 0x71);      // #F87171 Crimson Red
    private static readonly MediaSolidBrush BothBadgeBgBrush = MakeFrozenBrush(0x33, 0xEF, 0x44, 0x44);     // #33EF4444
    private static readonly MediaSolidBrush BothBadgeBorderBrush = MakeFrozenBrush(0x99, 0xF8, 0x71, 0x71); // #99F87171
    private static readonly MediaSolidBrush BothCardBorderBrush = MakeFrozenBrush(0x58, 0xEF, 0x44, 0x44);  // #58EF4444
    private static readonly MediaSolidBrush BothChipFgBrush = MakeFrozenBrush(0xFF, 0xFC, 0xA5, 0xA5);      // #FCA5A5

    private static readonly MediaSolidBrush OutAccentBrush = MakeFrozenBrush(0xFF, 0xFB, 0xBF, 0x24);       // #FBBF24 Amber
    private static readonly MediaSolidBrush OutBadgeBgBrush = MakeFrozenBrush(0x33, 0xF5, 0x9E, 0x0B);      // #33F59E0B
    private static readonly MediaSolidBrush OutBadgeBorderBrush = MakeFrozenBrush(0x99, 0xFB, 0xBF, 0x24);  // #99FBBF24
    private static readonly MediaSolidBrush OutCardBorderBrush = MakeFrozenBrush(0x58, 0xF5, 0x9E, 0x0B);   // #58F59E0B
    private static readonly MediaSolidBrush OutChipFgBrush = MakeFrozenBrush(0xFF, 0xFD, 0xE6, 0x8A);       // #FDE68A

    private static readonly MediaSolidBrush InAccentBrush = MakeFrozenBrush(0xFF, 0xC0, 0x84, 0xFC);        // #C084FC Violet
    private static readonly MediaSolidBrush InBadgeBgBrush = MakeFrozenBrush(0x33, 0xA8, 0x55, 0xF7);       // #33A855F7
    private static readonly MediaSolidBrush InBadgeBorderBrush = MakeFrozenBrush(0x99, 0xC0, 0x84, 0xFC);   // #99C084FC
    private static readonly MediaSolidBrush InCardBorderBrush = MakeFrozenBrush(0x58, 0xA8, 0x55, 0xF7);    // #58A855F7
    private static readonly MediaSolidBrush InChipFgBrush = MakeFrozenBrush(0xFF, 0xD8, 0xB4, 0xFE);        // #D8B4FE

    private static readonly MediaSolidBrush AllowAccentBrush = MakeFrozenBrush(0xFF, 0x4A, 0xDE, 0x80);     // #4ADE80 Emerald
    private static readonly MediaSolidBrush AllowBadgeBgBrush = MakeFrozenBrush(0x26, 0x22, 0xC5, 0x5E);    // #2622C55E
    private static readonly MediaSolidBrush AllowBadgeBorderBrush = MakeFrozenBrush(0x70, 0x4A, 0xDE, 0x80);// #704ADE80
    private static readonly MediaSolidBrush AllowCardBorderBrush = MakeFrozenBrush(0x2A, 0xFF, 0xFF, 0xFF); // #2AFFFFFF

    private static readonly MediaSolidBrush NeutralChipBgBrush = MakeFrozenBrush(0x16, 0xFF, 0xFF, 0xFF);   // #16FFFFFF
    private static readonly MediaSolidBrush NeutralChipFgBrush = MakeFrozenBrush(0xFF, 0x64, 0x74, 0x8B);   // #64748B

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
            NotifyStatusChanged();
        }
    }

    public bool IsOutboundBlocked
    {
        get => _isOutboundBlocked;
        set
        {
            _isOutboundBlocked = value;
            OnPropertyChanged();
            NotifyStatusChanged();
        }
    }

    public bool IsBlocked => IsInboundBlocked || IsOutboundBlocked;

    public string StatusText
    {
        get
        {
            bool es = LocalizationService.Instance.IsSpanish;
            if (IsInboundBlocked && IsOutboundBlocked)
                return es ? "Bloqueado · Entrada + Salida" : "Blocked · In + Out";
            if (IsInboundBlocked)
                return es ? "Bloqueado · Entrada" : "Blocked · Inbound";
            if (IsOutboundBlocked)
                return es ? "Bloqueado · Salida" : "Blocked · Outbound";
            return es ? "Permitido" : "Allowed";
        }
    }

    public MediaBrush StatusAccentBrush => (IsInboundBlocked, IsOutboundBlocked) switch
    {
        (true, true) => BothAccentBrush,
        (false, true) => OutAccentBrush,
        (true, false) => InAccentBrush,
        _ => AllowAccentBrush
    };

    public MediaBrush StatusBadgeBackground => (IsInboundBlocked, IsOutboundBlocked) switch
    {
        (true, true) => BothBadgeBgBrush,
        (false, true) => OutBadgeBgBrush,
        (true, false) => InBadgeBgBrush,
        _ => AllowBadgeBgBrush
    };

    public MediaBrush StatusBadgeBorder => (IsInboundBlocked, IsOutboundBlocked) switch
    {
        (true, true) => BothBadgeBorderBrush,
        (false, true) => OutBadgeBorderBrush,
        (true, false) => InBadgeBorderBrush,
        _ => AllowBadgeBorderBrush
    };

    public MediaBrush StatusBadgeForeground => StatusAccentBrush;

    public MediaBrush StatusCardBorder => (IsInboundBlocked, IsOutboundBlocked) switch
    {
        (true, true) => BothCardBorderBrush,
        (false, true) => OutCardBorderBrush,
        (true, false) => InCardBorderBrush,
        _ => AllowCardBorderBrush
    };

    public MediaBrush InboundChipBackground => IsInboundBlocked
        ? (IsOutboundBlocked ? BothBadgeBgBrush : InBadgeBgBrush)
        : NeutralChipBgBrush;

    public MediaBrush InboundChipForeground => IsInboundBlocked
        ? (IsOutboundBlocked ? BothChipFgBrush : InChipFgBrush)
        : NeutralChipFgBrush;

    public MediaBrush OutboundChipBackground => IsOutboundBlocked
        ? (IsInboundBlocked ? BothBadgeBgBrush : OutBadgeBgBrush)
        : NeutralChipBgBrush;

    public MediaBrush OutboundChipForeground => IsOutboundBlocked
        ? (IsInboundBlocked ? BothChipFgBrush : OutChipFgBrush)
        : NeutralChipFgBrush;

    public string InboundChipText
    {
        get
        {
            bool es = LocalizationService.Instance.IsSpanish;
            return es
                ? (IsInboundBlocked ? "↓ Entrada: Bloq." : "↓ Entrada: OK")
                : (IsInboundBlocked ? "↓ In: Blocked" : "↓ In: Open");
        }
    }

    public string OutboundChipText
    {
        get
        {
            bool es = LocalizationService.Instance.IsSpanish;
            return es
                ? (IsOutboundBlocked ? "↑ Salida: Bloq." : "↑ Salida: OK")
                : (IsOutboundBlocked ? "↑ Out: Blocked" : "↑ Out: Open");
        }
    }

    public ImageSource? Icon
    {
        get => _icon;
        set { _icon = value; OnPropertyChanged(); }
    }

    public void RefreshLocalization() => NotifyStatusChanged();

    private void NotifyStatusChanged()
    {
        OnPropertyChanged(nameof(IsBlocked));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(StatusAccentBrush));
        OnPropertyChanged(nameof(StatusBadgeBackground));
        OnPropertyChanged(nameof(StatusBadgeBorder));
        OnPropertyChanged(nameof(StatusBadgeForeground));
        OnPropertyChanged(nameof(StatusCardBorder));
        OnPropertyChanged(nameof(InboundChipBackground));
        OnPropertyChanged(nameof(InboundChipForeground));
        OnPropertyChanged(nameof(OutboundChipBackground));
        OnPropertyChanged(nameof(OutboundChipForeground));
        OnPropertyChanged(nameof(InboundChipText));
        OnPropertyChanged(nameof(OutboundChipText));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
