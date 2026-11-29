using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using System.Windows.Media;
using GamerCP.Services;

namespace GamerCP.Models;

public enum TaskRuleMode
{
    AlwaysBlock = 0,
    BlockWhenParentInactive = 1,
    BlockWhenParentActive = 2
}

public class BlockedTaskItem : INotifyPropertyChanged
{
    private bool _isEnabled = true;
    private string _processName = string.Empty;
    private int _blockedCount;
    private string _executablePath = string.Empty;
    private string _description = string.Empty;
    private string _groupId = string.Empty;
    private string _lastBlockedTimeRaw = string.Empty;
    private TaskRuleMode _ruleMode = TaskRuleMode.AlwaysBlock;
    private string _anchorProcessesRaw = string.Empty;
    private bool _isParentCurrentlyRunning;
    private ImageSource? _icon;

    public bool IsEnabled
    {
        get => _isEnabled;
        set { _isEnabled = value; OnPropertyChanged(); OnPropertyChanged(nameof(RuleBadgeText)); }
    }

    public string ProcessName
    {
        get => _processName;
        set { _processName = value; OnPropertyChanged(); }
    }

    public int BlockedCount
    {
        get => _blockedCount;
        set { _blockedCount = value; OnPropertyChanged(); }
    }

    public string ExecutablePath
    {
        get => _executablePath;
        set { _executablePath = value; OnPropertyChanged(); }
    }

    public string Description
    {
        get => _description;
        set { _description = value; OnPropertyChanged(); }
    }

    /// <summary>
    /// Empty string = Ungrouped (uses its own RuleMode / AnchorProcessesRaw).
    /// Non-empty = Member of a TaskGroup (inherits that group's conditional rule).
    /// </summary>
    public string GroupId
    {
        get => _groupId;
        set { _groupId = value; OnPropertyChanged(); OnPropertyChanged(nameof(RuleBadgeText)); }
    }

    public TaskRuleMode RuleMode
    {
        get => _ruleMode;
        set { _ruleMode = value; OnPropertyChanged(); OnPropertyChanged(nameof(RuleBadgeText)); }
    }

    /// <summary>
    /// Comma-separated parent/anchor .exe names when configured for an individual app.
    /// </summary>
    public string AnchorProcessesRaw
    {
        get => _anchorProcessesRaw;
        set { _anchorProcessesRaw = value; OnPropertyChanged(); OnPropertyChanged(nameof(RuleBadgeText)); }
    }

    [JsonIgnore]
    public bool IsParentCurrentlyRunning
    {
        get => _isParentCurrentlyRunning;
        set
        {
            if (_isParentCurrentlyRunning == value) return;
            _isParentCurrentlyRunning = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(RuleBadgeText));
        }
    }

    public string LastBlockedTimeRaw
    {
        get => _lastBlockedTimeRaw;
        set { _lastBlockedTimeRaw = value; OnPropertyChanged(); OnPropertyChanged(nameof(LastBlockedText)); }
    }

    [JsonIgnore]
    public string LastBlockedText
    {
        get
        {
            var loc = LocalizationService.Instance;
            string timeVal = string.IsNullOrWhiteSpace(_lastBlockedTimeRaw) ? loc.NeverBlocked : _lastBlockedTimeRaw;
            return $"{loc.LastBlockedPrefix} {timeVal}";
        }
    }

    [JsonIgnore]
    public string RuleBadgeText
    {
        get
        {
            bool es = LocalizationService.Instance.IsSpanish;
            if (!IsEnabled) return es ? "Pausado" : "Paused";
            return RuleMode switch
            {
                TaskRuleMode.BlockWhenParentInactive => IsParentCurrentlyRunning
                    ? (es ? "Permitido (Padre abierto)" : "Allowed (Parent open)")
                    : (es ? "Si padre cerrado" : "When parent closed"),
                TaskRuleMode.BlockWhenParentActive => IsParentCurrentlyRunning
                    ? (es ? "Bloqueando (Padre abierto)" : "Blocking (Parent open)")
                    : (es ? "Si padre abierto" : "When parent open"),
                _ => es ? "Siempre bloquear" : "Always block"
            };
        }
    }

    [JsonIgnore]
    public ImageSource? Icon
    {
        get => _icon;
        set { _icon = value; OnPropertyChanged(); }
    }

    public IEnumerable<string> GetParsedAnchors()
    {
        if (string.IsNullOrWhiteSpace(AnchorProcessesRaw)) yield break;
        foreach (var part in AnchorProcessesRaw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!string.IsNullOrWhiteSpace(part))
                yield return ProcessBlockerEngine.NormalizeExeName(part);
        }
    }

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(LastBlockedText));
        OnPropertyChanged(nameof(RuleBadgeText));
    }

    public static string InferDefaultDescription(string processName)
    {
        var lower = processName.ToLowerInvariant();
        return lower switch
        {
            "adobe crash processor.exe" => "Adobe Crash Reporter Background Service",
            "adobeipcbroker.exe" => "Adobe IPC Broker Background Process",
            "ccxprocess.exe" => "Adobe Creative Cloud Experience Process",
            "adobe desktop service.exe" => "Adobe Creative Cloud Desktop Service",
            "coresync.exe" => "Adobe CoreSync Background Sync",
            "cclibrary.exe" => "Creative Cloud Libraries Synchronizer",
            "acrotray.exe" => "Adobe Acrobat Distiller Tray",
            "anydesk.exe" => "AnyDesk Remote Desktop Service",
            "cmd.exe" => "Windows Command Processor",
            "cscript.exe" => "Microsoft Console Based Script Host",
            "devenv.exe" => "Microsoft Visual Studio IDE",
            "gamingapp.exe" => "MSI Gaming App Background Service",
            "gaminghotkey_service.exe" => "Gaming Hotkey Background Service",
            "java.exe" => "Java(TM) Platform SE Binary",
            "lghub.exe" => "Logitech G HUB Client",
            "logiregistryservice.exe" => "Logitech Surround Sound / Registry Service",
            "logmein.exe" => "LogMeIn Remote Access Service",
            "logmeinavserver.exe" => "LogMeIn AV Server",
            _ => "Windows Executable (.exe)"
        };
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
