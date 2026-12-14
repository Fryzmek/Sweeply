using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Win32;
using Sweeply.App.Models;

namespace Sweeply.App.Services
{
    public enum RemovalResult { Removed, StillPresent, FailedToStart }

    /// <summary>Odinstalowanie programu: najpierw jego własny dezinstalator, a gdy to nie działa - wymuszone usunięcie folderu i wpisów.</summary>
    public class ProgramRemovalService
    {
        /// <summary>Uruchamia dezinstalator i czeka, aż program zniknie z systemu.</summary>
        public async Task<RemovalResult> TryUninstallAsync(InstalledProgramItem app)
        {
            if (string.IsNullOrWhiteSpace(app.UninstallString)) return RemovalResult.FailedToStart;

            try
            {
                if (app.UninstallString.StartsWith("appx:", StringComparison.OrdinalIgnoreCase))
                {
                    string pkg = app.UninstallString.Substring(5);
                    await Task.Run(() => GameLibraryService.RunPowerShell($"Remove-AppxPackage -Package '{pkg.Replace("'", "''")}'", 120000));
                    return IsStillPresent(app) ? RemovalResult.StillPresent : RemovalResult.Removed;
                }

                if (app.UninstallString.StartsWith("steam://", StringComparison.OrdinalIgnoreCase))
                {
                    Process.Start(new ProcessStartInfo(app.UninstallString) { UseShellExecute = true });
                    // Steam pyta o potwierdzenie we własnym oknie - czekamy aż pliki znikną (max ok. 3 min)
                    for (int i = 0; i < 90; i++)
                    {
                        await Task.Delay(2000);
                        if (!IsStillPresent(app)) return RemovalResult.Removed;
                    }
                    return RemovalResult.StillPresent;
                }

                var (exe, args) = SplitCommand(app.UninstallString);
                var psi = new ProcessStartInfo { FileName = exe, Arguments = args, UseShellExecute = true };
                using var proc = Process.Start(psi);
                if (proc == null) return RemovalResult.FailedToStart;
                await Task.Run(() => proc.WaitForExit(15 * 60 * 1000));

                // część dezinstalatorów kończy się od razu i dokańcza pracę w tle
                for (int i = 0; i < 15; i++)
                {
                    if (!IsStillPresent(app)) return RemovalResult.Removed;
                    await Task.Delay(1500);
                }
                return RemovalResult.StillPresent;
            }
            catch
            {
                return RemovalResult.FailedToStart;
            }
        }

        public bool IsStillPresent(InstalledProgramItem app)
        {
            try
            {
                if (app.Source == "Windows" && !string.IsNullOrEmpty(app.RegistrySubKey))
                {
                    var root = app.RegistryIsUser ? Registry.CurrentUser : Registry.LocalMachine;
                    using var key = root.OpenSubKey(app.RegistrySubKey, false);
                    return key != null;
                }
                if ((app.Source == "Steam" || app.Source == "Epic Games") && !string.IsNullOrEmpty(app.ManifestPath))
                    return File.Exists(app.ManifestPath) || (!string.IsNullOrEmpty(app.InstallLocation) && Directory.Exists(app.InstallLocation));
                if (app.Source == "Sklep Microsoft")
                {
                    string r = GameLibraryService.RunPowerShell($"(Get-AppxPackage | Where-Object {{ $_.PackageFullName -eq '{app.ExternalId.Replace("'", "''")}' }}).Count", 20000);
                    return r.Trim() != "0" && r.Trim() != "";
                }
            }
            catch { }
            return false;
        }

