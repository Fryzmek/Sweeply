using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Win32;
using Sweeply.App.Models;

namespace Sweeply.App.Services
{
    public class RegistryCleanerService
    {
        public async Task<List<RegistryIssueItem>> ScanRegistryIssuesAsync()
        {
            return await Task.Run(() =>
            {
                var issues = new List<RegistryIssueItem>();
                ScanSharedDlls(issues);
                ScanAppPaths(issues);
                ScanMuiCache(issues);
                return issues;
            });
        }

        private void ScanSharedDlls(List<RegistryIssueItem> issues)
        {
            const string subKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\SharedDLLs";
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(subKeyPath, false);
                if (key == null) return;

                foreach (var filePath in key.GetValueNames())
                {
                    if (!string.IsNullOrWhiteSpace(filePath) && filePath.Contains(":\\") && !File.Exists(filePath))
                    {
                        issues.Add(new RegistryIssueItem
                        {
                            IssueType = "Brakujaca biblioteka współdzielona (DLL)",
                            KeyPath = subKeyPath,
                            ValueName = filePath,
                            InvalidData = filePath,
                            IsCurrentUser = false
                        });
                    }
                }
            }
            catch { }
        }

        private void ScanAppPaths(List<RegistryIssueItem> issues)
        {
            const string subKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths";
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(subKeyPath, false);
                if (key == null) return;

                foreach (var appName in key.GetSubKeyNames())
                {
                    try
                    {
                        using var appKey = key.OpenSubKey(appName, false);
                        string? exePath = appKey?.GetValue(null)?.ToString()?.Trim('\"');
                        if (!string.IsNullOrWhiteSpace(exePath) && exePath.Contains(":\\") && !File.Exists(exePath))
                        {
                            issues.Add(new RegistryIssueItem
                            {
                                IssueType = "Nieistniejąca ścieżka aplikacji",
                                KeyPath = $"{subKeyPath}\\{appName}",
                                ValueName = "(Domyślna)",
                                InvalidData = exePath,
                                IsCurrentUser = false
                            });
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }

        private void ScanMuiCache(List<RegistryIssueItem> issues)
        {
            const string subKeyPath = @"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\MuiCache";
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(subKeyPath, false);
                if (key == null) return;

                foreach (var valName in key.GetValueNames())
                {
                    int exeIndex = valName.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                    if (exeIndex > 0)
                    {
                        string exePath = valName.Substring(0, exeIndex + 4);
                        if (exePath.Contains(":\\") && !File.Exists(exePath))
                        {
                            issues.Add(new RegistryIssueItem
                            {
                                IssueType = "Stary wpis pamięci podręcznej MUI",
                                KeyPath = subKeyPath,
                                ValueName = valName,
                                InvalidData = exePath,
                                IsCurrentUser = true
                            });
                        }
                    }
                }
            }
            catch { }
        }

        public async Task<(int FixedCount, string BackupFilePath)> FixSelectedWithBackupAsync(IEnumerable<RegistryIssueItem> issues)
        {
            return await Task.Run(() =>
            {
                var selected = issues.Where(i => i.IsSelected).ToList();
                if (selected.Count == 0)
                    return (0, string.Empty);

                string backupDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Sweeply_RegistryBackups");
                Directory.CreateDirectory(backupDir);
                int nextSeq = Directory.GetFiles(backupDir, "*.reg").Length + 1;
                string backupPath = Path.Combine(backupDir, $"Backup_{nextSeq}_{DateTime.Now:yyyyMMdd_HHmmss}.reg");

                var sb = new StringBuilder();
                sb.AppendLine("Windows Registry Editor Version 5.00");
                sb.AppendLine();

                int fixedCount = 0;

                foreach (var issue in selected)
                {
                    try
                    {
                        RegistryKey root = issue.IsCurrentUser ? Registry.CurrentUser : Registry.LocalMachine;
                        string hiveName = issue.IsCurrentUser ? "HKEY_CURRENT_USER" : "HKEY_LOCAL_MACHINE";

                        sb.AppendLine($"[{hiveName}\\{issue.KeyPath}]");
                        if (issue.ValueName == "(Domyslna)")
                        {
                            sb.AppendLine($"@=\"{issue.InvalidData.Replace("\\", "\\\\")}\"");
                            root.DeleteSubKeyTree(issue.KeyPath, false);
                        }
                        else
                        {
                            sb.AppendLine($"\"{issue.ValueName.Replace("\\", "\\\\")}\"=\"{issue.InvalidData.Replace("\\", "\\\\")}\"");
                            using var key = root.OpenSubKey(issue.KeyPath, true);
                            key?.DeleteValue(issue.ValueName, false);
                        }
                        sb.AppendLine();
                        fixedCount++;
                    }
                    catch { }
                }

                File.WriteAllText(backupPath, sb.ToString(), Encoding.Unicode);
                return (fixedCount, backupPath);
            });
        }
        public List<RegistryBackupItem> GetAvailableBackups()
        {
            string backupDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Sweeply_RegistryBackups");
            if (!Directory.Exists(backupDir))
                return new List<RegistryBackupItem>();

            return Directory.GetFiles(backupDir, "*.reg")
                .Select(f => new RegistryBackupItem
                {
                    FileName = Path.GetFileName(f),
                    FullPath = f,
                    SequenceNumber = ParseBackupSeq(Path.GetFileNameWithoutExtension(f)),
                    LastWriteUtc = File.GetLastWriteTimeUtc(f)
                })
                .OrderByDescending(x => x.SequenceNumber)
                .ThenByDescending(x => x.LastWriteUtc)
                .ToList();
        }

        private static int ParseBackupSeq(string nameWithoutExt)
        {
            if (nameWithoutExt.StartsWith("Backup_", StringComparison.OrdinalIgnoreCase))
            {
                string rest = nameWithoutExt.Substring("Backup_".Length);
                int us = rest.IndexOf('_');
                string numPart = us > 0 ? rest.Substring(0, us) : rest;
                if (int.TryParse(numPart, out int n))
                    return n;
            }
            return 0;
        }

        public async Task<(bool Success, string Message)> RestoreBackupAsync(string backupFilePath)
        {
            if (string.IsNullOrWhiteSpace(backupFilePath) || !File.Exists(backupFilePath))
                return (false, "Nie znaleziono wybranego pliku kopii rejestru (.reg).");

            return await Task.Run(() =>
            {
                try
                {
                    var psi = new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = "reg.exe",
                        Arguments = $"import \"{backupFilePath}\"",
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true
                    };
                    using var proc = System.Diagnostics.Process.Start(psi);
                    if (proc == null)
                        return (false, "Nie udało się uruchomić narzędzia reg.exe.");

                    string err = proc.StandardError.ReadToEnd();
                    proc.WaitForExit();
                    if (proc.ExitCode == 0)
                        return (true, $"Przywrócono rejestr z kopii: {Path.GetFileName(backupFilePath)}");

                    return (false, string.IsNullOrWhiteSpace(err) ? $"Błąd przywracania (kod {proc.ExitCode})." : err.Trim());
                }
                catch (Exception ex)
                {
                    return (false, $"Błąd przywracania rejestru: {ex.Message}");
                }
            });
        }
    }
}
