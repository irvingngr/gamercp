using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using GamerCP.Models;

namespace GamerCP.Services;

public enum FirewallBlockDirection
{
    Both,
    OutboundOnly,
    InboundOnly
}

/// <summary>
/// Integrated Windows Firewall Blocker inspired by prince-jacob/FirewallBlocker_Win.
/// Scans folders recursively for .exe files, inspects live Inbound/Outbound block rules,
/// and blocks/unblocks selected executables cleanly via Windows Firewall COM API (with netsh fallback).
/// </summary>
public class FirewallService
{
    private const string RulePrefix = "GamerCP_BlockedExe_";
    private const string LegacyPrefix = "BlockedExe_";
    private static readonly Regex SafeNameRegex = new(@"[\\/:*?""<>|]", RegexOptions.Compiled);

    public static string BuildRuleName(string fullPath, bool inbound)
    {
        string safe = SafeNameRegex.Replace(fullPath, "_");
        return $"{RulePrefix}{safe}_{(inbound ? "Inbound" : "Outbound")}";
    }

    public static string BuildLegacyRuleName(string fullPath, bool inbound)
    {
        string safe = SafeNameRegex.Replace(fullPath, "_");
        return $"{LegacyPrefix}{safe}_{(inbound ? "Inbound" : "Outbound")}";
    }

    public Task<List<FirewallExeItem>> ScanFolderAsync(string folderPath)
    {
        return Task.Run(() =>
        {
            var results = new List<FirewallExeItem>();
            if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
                return results;

            var blockedMap = QueryBlockedExecutablePaths();

            var opts = new EnumerationOptions
            {
                IgnoreInaccessible = true,
                RecurseSubdirectories = true,
                MatchCasing = MatchCasing.CaseInsensitive
            };

            foreach (var file in Directory.EnumerateFiles(folderPath, "*.exe", opts))
            {
                try
                {
                    blockedMap.TryGetValue(file, out var flags);
                    results.Add(new FirewallExeItem
                    {
                        IsSelected = false,
                        FileName = Path.GetFileName(file),
                        FullPath = file,
                        DirectoryPath = Path.GetDirectoryName(file) ?? string.Empty,
                        IsInboundBlocked = flags.Inbound,
                        IsOutboundBlocked = flags.Outbound,
                        Icon = IconExtractorService.GetFastBadgeOrCachedIcon(Path.GetFileName(file), file)
                    });
                }
                catch { }
            }

            return results.OrderBy(r => r.FileName, StringComparer.OrdinalIgnoreCase).ToList();
        });
    }