        /// <summary>Wymuszone usunięcie: folder instalacji, wpis w rejestrze, manifest launchera i skróty. Zwraca opis co zrobiono.</summary>
        public async Task<(bool Success, string Message)> ForceRemoveAsync(InstalledProgramItem app)
        {
            return await Task.Run(() =>
            {
                var done = new List<string>();
                var errors = new List<string>();

                if (app.Source == "Sklep Microsoft")
                {
                    GameLibraryService.RunPowerShell($"Remove-AppxPackage -Package '{app.ExternalId.Replace("'", "''")}'", 120000);
                    return (!IsStillPresent(app), "Usunięto aplikację ze Sklepu Microsoft.");
                }

                string loc = (app.InstallLocation ?? string.Empty).Trim().Trim('"').TrimEnd('\\');
                if (!string.IsNullOrEmpty(loc) && Directory.Exists(loc))
                {
                    if (IsSafeToDelete(loc))
                    {
                        try
                        {
                            ClearReadOnly(loc);
                            Directory.Delete(loc, true);
                            done.Add("folder programu");
                        }
                        catch (Exception ex) { errors.Add("folder: " + ex.Message); }
                    }
                    else errors.Add("folder jest chroniony i nie zostanie usunięty");
                }

                if (!string.IsNullOrEmpty(app.ManifestPath) && File.Exists(app.ManifestPath))
                {
                    try { File.Delete(app.ManifestPath); done.Add("wpis w launcherze"); }
                    catch (Exception ex) { errors.Add("manifest: " + ex.Message); }
                }

                if (app.Source == "Windows" && !string.IsNullOrEmpty(app.RegistrySubKey))
                {
                    try
                    {
                        var root = app.RegistryIsUser ? Registry.CurrentUser : Registry.LocalMachine;
                        root.DeleteSubKeyTree(app.RegistrySubKey, false);
                        done.Add("wpis w rejestrze");
                    }
                    catch (Exception ex) { errors.Add("rejestr: " + ex.Message); }
                }

                int lnk = RemoveShortcuts(app.DisplayName);
                if (lnk > 0) done.Add($"skróty ({lnk})");

                bool ok = errors.Count == 0 && done.Count > 0;
                string msg = (done.Count > 0 ? "Usunięto: " + string.Join(", ", done) + "." : "Nic nie znaleziono do usunięcia.")
                             + (errors.Count > 0 ? " Błędy: " + string.Join("; ", errors) : string.Empty);
                return (ok, msg);
            });
        }

        private static int RemoveShortcuts(string name)
        {
            int count = 0;
            if (string.IsNullOrWhiteSpace(name) || name.Length < 4) return 0;
            var dirs = new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
            };
            foreach (string dir in dirs.Where(d => !string.IsNullOrEmpty(d) && Directory.Exists(d)))
            {
                try
                {
                    foreach (string f in Directory.EnumerateFiles(dir, "*.lnk", SearchOption.AllDirectories))
                    {
                        if (string.Equals(Path.GetFileNameWithoutExtension(f), name, StringComparison.OrdinalIgnoreCase))
                        {
                            try { File.Delete(f); count++; } catch { }
                        }
                    }
                }
                catch { }
            }
            return count;
        }

        private static void ClearReadOnly(string dir)
        {
            try
            {
                foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
                {
                    try { if ((f.Attributes & FileAttributes.ReadOnly) != 0) f.Attributes = FileAttributes.Normal; } catch { }
                }
            }
            catch { }
        }

        /// <summary>Nie pozwalamy usunąć korzeni dysków, Windows, Program Files ani profilu użytkownika.</summary>
        private static bool IsSafeToDelete(string path)
        {
            try
            {
                string full = Path.GetFullPath(path).TrimEnd('\\');
                if (full.Length <= 3) return false;
                var blocked = new[]
                {
                    Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                    Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
                }.Where(b => !string.IsNullOrEmpty(b)).Select(b => b.TrimEnd('\\'));
                if (blocked.Any(b => string.Equals(b, full, StringComparison.OrdinalIgnoreCase))) return false;
                string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\');
                if (full.StartsWith(win + "\\", StringComparison.OrdinalIgnoreCase)) return false;
                return true;
            }
            catch { return false; }
        }

        private static (string Exe, string Args) SplitCommand(string raw)
        {
            raw = raw.Trim();
            // MSI: "MsiExec.exe /I{GUID}" -> /X (odinstalowanie)
            if (raw.StartsWith("msiexec", StringComparison.OrdinalIgnoreCase) || raw.StartsWith("\"msiexec", StringComparison.OrdinalIgnoreCase))
                raw = System.Text.RegularExpressions.Regex.Replace(raw, @"/I\s*\{", "/X{", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

            if (raw.StartsWith("\""))
            {
                int end = raw.IndexOf('"', 1);
                if (end > 1) return (raw.Substring(1, end - 1), raw.Substring(end + 1).Trim());
                return (raw.Trim('"'), string.Empty);
            }
            int exeIdx = raw.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exeIdx > 0)
                return (raw.Substring(0, exeIdx + 4), raw.Substring(exeIdx + 4).Trim());
            int sp = raw.IndexOf(' ');
            return sp > 0 ? (raw.Substring(0, sp), raw.Substring(sp + 1)) : (raw, string.Empty);
        }
    }
}
