using System.Collections.Concurrent;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace GamerCP.Services;

public enum WindowsIconCategoryId
{
    Main,
    NetworkSystemAdmin,
    ClassicRetro
}

public sealed class WindowsDllCategoryInfo : INotifyPropertyChanged
{
    private bool _isSelected;
    private bool _isVisibleInFilter = true;

    public WindowsIconCategoryId Id { get; init; }
    public string IconGlyph { get; init; } = "★";
    public string TitleEn { get; init; } = string.Empty;
    public string TitleEs { get; init; } = string.Empty;
    public string SubtitleEn { get; init; } = string.Empty;
    public string SubtitleEs { get; init; } = string.Empty;
    public List<WindowsDllCatalogEntry> Entries { get; init; } = new();

    public string Title => Id switch
    {
        WindowsIconCategoryId.Main => LocalizationService.Instance.IconsCatMainTitle,
        WindowsIconCategoryId.NetworkSystemAdmin => LocalizationService.Instance.IconsCatNetTitle,
        WindowsIconCategoryId.ClassicRetro => LocalizationService.Instance.IconsCatRetroTitle,
        _ => LocalizationService.Instance.IsSpanish ? TitleEs : TitleEn
    };

    public string Subtitle => Id switch
    {
        WindowsIconCategoryId.Main => LocalizationService.Instance.IconsCatMainSub,
        WindowsIconCategoryId.NetworkSystemAdmin => LocalizationService.Instance.IconsCatNetSub,
        WindowsIconCategoryId.ClassicRetro => LocalizationService.Instance.IconsCatRetroSub,
        _ => LocalizationService.Instance.IsSpanish ? SubtitleEs : SubtitleEn
    };

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            OnPropertyChanged();
        }
    }

    public bool IsVisibleInFilter
    {
        get => _isVisibleInFilter;
        set
        {
            if (_isVisibleInFilter == value) return;
            _isVisibleInFilter = value;
            OnPropertyChanged();
        }
    }

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Subtitle));
        foreach (var entry in Entries)
            entry.RefreshLocalization();
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class WindowsDllCatalogEntry : INotifyPropertyChanged
{
    private int? _iconCount;
    private bool _isSelected;
    private bool _isVisibleInFilter = true;

    public string DllFileName { get; init; } = string.Empty;
    public string CopyPath { get; init; } = string.Empty;
    public WindowsIconCategoryId CategoryId { get; init; }
    public string DescriptionEn { get; init; } = string.Empty;
    public string DescriptionEs { get; init; } = string.Empty;

    public string Description => LocalizationService.Instance.IsSpanish ? DescriptionEs : DescriptionEn;

    public int? IconCount
    {
        get => _iconCount;
        set
        {
            if (_iconCount == value) return;
            _iconCount = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IconCountLabel));
        }
    }

    public string IconCountLabel => IconCount.HasValue ? IconCount.Value.ToString() : "…";

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            OnPropertyChanged();
        }
    }

    public bool IsVisibleInFilter
    {
        get => _isVisibleInFilter;
        set
        {
            if (_isVisibleInFilter == value) return;
            _isVisibleInFilter = value;
            OnPropertyChanged();
        }
    }

    public void RefreshLocalization() => OnPropertyChanged(nameof(Description));

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class WindowsDllIconItem
{
    public WindowsDllIconItem(int index, string dllFileName, string copyPath, BitmapSource image)
    {
        Index = index;
        DllFileName = dllFileName;
        CopyPath = copyPath;
        Image = image;
    }

    public int Index { get; }
    public string IndexLabel => $"#{Index}";
    public string DllFileName { get; }
    public string CopyPath { get; }
    public string CopyPathWithIndex => $"{CopyPath},{Index}";
    public BitmapSource Image { get; }
}

