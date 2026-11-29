using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using GamerCP.Services;

namespace GamerCP.Models;

/// <summary>
/// Represents a group of 1 or more blocked apps that share a unified blocking rule
/// (Always Block, Block When Parent App is Closed, or Block When Parent App is Open).
/// Replaces legacy separate Conditional Rules &amp; Quick Profiles.
/// </summary>
public class TaskGroup : INotifyPropertyChanged
{
    private string _id = Guid.NewGuid().ToString("N");
    private string _name = string.Empty;
    private string _description = string.Empty;
    private string _badgeColor = "#38BDF8";
    private bool _isEnabled = true;
    private bool _isExpanded = true;
    private bool _killOnParentExit = true;
    private TaskRuleMode _mode = TaskRuleMode.AlwaysBlock;
    private bool _isParentCurrentlyRunning;
    private int _totalBlockedByGroup;

    public string Id
    {
        get => _id;
        set { _id = value; OnPropertyChanged(); }
    }

    public string Name
    {
        get => _name;
        set { _name = value; OnPropertyChanged(); }
    }

    public string Description
    {
        get => _description;
        set { _description = value; OnPropertyChanged(); }
    }

    public string BadgeColor
    {
        get => _badgeColor;
        set { _badgeColor = value; OnPropertyChanged(); }
    }

    public bool IsEnabled
    {
        get => _isEnabled;
        set { _isEnabled = value; OnPropertyChanged(); OnPropertyChanged(nameof(CurrentStateText)); }
    }

    public bool IsExpanded
    {
        get => _isExpanded;
        set { _isExpanded = value; OnPropertyChanged(); }
    }

    public bool KillOnParentExit
    {
        get => _killOnParentExit;
        set { _killOnParentExit = value; OnPropertyChanged(); }
    }

    public TaskRuleMode Mode
    {
        get => _mode;
        set
        {
            _mode = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ModeDisplayName));
            OnPropertyChanged(nameof(CurrentStateText));
            OnPropertyChanged(nameof(AnchorListSummary));
        }
    }

    public ObservableCollection<string> AnchorProcesses { get; set; } = new();
    public ObservableCollection<BlockedTaskItem> Tasks { get; set; } = new();

    [JsonIgnore]
    public bool IsParentCurrentlyRunning
    {
        get => _isParentCurrentlyRunning;
        set
        {
            if (_isParentCurrentlyRunning == value) return;
            _isParentCurrentlyRunning = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CurrentStateText));
        }
    }

    public int TotalBlockedByGroup
    {
        get => _totalBlockedByGroup;
        set { _totalBlockedByGroup = value; OnPropertyChanged(); }
    }

    [JsonIgnore]
    public string CurrentStateText
    {
        get
        {
            bool es = LocalizationService.Instance.IsSpanish;
            if (!IsEnabled) return es ? "Grupo desactivado" : "Group disabled";

            return Mode switch
            {
                TaskRuleMode.BlockWhenParentInactive => IsParentCurrentlyRunning
                    ? (es ? "Permitido (Padre activo)" : "Allowed (Parent active)")
                    : (es ? "Bloqueando (Padre cerrado)" : "Blocking (Parent closed)"),
                TaskRuleMode.BlockWhenParentActive => IsParentCurrentlyRunning
                    ? (es ? "Bloqueando (Padre activo)" : "Blocking (Parent active)")
                    : (es ? "En espera (Padre cerrado)" : "Standby (Parent closed)"),
                _ => es ? "Bloqueo permanente" : "Always blocking"
            };
        }
    }

    [JsonIgnore]
    public string AnchorListSummary
    {
        get
        {
            bool es = LocalizationService.Instance.IsSpanish;
            if (Mode == TaskRuleMode.AlwaysBlock)
                return es ? "Regla: Bloqueo directo permanente" : "Rule: Always block directly";

            string prefix = es ? "App(s) Padre: " : "Parent App(s): ";
            string val = AnchorProcesses.Count > 0
                ? string.Join(", ", AnchorProcesses)
                : (es ? "Sin app padre configurada" : "No parent app configured");
            return prefix + val;
        }
    }

    [JsonIgnore]
    public string ModeDisplayName
    {
        get
        {
            var loc = LocalizationService.Instance;
            return Mode switch
            {
                TaskRuleMode.BlockWhenParentInactive => loc.ModeOptionInactive,
                TaskRuleMode.BlockWhenParentActive => loc.ModeOptionActive,
                _ => loc.ModeOptionAlways
            };
        }
    }

    [JsonIgnore]
    public string TaskCountBadge
    {
        get
        {
            bool es = LocalizationService.Instance.IsSpanish;
            return es ? $"{Tasks.Count} apps" : $"{Tasks.Count} apps";
        }
    }

    public void RefreshSummaries()
    {
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(AnchorListSummary));
        OnPropertyChanged(nameof(ModeDisplayName));
        OnPropertyChanged(nameof(CurrentStateText));
        OnPropertyChanged(nameof(TaskCountBadge));
        foreach (var t in Tasks)
            t.RefreshLocalization();
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
