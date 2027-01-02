using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GamerCP.Services;

namespace GamerCP.Windows;

public sealed class DllIconSectionViewModel : INotifyPropertyChanged
{
    private bool _isLoading;

    public DllIconSectionViewModel(WindowsDllCatalogEntry entry, WindowsDllCategoryInfo category)
    {
        Entry = entry;
        Category = category;
    }

    public WindowsDllCatalogEntry Entry { get; }
    public WindowsDllCategoryInfo Category { get; }
    public string DllFileName => Entry.DllFileName;
    public string CopyPath => Entry.CopyPath;
    public string Description => Entry.Description;
    public string CategoryTitle => Category.Title;
    public ObservableCollection<WindowsDllIconItem> Icons { get; } = new();

    public bool IsLoading
    {
        get => _isLoading;
        set
        {
            if (_isLoading == value) return;
            _isLoading = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(LoadingVisibility));
            OnPropertyChanged(nameof(EmptyStateVisibility));
            OnPropertyChanged(nameof(CountBadgeText));
        }
    }

    public Visibility LoadingVisibility => IsLoading ? Visibility.Visible : Visibility.Collapsed;
    public Visibility EmptyStateVisibility => (!IsLoading && Icons.Count == 0) ? Visibility.Visible : Visibility.Collapsed;

    public string CountBadgeText
    {
        get
        {
            bool es = LocalizationService.Instance.IsSpanish;
            if (IsLoading)
                return $"{Icons.Count}…";

            return es
                ? $"{Icons.Count} {(Icons.Count == 1 ? "icono" : "iconos")}"
                : $"{Icons.Count} {(Icons.Count == 1 ? "icon" : "icons")}";
        }
    }

    public void NotifyIconsChanged()
    {
        OnPropertyChanged(nameof(CountBadgeText));
        OnPropertyChanged(nameof(EmptyStateVisibility));
    }

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(CategoryTitle));
        OnPropertyChanged(nameof(CountBadgeText));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public partial class WindowsIconsExplorerWindow : Window, INotifyPropertyChanged
{
    private static readonly System.Windows.Media.Brush DarkTileBg = CreateFrozenBrush(0x1C, 0xFF, 0xFF, 0xFF);
    private static readonly System.Windows.Media.Brush LightTileBg = CreateFrozenBrush(0xFF, 0xE2, 0xE8, 0xF0);
    private static readonly System.Windows.Media.Brush DarkTileIdx = CreateFrozenBrush(0xFF, 0x94, 0xA3, 0xB8);
    private static readonly System.Windows.Media.Brush LightTileIdx = CreateFrozenBrush(0xFF, 0x1E, 0x29, 0x3B);

    private readonly WindowsDllIconsService _service = new();
    private readonly LocalizationService _loc = LocalizationService.Instance;

    private CancellationTokenSource? _loadCts;
    private byte _acrylicAlpha = 102;
    private uint _acrylicTintBgr = 0x56260E;
    private bool _liquidGlassMode;
    private double _iconPreviewSize = 64;
    private bool _isLightTileBackground;
    private int _totalScannedIcons;
    private bool _countsScanCompleted;
    private WindowsDllIconItem? _lastClickedIcon;

    public ObservableCollection<WindowsDllCategoryInfo> Categories { get; } = new();
    public ObservableCollection<DllIconSectionViewModel> DisplayedSections { get; } = new();

    public double IconPreviewSize
    {
        get => _iconPreviewSize;
        set
        {
            if (Math.Abs(_iconPreviewSize - value) < 0.1) return;
            _iconPreviewSize = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(TileWidth));
            OnPropertyChanged(nameof(TileHeight));
        }
    }

    public double TileWidth => _iconPreviewSize + 24;
    public double TileHeight => _iconPreviewSize + 32;
    public System.Windows.Media.Brush TileBackgroundBrush => _isLightTileBackground ? LightTileBg : DarkTileBg;
    public System.Windows.Media.Brush TileIndexBrush => _isLightTileBackground ? LightTileIdx : DarkTileIdx;
    public string TileThemeToggleText => _isLightTileBackground ? _loc.IconsExplorerDarkBgBtn : _loc.IconsExplorerLightBgBtn;

    public WindowsIconsExplorerWindow()
    {
        InitializeComponent();

        foreach (var cat in WindowsDllIconsService.BuildCatalog())
            Categories.Add(cat);

        SourceInitialized += (_, _) =>
        {
            AcrylicWindowHelper.EnableAcrylicBlur(this, _acrylicAlpha, _acrylicTintBgr, _liquidGlassMode);
        };
    }

    public void ApplyCrystalTheme(
        System.Windows.Media.Color g1,
        System.Windows.Media.Color g2,
        System.Windows.Media.Color g3,
        byte acrylicAlpha,
        uint acrylicTintBgr,
        bool liquidGlassMode = false)
    {
        GradStop1.Color = g1;
        GradStop2.Color = g2;
        GradStop3.Color = g3;
        _acrylicAlpha = acrylicAlpha;
        _acrylicTintBgr = acrylicTintBgr;
        _liquidGlassMode = liquidGlassMode;
        if (LiquidGlassChromeLayer != null)
            LiquidGlassChromeLayer.Visibility = liquidGlassMode ? Visibility.Visible : Visibility.Collapsed;
        if (RootGlassBorder != null)
            RootGlassBorder.BorderThickness = liquidGlassMode ? new Thickness(1.5) : new Thickness(1);
        AcrylicWindowHelper.EnableAcrylicBlur(this, acrylicAlpha, acrylicTintBgr, liquidGlassMode);
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        _loc.LanguageChanged += OnLanguageChanged;

        _ = Task.Run(() =>
        {
            int sum = 0;
            var snapshot = Categories.SelectMany(c => c.Entries).ToList();
            foreach (var entry in snapshot)
            {
                int count = _service.GetIconCount(entry);
                sum += count;
                Dispatcher.InvokeAsync(() => entry.IconCount = count, DispatcherPriority.Background);
            }

            Dispatcher.InvokeAsync(() =>
            {
                _totalScannedIcons = sum;
                _countsScanCompleted = true;
                UpdateTotalIconsBadge();
            }, DispatcherPriority.Background);
        });

        var firstCategory = Categories.FirstOrDefault();
        var firstEntry = firstCategory?.Entries.FirstOrDefault();
        if (firstCategory != null && firstEntry != null)
            _ = LoadEntriesAsync(new[] { (firstEntry, firstCategory) }, selectedEntry: firstEntry, selectedCategory: null);
    }

    protected override void OnClosed(EventArgs e)
    {
        try
        {
            _loadCts?.Cancel();
            _loadCts?.Dispose();
            _loadCts = null;
        }
        catch { }

        _loc.LanguageChanged -= OnLanguageChanged;
        _service.ClearCache();
        base.OnClosed(e);
    }

    private void OnLanguageChanged(string _)
    {
        foreach (var cat in Categories)
            cat.RefreshLocalization();

        foreach (var sec in DisplayedSections)
            sec.RefreshLocalization();

        OnPropertyChanged(nameof(TileThemeToggleText));
        UpdateTotalIconsBadge();
    }

    private void UpdateTotalIconsBadge()
    {
        if (TotalIconsCountBadge == null) return;
        if (_countsScanCompleted)
        {
            TotalIconsCountBadge.Text = _loc.IsSpanish
                ? $"19 DLLs · {_totalScannedIcons:N0} iconos"
                : $"19 DLLs · {_totalScannedIcons:N0} icons";
        }
        else
        {
            TotalIconsCountBadge.Text = "19 DLLs";
        }
    }

    private async Task LoadEntriesAsync(
        IReadOnlyList<(WindowsDllCatalogEntry Entry, WindowsDllCategoryInfo Category)> targets,
        WindowsDllCatalogEntry? selectedEntry,
        WindowsDllCategoryInfo? selectedCategory)
    {
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        var cts = new CancellationTokenSource();
        _loadCts = cts;
        var ct = cts.Token;

        foreach (var cat in Categories)
        {
            cat.IsSelected = selectedCategory != null && ReferenceEquals(cat, selectedCategory);
            foreach (var entry in cat.Entries)
                entry.IsSelected = selectedEntry != null && ReferenceEquals(entry, selectedEntry);
        }

        DisplayedSections.Clear();
        IconsScrollViewer.ScrollToHome();

        var sectionPairs = new List<(DllIconSectionViewModel Section, WindowsDllCatalogEntry Entry)>(targets.Count);
        foreach (var (entry, category) in targets)
        {
            var vm = new DllIconSectionViewModel(entry, category) { IsLoading = true };
            DisplayedSections.Add(vm);
            sectionPairs.Add((vm, entry));
        }

        LoadingBanner.Visibility = Visibility.Visible;

        try
        {
            foreach (var (section, entry) in sectionPairs)
            {
                ct.ThrowIfCancellationRequested();
                LoadingDllNameText.Text = entry.DllFileName;

                int totalForDll = await _service.ExtractIconsBatchedAsync(
                    entry,
                    batch =>
                    {
                        Dispatcher.InvokeAsync(() =>
                        {
                            if (ct.IsCancellationRequested) return;
                            foreach (var icon in batch)
                                section.Icons.Add(icon);
                            section.NotifyIconsChanged();
                        }, DispatcherPriority.Background);
                    },
                    ct,
                    iconSizePx: 128);

                await Dispatcher.InvokeAsync(() =>
                {
                    if (ct.IsCancellationRequested) return;
                    entry.IconCount = totalForDll;
                    section.IsLoading = false;
                }, DispatcherPriority.Background);
            }
        }
        catch (OperationCanceledException)
        {
            // Expected when user switches DLL or category quickly
        }
        finally
        {
            if (ReferenceEquals(_loadCts, cts))
                LoadingBanner.Visibility = Visibility.Collapsed;
        }
    }

    private void CategoryHeader_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.Tag is not WindowsDllCategoryInfo cat) return;
        var targets = cat.Entries
            .Where(en => en.IsVisibleInFilter)
            .DefaultIfEmpty()
            .Where(en => en != null)
            .Select(en => (en!, cat))
            .ToList();

        if (targets.Count == 0)
            targets = cat.Entries.Select(en => (en, cat)).ToList();

        _ = LoadEntriesAsync(targets, selectedEntry: null, selectedCategory: cat);
    }

    private void DllEntry_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not WindowsDllCatalogEntry entry) return;
        var cat = Categories.FirstOrDefault(c => c.Id == entry.CategoryId);
        if (cat == null) return;

        _ = LoadEntriesAsync(new[] { (entry, cat) }, selectedEntry: entry, selectedCategory: null);
    }

    private void DllFilterBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        string q = (DllFilterBox.Text ?? string.Empty).Trim();
        DllFilterPlaceholder.Visibility = string.IsNullOrEmpty(DllFilterBox.Text)
            ? Visibility.Visible
            : Visibility.Collapsed;
        ClearFilterBtn.Visibility = string.IsNullOrEmpty(q) ? Visibility.Collapsed : Visibility.Visible;

        foreach (var cat in Categories)
        {
            bool anyVisible = false;
            foreach (var entry in cat.Entries)
            {
                bool match = string.IsNullOrEmpty(q)
                    || entry.DllFileName.Contains(q, StringComparison.OrdinalIgnoreCase)
                    || entry.CopyPath.Contains(q, StringComparison.OrdinalIgnoreCase)
                    || entry.DescriptionEn.Contains(q, StringComparison.OrdinalIgnoreCase)
                    || entry.DescriptionEs.Contains(q, StringComparison.OrdinalIgnoreCase);

                entry.IsVisibleInFilter = match;
                if (match) anyVisible = true;
            }
            cat.IsVisibleInFilter = anyVisible;
        }
    }

    private void ClearFilterBtn_Click(object sender, RoutedEventArgs e)
    {
        DllFilterBox.Text = string.Empty;
        DllFilterBox.Focus();
    }

    private void IconSizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        int size = (int)Math.Round(e.NewValue);
        IconPreviewSize = size;
        if (IconSizeValueText != null)
            IconSizeValueText.Text = $"{size} px";
    }

    private void TileThemeToggle_Click(object sender, RoutedEventArgs e)
    {
        _isLightTileBackground = !_isLightTileBackground;
        OnPropertyChanged(nameof(TileBackgroundBrush));
        OnPropertyChanged(nameof(TileIndexBrush));
        OnPropertyChanged(nameof(TileThemeToggleText));
    }

    private void CopyDllPathBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.Tag is not string copyPath) return;
        if (!TryCopyToClipboard(copyPath)) return;

        _lastClickedIcon = null;
        ShowCopiedFeedback(copyPath, icon: null, withIndex: false);
    }

    private void IconTile_LeftClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not WindowsDllIconItem item) return;
        if (!TryCopyToClipboard(item.CopyPath)) return;

        _lastClickedIcon = item;
        ShowCopiedFeedback(item.CopyPath, item, withIndex: false);
    }

    private void IconTile_RightClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not WindowsDllIconItem item) return;
        if (!TryCopyToClipboard(item.CopyPathWithIndex)) return;

        _lastClickedIcon = item;
        ShowCopiedFeedback(item.CopyPathWithIndex, item, withIndex: true);
    }

    private void CopyLastWithIndex_Click(object sender, RoutedEventArgs e)
    {
        if (_lastClickedIcon == null) return;
        if (!TryCopyToClipboard(_lastClickedIcon.CopyPathWithIndex)) return;

        ShowCopiedFeedback(_lastClickedIcon.CopyPathWithIndex, _lastClickedIcon, withIndex: true);
    }

    private void ShowCopiedFeedback(string copiedText, WindowsDllIconItem? icon, bool withIndex)
    {
        FooterDefaultPanel.Visibility = Visibility.Collapsed;
        FooterCopiedPanel.Visibility = Visibility.Visible;

        if (icon != null)
        {
            CopiedIconPreview.Source = icon.Image;
            CopiedIconPreview.Visibility = Visibility.Visible;
            CopyWithIndexBtn.Visibility = withIndex ? Visibility.Collapsed : Visibility.Visible;

            CopiedStatusText.Text = _loc.IsSpanish
                ? $"✓ Copiado al portapapeles: {copiedText}  (Icono #{icon.Index})"
                : $"✓ Copied to clipboard: {copiedText}  (Icon #{icon.Index})";
        }
        else
        {
            CopiedIconPreview.Source = null;
            CopiedIconPreview.Visibility = Visibility.Collapsed;
            CopyWithIndexBtn.Visibility = Visibility.Collapsed;

            CopiedStatusText.Text = _loc.IsSpanish
                ? $"✓ Copiado al portapapeles: {copiedText}"
                : $"✓ Copied to clipboard: {copiedText}";
        }
    }

    private void IconTile_ToolTipOpening(object sender, ToolTipEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not WindowsDllIconItem item) return;
        string hint = _loc.IsSpanish
            ? "Clic izq.: copiar ruta DLL · Clic der.: copiar ruta + índice"
            : "Left-click: copy DLL path · Right-click: copy path + index";

        string text = $"{item.CopyPath}  (#{item.Index})\n{hint}";
        if (fe.ToolTip is System.Windows.Controls.ToolTip tt)
            tt.Content = text;
        else
            fe.ToolTip = text;
    }

    private static bool TryCopyToClipboard(string text)
    {
        try
        {
            System.Windows.Forms.Clipboard.SetDataObject(text, true, 5, 30);
            return true;
        }
        catch
        {
            try
            {
                System.Windows.Clipboard.SetText(text);
                return true;
            }
            catch
            {
                return false;
            }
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

    private static System.Windows.Media.Brush CreateFrozenBrush(byte a, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