/// <summary>
/// Catalog and native Win32 icon extractor for Windows System32 icon DLLs (including Windows 10/11 .dll.mun redirection).
/// </summary>
public sealed class WindowsDllIconsService
{
    private const int MaxIconsPerDll = 4096;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint PrivateExtractIconsW(
        string szFileName,
        int nIconIndex,
        int cxIcon,
        int cyIcon,
        [Out] IntPtr[]? phicon,
        [Out] uint[]? piconid,
        uint nIcons,
        uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ExtractIconExW(
        string lpszFile,
        int nIconIndex,
        IntPtr[]? phiconLarge,
        IntPtr[]? phiconSmall,
        uint nIcons);

    private readonly ConcurrentDictionary<string, List<WindowsDllIconItem>> _cache =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly ConcurrentDictionary<string, (string? SourcePath, int Count)> _sourceCache =
        new(StringComparer.OrdinalIgnoreCase);

    public static List<WindowsDllCategoryInfo> BuildCatalog()
    {
        var mainEntries = new List<WindowsDllCatalogEntry>
        {
            new()
            {
                DllFileName = "imageres.dll",
                CopyPath = @"%SystemRoot%\System32\imageres.dll",
                CategoryId = WindowsIconCategoryId.Main,
                DescriptionEs = "La colección más grande y actualizada de Windows 11: carpetas de colores, unidades, papelera, escudos y hardware moderno.",
                DescriptionEn = "Largest and most up-to-date Windows 11 collection: colored folders, drives, recycle bin, shields, and modern hardware."
            },
            new()
            {
                DllFileName = "shell32.dll",
                CopyPath = @"%SystemRoot%\System32\shell32.dll",
                CategoryId = WindowsIconCategoryId.Main,
                DescriptionEs = "Mezcla iconos modernos con clásicos del sistema, carpetas, discos y acciones.",
                DescriptionEn = "Mix of modern and classic system icons: folders, drives, files, and common actions."
            },
            new()
            {
                DllFileName = "ddores.dll",
                CopyPath = @"%SystemRoot%\System32\ddores.dll",
                CategoryId = WindowsIconCategoryId.Main,
                DescriptionEs = "Dispositivos y periféricos: monitores, ratones, teclados, altavoces, cámaras, consolas y teléfonos.",
                DescriptionEn = "Devices and peripherals: monitors, mice, keyboards, speakers, cameras, consoles, and phones."
            },
            new()
            {
                DllFileName = "wmploc.dll",
                CopyPath = @"%SystemRoot%\System32\wmploc.dll",
                CategoryId = WindowsIconCategoryId.Main,
                DescriptionEs = "Multimedia: carpetas de música/vídeo, notas musicales, estrellas de calificación y discos.",
                DescriptionEn = "Multimedia: music/video folders, musical notes, rating stars, and media discs."
            },
            new()
            {
                DllFileName = "setupapi.dll",
                CopyPath = @"%SystemRoot%\System32\setupapi.dll",
                CategoryId = WindowsIconCategoryId.Main,
                DescriptionEs = "Hardware interno, chips, tarjetas, impresoras y controladores.",
                DescriptionEn = "Internal hardware, chips, expansion cards, printers, and drivers."
            }
        };

        var netAdminEntries = new List<WindowsDllCatalogEntry>
        {
            new()
            {
                DllFileName = "netshell.dll",
                CopyPath = @"%SystemRoot%\System32\netshell.dll",
                CategoryId = WindowsIconCategoryId.NetworkSystemAdmin,
                DescriptionEs = "Conexiones de red, Wi-Fi, Ethernet, cables y estados de conexión.",
                DescriptionEn = "Network connections, Wi-Fi, Ethernet, cables, and connection states."
            },
            new()
            {
                DllFileName = "networkexplorer.dll",
                CopyPath = @"%SystemRoot%\System32\networkexplorer.dll",
                CategoryId = WindowsIconCategoryId.NetworkSystemAdmin,
                DescriptionEs = "Equipos en red, routers, impresoras compartidas y servidores.",
                DescriptionEn = "Network computers, routers, shared printers, and servers."
            },
            new()
            {
                DllFileName = "pnidui.dll",
                CopyPath = @"%SystemRoot%\System32\pnidui.dll",
                CategoryId = WindowsIconCategoryId.NetworkSystemAdmin,
                DescriptionEs = "Iconos planos y modernos de estado de red y señal.",
                DescriptionEn = "Flat modern network status and signal strength icons."
            },
            new()
            {
                DllFileName = "mmcndmgr.dll",
                CopyPath = @"%SystemRoot%\System32\mmcndmgr.dll",
                CategoryId = WindowsIconCategoryId.NetworkSystemAdmin,
                DescriptionEs = "Consola de administración: servidores, usuarios, bases de datos, engranajes y carpetas de sistema.",
                DescriptionEn = "Management console: servers, users, databases, gears, and system folders."
            },
            new()
            {
                DllFileName = "dsuiext.dll",
                CopyPath = @"%SystemRoot%\System32\dsuiext.dll",
                CategoryId = WindowsIconCategoryId.NetworkSystemAdmin,
                DescriptionEs = "Directorio activo, grupos de usuarios, equipos y objetos de red.",
                DescriptionEn = "Active Directory, user groups, computers, and network objects."
            },
            new()
            {
                DllFileName = "ieframe.dll",
                CopyPath = @"%SystemRoot%\System32\ieframe.dll",
                CategoryId = WindowsIconCategoryId.NetworkSystemAdmin,
                DescriptionEs = "Web, globos terráqueos, favoritos, candados y seguridad.",
                DescriptionEn = "Web, globes, favorites, padlocks, and security."
            },
            new()
            {
                DllFileName = "compstui.dll",
                CopyPath = @"%SystemRoot%\System32\compstui.dll",
                CategoryId = WindowsIconCategoryId.NetworkSystemAdmin,
                DescriptionEs = "Impresoras, documentos, hojas de papel y configuración de impresión.",
                DescriptionEn = "Printers, documents, paper sheets, and print settings."
            },
            new()
            {
                DllFileName = "wpdshext.dll",
                CopyPath = @"%SystemRoot%\System32\wpdshext.dll",
                CategoryId = WindowsIconCategoryId.NetworkSystemAdmin,
                DescriptionEs = "Dispositivos portátiles, memorias SD, baterías y cámaras.",
                DescriptionEn = "Portable devices, SD cards, batteries, and cameras."
            },
            new()
            {
                DllFileName = "dmdskres.dll",
                CopyPath = @"%SystemRoot%\System32\dmdskres.dll",
                CategoryId = WindowsIconCategoryId.NetworkSystemAdmin,
                DescriptionEs = "Discos duros, particiones y almacenamiento.",
                DescriptionEn = "Hard drives, partitions, and storage."
            },
            new()
            {
                DllFileName = "comres.dll",
                CopyPath = @"%SystemRoot%\System32\comres.dll",
                CategoryId = WindowsIconCategoryId.NetworkSystemAdmin,
                DescriptionEs = "Símbolos de estado: marcas de verificación, cruces, alertas y engranajes.",
                DescriptionEn = "Status symbols: checkmarks, crosses, warnings, and gears."
            },
            new()
            {
                DllFileName = "stobject.dll",
                CopyPath = @"%SystemRoot%\System32\stobject.dll",
                CategoryId = WindowsIconCategoryId.NetworkSystemAdmin,
                DescriptionEs = "Volumen, batería y extracción segura de USB.",
                DescriptionEn = "Volume, battery, and safe USB ejection."
            },
            new()
            {
                DllFileName = "mstscax.dll",
                CopyPath = @"%SystemRoot%\System32\mstscax.dll",
                CategoryId = WindowsIconCategoryId.NetworkSystemAdmin,
                DescriptionEs = "Escritorio remoto y conexiones a otros equipos.",
                DescriptionEn = "Remote Desktop and remote machine connections."
            }
        };

        var retroEntries = new List<WindowsDllCatalogEntry>
        {
            new()
            {
                DllFileName = "pifmgr.dll",
                CopyPath = @"%SystemRoot%\System32\pifmgr.dll",
                CategoryId = WindowsIconCategoryId.ClassicRetro,
                DescriptionEs = "Iconos retro variados (casas, árboles, semáforos, sombreros, herramientas).",
                DescriptionEn = "Assorted retro icons (houses, trees, traffic lights, hats, tools)."
            },
            new()
            {
                DllFileName = "moricons.dll",
                CopyPath = @"%SystemRoot%\System32\moricons.dll",
                CategoryId = WindowsIconCategoryId.ClassicRetro,
                DescriptionEs = "Iconos antiguos de MS-DOS y Windows 3.1/95.",
                DescriptionEn = "Classic MS-DOS and Windows 3.1/95 icons."
            }
        };

        return
        [
            new WindowsDllCategoryInfo
            {
                Id = WindowsIconCategoryId.Main,
                IconGlyph = "★",
                TitleEs = "Principales (más completos y modernos)",
                TitleEn = "Main (Most Complete & Modern)",
                SubtitleEs = "Colecciones principales del sistema",
                SubtitleEn = "Core modern system icon packs",
                Entries = mainEntries
            },
            new WindowsDllCategoryInfo
            {
                Id = WindowsIconCategoryId.NetworkSystemAdmin,
                IconGlyph = "🌐",
                TitleEs = "Redes, sistema y administración",
                TitleEn = "Network, System & Administration",
                SubtitleEs = "Red, hardware, seguridad y administración",
                SubtitleEn = "Networking, devices, security & admin tools",
                Entries = netAdminEntries
            },
            new WindowsDllCategoryInfo
            {
                Id = WindowsIconCategoryId.ClassicRetro,
                IconGlyph = "🕹",
                TitleEs = "Clásicos / Retro (estilo Windows 95/98)",
                TitleEn = "Classic / Retro (Windows 95/98 Style)",
                SubtitleEs = "Iconos nostálgicos de Windows 3.1 / 95 / 98",
                SubtitleEn = "Nostalgic Windows 3.1 / 95 / 98 icons",
                Entries = retroEntries
            }
        ];
    }

    public int GetIconCount(WindowsDllCatalogEntry entry)
    {
        if (_cache.TryGetValue(entry.DllFileName, out var cached))
            return cached.Count;

        return ResolveBestSourceFile(entry.DllFileName).Count;
    }

    public async Task<int> ExtractIconsBatchedAsync(
        WindowsDllCatalogEntry entry,
        Action<IReadOnlyList<WindowsDllIconItem>> onBatchReady,
        CancellationToken ct,
        int iconSizePx = 128)
    {
        if (_cache.TryGetValue(entry.DllFileName, out var cached))
        {
            if (cached.Count > 0)
                onBatchReady(cached);
            return cached.Count;
        }

        return await Task.Run(() =>
        {
            var (sourcePath, totalCount) = ResolveBestSourceFile(entry.DllFileName);
            if (string.IsNullOrEmpty(sourcePath) || totalCount <= 0)
            {
                _cache[entry.DllFileName] = new List<WindowsDllIconItem>();
                return 0;
            }

            var allItems = new List<WindowsDllIconItem>(totalCount);
            const int BatchSize = 24;
            int startIndex = 0;

            while (startIndex < totalCount)
            {
                ct.ThrowIfCancellationRequested();

                int count = Math.Min(BatchSize, totalCount - startIndex);
                IntPtr[] hIcons = new IntPtr[count];
                uint[] iconIds = new uint[count];
                var batch = new List<WindowsDllIconItem>(count);

                try
                {
                    uint extracted = PrivateExtractIconsW(
                        sourcePath,
                        startIndex,
                        iconSizePx,
                        iconSizePx,
                        hIcons,
                        iconIds,
                        (uint)count,
                        0);

                    if (extracted == uint.MaxValue)
                        break;

                    if (extracted == 0)
                    {
                        IntPtr[] large = new IntPtr[1];
                        IntPtr[] small = new IntPtr[1];
                        try
                        {
                            uint exCount = ExtractIconExW(sourcePath, startIndex, large, small, 1);
                            IntPtr fallbackHandle = large[0] != IntPtr.Zero ? large[0] : small[0];
                            if (exCount > 0 && exCount != uint.MaxValue && fallbackHandle != IntPtr.Zero)
                            {
                                var bmp = CreateFrozenBitmapFromHIcon(fallbackHandle);
                                if (bmp != null)
                                    batch.Add(new WindowsDllIconItem(startIndex, entry.DllFileName, entry.CopyPath, bmp));
                            }
                        }
                        finally
                        {
                            if (large[0] != IntPtr.Zero) DestroyIcon(large[0]);
                            if (small[0] != IntPtr.Zero) DestroyIcon(small[0]);
                        }

                        startIndex++;
                        if (batch.Count > 0)
                        {
                            allItems.AddRange(batch);
                            onBatchReady(batch);
                        }
                        continue;
                    }

                    int actual = Math.Min((int)extracted, count);
                    for (int i = 0; i < actual; i++)
                    {
                        if (hIcons[i] == IntPtr.Zero) continue;
                        var bmp = CreateFrozenBitmapFromHIcon(hIcons[i]);
                        if (bmp != null)
                            batch.Add(new WindowsDllIconItem(startIndex + i, entry.DllFileName, entry.CopyPath, bmp));
                    }

                    startIndex += actual;
                }
                finally
                {
                    for (int i = 0; i < hIcons.Length; i++)
                    {
                        if (hIcons[i] != IntPtr.Zero)
                            DestroyIcon(hIcons[i]);
                    }
                }

                if (batch.Count > 0)
                {
                    allItems.AddRange(batch);
                    onBatchReady(batch);
                }
            }

            if (!ct.IsCancellationRequested)
                _cache[entry.DllFileName] = allItems;

            return allItems.Count;
        }, ct);
    }

    public void ClearCache()
    {
        _cache.Clear();
        _sourceCache.Clear();
    }

    private (string? SourcePath, int Count) ResolveBestSourceFile(string dllFileName)
    {
        if (_sourceCache.TryGetValue(dllFileName, out var cached))
            return cached;

        string sys32Dir = Environment.GetFolderPath(Environment.SpecialFolder.System);
        string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

        string sys32Path = Path.Combine(sys32Dir, dllFileName);
        string munPath = Path.Combine(winDir, "SystemResources", dllFileName + ".mun");

        int sys32Count = File.Exists(sys32Path) ? QueryRawIconCount(sys32Path) : 0;
        int munCount = File.Exists(munPath) ? QueryRawIconCount(munPath) : 0;

        (string? SourcePath, int Count) resolved = munCount > sys32Count
            ? (munPath, munCount)
            : (sys32Count > 0 ? (sys32Path, sys32Count) : (null, 0));

        _sourceCache[dllFileName] = resolved;
        return resolved;
    }

    private static int QueryRawIconCount(string path)
    {
        try
        {
            uint count = PrivateExtractIconsW(path, 0, 128, 128, null, null, 0, 0);
            if (count == 0 || count == uint.MaxValue)
                count = ExtractIconExW(path, -1, null, null, 0);

            if (count == 0 || count == uint.MaxValue)
                return 0;

            return (int)Math.Min(count, (uint)MaxIconsPerDll);
        }
        catch
        {
            return 0;
        }
    }

    private static BitmapSource? CreateFrozenBitmapFromHIcon(IntPtr hIcon)
    {
        try
        {
            var bmp = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
                hIcon,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }
}
