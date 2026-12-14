using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Win32;
using Sweeply.App.Helpers;
using Sweeply.App.Models;

namespace Sweeply.App.Services
{
    public class StartupAndAppsService
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ApprovedRunPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

        public async Task<List<StartupEntryItem>> GetStartupEntriesAsync()
        {
            return await Task.Run(() =>
            {
                var list = new List<StartupEntryItem>();
                ReadRunHive(Registry.CurrentUser, true, "Rejestr (Bieżący użytkownik)", list);
                ReadRunHive(Registry.LocalMachine, false, "Rejestr (Wszyscy użytkownicy)", list);
                return list;
            });
        }

        private void ReadRunHive(RegistryKey root, bool isUser, string label, List<StartupEntryItem> list)
        {
            try
            {
                using var runKey = root.OpenSubKey(RunKeyPath, false);
                if (runKey == null) return;

                using var approvedKey = root.OpenSubKey(ApprovedRunPath, false);

                foreach (var valName in runKey.GetValueNames())
                {
                    string cmd = runKey.GetValue(valName)?.ToString() ?? string.Empty;
                    bool enabled = true;

                    if (approvedKey?.GetValue(valName) is byte[] state && state.Length > 0)
                    {
                        enabled = state[0] == 2 || state[0] == 6;
                    }

                    list.Add(new StartupEntryItem
                    {
                        Name = valName,
                        Command = cmd,
                        Location = label,
                        RegistrySubKey = RunKeyPath,
                        IsCurrentUser = isUser,
                        IsEnabled = enabled,
                        IsCheckedForAction = false
                    });
                }
            }
            catch { }
        }

        public bool SetStartupState(StartupEntryItem item, bool enable)
        {
            try
            {
                RegistryKey root = item.IsCurrentUser ? Registry.CurrentUser : Registry.LocalMachine;
                using var approvedKey = root.CreateSubKey(ApprovedRunPath, true);
                byte[] flag = new byte[12];
                flag[0] = enable ? (byte)2 : (byte)3;
                approvedKey.SetValue(item.Name, flag, RegistryValueKind.Binary);
                item.IsEnabled = enable;
                return true;
            }
            catch
            {
                return false;
            }
        }

        public bool DeleteStartupEntry(StartupEntryItem item)
        {
            try
            {
                RegistryKey root = item.IsCurrentUser ? Registry.CurrentUser : Registry.LocalMachine;
                using var runKey = root.OpenSubKey(RunKeyPath, true);
                runKey?.DeleteValue(item.Name, false);
                using var approvedKey = root.OpenSubKey(ApprovedRunPath, true);
                approvedKey?.DeleteValue(item.Name, false);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public async Task<List<InstalledProgramItem>> GetInstalledProgramsAsync()
        {
            return await Task.Run(() =>
            {
                var programs = new List<InstalledProgramItem>();
                string[] paths =
                {
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                    @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
                };

                foreach (var path in paths)
                {
                    ReadUninstallKey(Registry.LocalMachine, path, programs);
                    ReadUninstallKey(Registry.CurrentUser, path, programs);
                }

                try { programs.AddRange(GameLibraryService.FindGames()); } catch { }
                try { programs.AddRange(GameLibraryService.FindStoreApps()); } catch { }

                return programs
                    .GroupBy(p => p.DisplayName, StringComparer.OrdinalIgnoreCase)
                    .Select(g => g.First())
                    .OrderBy(p => p.DisplayName)
                    .ToList();
            });
        }

        private void ReadUninstallKey(RegistryKey root, string subPath, List<InstalledProgramItem> list)
        {
            try
            {
                using var baseKey = root.OpenSubKey(subPath, false);
                if (baseKey == null) return;

                foreach (var subName in baseKey.GetSubKeyNames())
                {
                    try
                    {
                        using var appKey = baseKey.OpenSubKey(subName, false);
                        if (appKey == null) continue;

                        string? displayName = appKey.GetValue("DisplayName")?.ToString();
                        string? uninstall = appKey.GetValue("UninstallString")?.ToString();
                        int systemComponent = Convert.ToInt32(appKey.GetValue("SystemComponent") ?? 0);

                        if (string.IsNullOrWhiteSpace(displayName) || string.IsNullOrWhiteSpace(uninstall) || systemComponent == 1)
                            continue;

                        long sizeKb = Convert.ToInt64(appKey.GetValue("EstimatedSize") ?? 0);
                        DateTime? installedOn = null;
                        string rawDate = appKey.GetValue("InstallDate")?.ToString() ?? "";
                        if (rawDate.Length == 8 && DateTime.TryParseExact(rawDate, "yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var dtp))
                            installedOn = dtp;

                        list.Add(new InstalledProgramItem
                        {
                            DisplayName = displayName.Trim(),
                            Publisher = appKey.GetValue("Publisher")?.ToString() ?? "-",
                            DisplayVersion = appKey.GetValue("DisplayVersion")?.ToString() ?? "-",
                            InstallDate = appKey.GetValue("InstallDate")?.ToString() ?? "-",
                            UninstallString = uninstall.Trim(),
                            InstallLocation = appKey.GetValue("InstallLocation")?.ToString() ?? string.Empty,
                            EstimatedSize = sizeKb > 0 ? FormatHelper.FormatBytes(sizeKb * 1024) : "-",
                            SizeBytes = sizeKb * 1024,
                            InstalledOn = installedOn,
                            Source = "Windows",
                            RegistryIsUser = root == Registry.CurrentUser,
                            RegistrySubKey = subPath + "\\" + subName,
                            IsSelectedForUninstall = false
                        });
                    }
                    catch { }
                }
            }
            catch { }
        }

        public void LaunchUninstaller(InstalledProgramItem program)
        {
            if (string.IsNullOrWhiteSpace(program.UninstallString)) return;

            string raw = program.UninstallString;
            string exe;
            string args = string.Empty;

            if (raw.StartsWith("\""))
            {
                int endQuote = raw.IndexOf('\"', 1);
                if (endQuote > 1)
                {
                    exe = raw.Substring(1, endQuote - 1);
                    args = raw.Substring(endQuote + 1).Trim();
                }
                else
                {
                    exe = raw.Trim('\"');
                }
            }
            else
            {
                int spaceIdx = raw.IndexOf(' ');
                if (spaceIdx > 0 && !raw.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    exe = raw.Substring(0, spaceIdx);
                    args = raw.Substring(spaceIdx + 1);
                }
                else
                {
                    exe = raw;
                }
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                Arguments = args,
                UseShellExecute = true
            });
        }
    }
}
