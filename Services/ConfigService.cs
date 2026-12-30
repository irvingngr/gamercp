using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using System.Text.Json;
using GamerCP.Models;

namespace GamerCP.Services;

public class AppPersistedState
{
    public string SchemaVersion { get; set; } = "1.1.27";
    public AppPreferences Preferences { get; set; } = new();
    public List<TaskGroup> TaskGroups { get; set; } = new();
    public List<BlockedTaskItem> UngroupedTasks { get; set; } = new();
    public ServicesOptimizerState ServicesOptimizer { get; set; } = new();
    public List<string> LastUnblockedFirewallExes { get; set; } = new();
}

/// <summary>
/// Manages persistent JSON state for Gamer CP (Preferences, Overlay, Windows Mods,
/// Task Groups with Conditional Rules, Ungrouped Blocked Tasks, and Services Optimizer).
/// </summary>
public class ConfigService
{
    private readonly string _baseDir;
    public string ConfigFolderPath => _baseDir;
    public string StatePath => Path.Combine(_baseDir, "gamercp.state.json");
    public string LogFilePath => Path.Combine(_baseDir, "gamercp.log");

    public ConfigService()
    {
        _baseDir = AppDomain.CurrentDomain.BaseDirectory;
    }

    public AppPersistedState LoadState()
    {
        if (File.Exists(StatePath))
        {
            try
            {
                string json = File.ReadAllText(StatePath, Encoding.UTF8);
                var state = JsonSerializer.Deserialize<AppPersistedState>(json);
                if (state != null)
                {
                    state.Preferences ??= new AppPreferences();
                    state.Preferences.Overlay ??= new OverlaySettings();
                    state.Preferences.Mods ??= new WindowsModsSettings();
                    state.TaskGroups ??= new List<TaskGroup>();
                    state.UngroupedTasks ??= new List<BlockedTaskItem>();
                    state.ServicesOptimizer ??= new ServicesOptimizerState();
                    state.ServicesOptimizer.CustomRules ??= new Dictionary<string, PersistedServiceRule>(StringComparer.OrdinalIgnoreCase);
                    state.ServicesOptimizer.InitialBackups ??= new Dictionary<string, ServiceStartModeOption>(StringComparer.OrdinalIgnoreCase);
                    state.ServicesOptimizer.CustomGroups ??= new List<ServiceCustomGroup>();
                    state.LastUnblockedFirewallExes ??= new List<string>();

                    if (string.IsNullOrWhiteSpace(state.Preferences.Language))
                        state.Preferences.Language = "en";
                    if (string.IsNullOrWhiteSpace(state.Preferences.AccentTheme))
                        state.Preferences.AccentTheme = "WindowsBlue";
                    if (state.Preferences.GlassOpacity < 0.15)
                        state.Preferences.GlassOpacity = 0.40;

                    AssignFastBadges(state);
                    return state;
                }
            }
            catch { }
        }

        var defaults = CreateDefaultState();
        AssignFastBadges(defaults);
        SaveState(defaults);
        return defaults;
    }

    public void SaveState(AppPersistedState state)
    {
        try
        {
            var options = new JsonSerializerOptions { WriteIndented = true };
            string json = JsonSerializer.Serialize(state, options);
            File.WriteAllText(StatePath, json, Encoding.UTF8);
        }
        catch { }
    }

    private static void AssignFastBadges(AppPersistedState state)
    {
        foreach (var group in state.TaskGroups)
        {
            foreach (var task in group.Tasks)
            {
                task.GroupId = group.Id;
                task.Icon = IconExtractorService.GetFastBadgeOrCachedIcon(task.ProcessName, task.ExecutablePath);
            }
        }
        foreach (var task in state.UngroupedTasks)
        {
            task.GroupId = string.Empty;
            task.Icon = IconExtractorService.GetFastBadgeOrCachedIcon(task.ProcessName, task.ExecutablePath);
        }
    }

    public static AppPersistedState CreateDefaultState()
    {
        var adobeGroup = new TaskGroup
        {
            Id = "group-adobe-suite",
            Name = "Adobe Background Suite",
            Description = "Blocks Adobe background brokers and crash reporters while Photoshop, Premiere, Illustrator, or Acrobat are closed.",
            BadgeColor = "#EF4444",
            IsEnabled = true,
            IsExpanded = true,
            KillOnParentExit = true,
            Mode = TaskRuleMode.BlockWhenParentInactive,
            AnchorProcesses = new ObservableCollection<string>
            {
                "Photoshop.exe",
                "Illustrator.exe",
                "AfterFX.exe",
                "Premiere Pro.exe",
                "Acrobat.exe"
            },
            Tasks = new ObservableCollection<BlockedTaskItem>
            {
                MakeTask("adobe crash processor.exe", "group-adobe-suite"),
                MakeTask("adobeipcbroker.exe", "group-adobe-suite"),
                MakeTask("ccxprocess.exe", "group-adobe-suite"),
                MakeTask("Adobe Desktop Service.exe", "group-adobe-suite"),
                MakeTask("CoreSync.exe", "group-adobe-suite"),
                MakeTask("CCLibrary.exe", "group-adobe-suite"),
                MakeTask("acrotray.exe", "group-adobe-suite")
            }
        };

        var gamingFocusGroup = new TaskGroup
        {
            Id = "group-gaming-focus",
            Name = "Gaming / Focus Mode",
            Description = "Automatically closes heavy background apps only while your games are running.",
            BadgeColor = "#38BDF8",
            IsEnabled = false,
            IsExpanded = false,
            KillOnParentExit = false,
            Mode = TaskRuleMode.BlockWhenParentActive,
            AnchorProcesses = new ObservableCollection<string>
            {
                "valorant.exe",
                "cs2.exe",
                "eldenring.exe"
            },
            Tasks = new ObservableCollection<BlockedTaskItem>
            {
                MakeTask("devenv.exe", "group-gaming-focus"),
                MakeTask("java.exe", "group-gaming-focus")
            }
        };

        return new AppPersistedState
        {
            SchemaVersion = "1.0.0",
            Preferences = new AppPreferences
            {
                Language = "en",
                GlassOpacity = 0.40,
                AccentTheme = "WindowsBlue",
                LaunchAtWindowsStartup = true,
                StartMinimizedOnWindowsStartup = true,
                ShowInForegroundOnStart = false,
                MinimizeToTrayOnClose = true,
                StartMonitoringOnAppStart = true
            },
            TaskGroups = new List<TaskGroup> { adobeGroup, gamingFocusGroup },
            UngroupedTasks = new List<BlockedTaskItem>()
        };
    }

    private static BlockedTaskItem MakeTask(string exe, string groupId) => new()
    {
        IsEnabled = true,
        ProcessName = exe,
        GroupId = groupId,
        Description = BlockedTaskItem.InferDefaultDescription(exe)
    };
}