    public Task<List<FirewallExeItem>> GetManagedBlockedExecutablesAsync(bool includeAllWindowsBlocks = true)
    {
        return Task.Run(() =>
        {
            DeduplicateBlockRules();
            var blockedMap = QueryBlockedExecutablePaths(managedOnly: !includeAllWindowsBlocks);
            var list = new List<FirewallExeItem>();

            foreach (var kv in blockedMap)
            {
                string path = kv.Key;
                if (!path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                if (!kv.Value.Inbound && !kv.Value.Outbound) continue;

                string name = Path.GetFileName(path);
                list.Add(new FirewallExeItem
                {
                    IsSelected = false,
                    FileName = string.IsNullOrWhiteSpace(name) ? path : name,
                    FullPath = path,
                    DirectoryPath = Path.GetDirectoryName(path) ?? string.Empty,
                    IsInboundBlocked = kv.Value.Inbound,
                    IsOutboundBlocked = kv.Value.Outbound,
                    Icon = IconExtractorService.GetFastBadgeOrCachedIcon(name, path)
                });
            }

            return list.OrderBy(x => x.FileName, StringComparer.OrdinalIgnoreCase).ToList();
        });
    }

    public (bool Inbound, bool Outbound) GetExecutableStatus(string exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath)) return (false, false);
        var map = QueryBlockedExecutablePaths(managedOnly: false);
        return map.TryGetValue(exePath, out var flags) ? flags : (false, false);
    }

    public Task<int> BlockExecutablesAsync(IEnumerable<FirewallExeItem> items, FirewallBlockDirection direction = FirewallBlockDirection.Both)
    {
        var list = items.Where(i => !string.IsNullOrWhiteSpace(i.FullPath)).ToList();
        return Task.Run(() =>
        {
            int blockedCount = 0;
            foreach (var item in list)
            {
                if (!File.Exists(item.FullPath)) continue;

                bool applyIn = direction is FirewallBlockDirection.Both or FirewallBlockDirection.InboundOnly;
                bool applyOut = direction is FirewallBlockDirection.Both or FirewallBlockDirection.OutboundOnly;

                bool okIn = applyIn && AddFirewallBlockRule(item.FullPath, inbound: true);
                bool okOut = applyOut && AddFirewallBlockRule(item.FullPath, inbound: false);

                if (okIn || okOut)
                {
                    blockedCount++;
                    if (okIn) item.IsInboundBlocked = true;
                    if (okOut) item.IsOutboundBlocked = true;
                }
            }
            return blockedCount;
        });
    }

    public Task<int> RemoveBlocksAsync(IEnumerable<FirewallExeItem> items)
    {
        var list = items.Where(i => !string.IsNullOrWhiteSpace(i.FullPath)).ToList();
        return Task.Run(() =>
        {
            int removedCount = 0;
            foreach (var item in list)
            {
                bool removed = RemoveFirewallRulesForPath(item.FullPath);
                if (removed)
                {
                    removedCount++;
                    item.IsInboundBlocked = false;
                    item.IsOutboundBlocked = false;
                }
            }
            return removedCount;
        });
    }

    private static Dictionary<string, (bool Inbound, bool Outbound)> QueryBlockedExecutablePaths(bool managedOnly = false)
    {
        var map = new Dictionary<string, (bool Inbound, bool Outbound)>(StringComparer.OrdinalIgnoreCase);

        try
        {
            Type? policyType = Type.GetTypeFromProgID("HNetCfg.FwPolicy2");
            if (policyType == null) return map;

            dynamic policy = Activator.CreateInstance(policyType)!;
            foreach (dynamic rule in policy.Rules)
            {
                try
                {
                    bool enabled = rule.Enabled;
                    int action = rule.Action; // 0 = NET_FW_ACTION_BLOCK
                    if (!enabled || action != 0) continue;

                    string? appName = rule.ApplicationName as string;
                    if (string.IsNullOrWhiteSpace(appName)) continue;

                    string ruleName = rule.Name as string ?? string.Empty;
                    if (managedOnly &&
                        !ruleName.StartsWith(RulePrefix, StringComparison.OrdinalIgnoreCase) &&
                        !ruleName.StartsWith(LegacyPrefix, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    string expanded = Environment.ExpandEnvironmentVariables(appName);
                    int dir = rule.Direction; // 1 = In, 2 = Out
                    map.TryGetValue(expanded, out var current);
                    if (dir == 1) current.Inbound = true;
                    else if (dir == 2) current.Outbound = true;
                    map[expanded] = current;
                }
                catch { }
            }
        }
        catch { }

        return map;
    }

    /// <summary>
    /// Removes every block rule (any name, duplicated or not) that targets the given exe and direction (1=In, 2=Out).
    /// </summary>
    private static void RemoveBlockRulesForPathAndDirection(dynamic policy, string exePath, int direction)
    {
        var names = new List<string>();
        foreach (dynamic rule in policy.Rules)
        {
            try
            {
                string? app = rule.ApplicationName as string;
                if (rule.Action != 0 || rule.Direction != direction || string.IsNullOrWhiteSpace(app)) continue;
                if (!string.Equals(Environment.ExpandEnvironmentVariables(app!), exePath, StringComparison.OrdinalIgnoreCase)) continue;
                names.Add(rule.Name as string ?? string.Empty);
            }
            catch { }
        }
        // Rules.Remove(name) removes one rule per call, so call it once per match.
        foreach (var n in names)
        {
            if (string.IsNullOrWhiteSpace(n)) continue;
            try { policy.Rules.Remove(n); } catch { }
        }
    }

    /// <summary>
    /// Collapses duplicated block rules (same exe + direction) into a single canonical Gamer CP rule,
    /// so edits apply to the whole set and the list reflects the real state.
    /// </summary>
    private static void DeduplicateBlockRules()
    {
        try
        {
            Type? policyType = Type.GetTypeFromProgID("HNetCfg.FwPolicy2");
            if (policyType == null) return;
            dynamic policy = Activator.CreateInstance(policyType)!;
            var counts = new Dictionary<(string, int), int>();
            foreach (dynamic rule in policy.Rules)
            {
                try
                {
                    string? app = rule.ApplicationName as string;
                    if (rule.Action != 0 || string.IsNullOrWhiteSpace(app)) continue;
                    string rn = rule.Name as string ?? string.Empty;
                    if (!rn.StartsWith(RulePrefix, StringComparison.OrdinalIgnoreCase) &&
                        !rn.StartsWith(LegacyPrefix, StringComparison.OrdinalIgnoreCase)) continue;
                    var key = (Environment.ExpandEnvironmentVariables(app!).ToLowerInvariant(), (int)rule.Direction);
                    counts[key] = counts.TryGetValue(key, out var c) ? c + 1 : 1;
                }
                catch { }
            }
            foreach (var kv in counts.Where(k => k.Value > 1))
            {
                // Re-adding removes all matches first, leaving exactly one rule.
                // Path is lower-cased in the key; recover the real path from the rule.
                string? real = null;
                foreach (dynamic rule in policy.Rules)
                {
                    try
                    {
                        string? app = rule.ApplicationName as string;
                        if (app != null && rule.Action == 0 && (int)rule.Direction == kv.Key.Item2 &&
                            string.Equals(Environment.ExpandEnvironmentVariables(app!), kv.Key.Item1, StringComparison.OrdinalIgnoreCase))
                        { real = Environment.ExpandEnvironmentVariables(app!); break; }
                    }
                    catch { }
                }
                if (real != null) AddFirewallBlockRule(real, kv.Key.Item2 == 1);
            }
        }
        catch { }
    }

    private static bool AddFirewallBlockRule(string exePath, bool inbound)
    {
        string ruleName = BuildRuleName(exePath, inbound);

        // Try native Windows Firewall COM API first (instant, no subprocess overhead)
        try
        {
            Type? policyType = Type.GetTypeFromProgID("HNetCfg.FwPolicy2");
            Type? ruleType = Type.GetTypeFromProgID("HNetCfg.FWRule");
            if (policyType != null && ruleType != null)
            {
                dynamic policy = Activator.CreateInstance(policyType)!;
                RemoveBlockRulesForPathAndDirection(policy, exePath, inbound ? 1 : 2);

                dynamic rule = Activator.CreateInstance(ruleType)!;
                rule.Name = ruleName;
                rule.Description = "Blocked by Gamer CP Firewall Blocker";
                rule.ApplicationName = exePath;
                rule.Direction = inbound ? 1 : 2; // 1=NET_FW_RULE_DIR_IN, 2=NET_FW_RULE_DIR_OUT
                rule.Action = 0;                  // 0=NET_FW_ACTION_BLOCK
                rule.Profiles = 0x7FFFFFFF;       // All profiles (Domain, Private, Public)
                rule.Enabled = true;

                policy.Rules.Add(rule);
                return true;
            }
        }
        catch { }

        // Fallback to silent netsh advfirewall
        string dirArg = inbound ? "in" : "out";
        return RunNetsh($"advfirewall firewall add rule name=\"{ruleName}\" dir={dirArg} action=block program=\"{exePath}\" enable=yes");
    }

    private static bool RemoveFirewallRulesForPath(string exePath)
    {
        bool anyRemoved = false;
        string[] candidateNames =
        [
            BuildRuleName(exePath, true),
            BuildRuleName(exePath, false),
            BuildLegacyRuleName(exePath, true),
            BuildLegacyRuleName(exePath, false)
        ];

        try
        {
            Type? policyType = Type.GetTypeFromProgID("HNetCfg.FwPolicy2");
            if (policyType != null)
            {
                dynamic policy = Activator.CreateInstance(policyType)!;
                var toRemove = new List<string>(candidateNames);

                foreach (dynamic rule in policy.Rules)
                {
                    try
                    {
                        string? appName = rule.ApplicationName as string;
                        int action = rule.Action;
                        if (action == 0 && !string.IsNullOrWhiteSpace(appName))
                        {
                            string expanded = Environment.ExpandEnvironmentVariables(appName);
                            if (string.Equals(expanded, exePath, StringComparison.OrdinalIgnoreCase))
                            {
                                string rName = rule.Name as string ?? string.Empty;
                                if (!string.IsNullOrWhiteSpace(rName))
                                    toRemove.Add(rName);
                            }
                        }
                    }
                    catch { }
                }

                foreach (var name in toRemove.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    try
                    {
                        for (int i = 0; i < 50; i++)
                        {
                            bool exists = false;
                            foreach (dynamic r in policy.Rules)
                            {
                                try { if (string.Equals(r.Name as string, name, StringComparison.OrdinalIgnoreCase)) { exists = true; break; } } catch { }
                            }
                            if (!exists) break;
                            policy.Rules.Remove(name);
                            anyRemoved = true;
                        }
                    }
                    catch { }
                }

                if (anyRemoved) return true;
            }
        }
        catch { }

        // Fallback to netsh deletion by name and program path
        foreach (var name in candidateNames)
        {
            if (RunNetsh($"advfirewall firewall delete rule name=\"{name}\""))
                anyRemoved = true;
        }
        if (RunNetsh($"advfirewall firewall delete rule name=all program=\"{exePath}\""))
            anyRemoved = true;

        return anyRemoved;
    }

    private static bool RunNetsh(string args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo
            {
                FileName = "netsh.exe",
                Arguments = args,
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden
            });
            p?.WaitForExit(3000);
            return p?.ExitCode == 0;
        }
        catch { return false; }
    }
}
