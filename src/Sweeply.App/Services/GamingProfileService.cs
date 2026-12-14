using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Sweeply.App.Helpers;
using Sweeply.App.Models;

namespace Sweeply.App.Services
{
    /// <summary>
    /// Profil Granie: zamyka wybrane, znane z tego, ze sa zbedne w tle, programy i zapisuje liste,
    /// aby mozna bylo je jednym kliknieciem uruchomic ponownie. Nie dotyka uslug ani procesow systemowych.
    /// </summary>
    public class GamingProfileService
    {
        // Programy "opcjonalne" sa wykrywane, ale domyslnie NIE zaznaczone (przegladarki, komunikatory).
        private static readonly HashSet<string> OptionalApps = new(StringComparer.OrdinalIgnoreCase)
        {
            "chrome", "msedge", "firefox", "brave", "opera", "Discord", "Spotify", "Telegram", "Slack", "Zoom", "WhatsApp", "Messenger", "Viber", "EpicGamesLauncher"
        };

        private const string HighPerformanceGuid = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";

        private static readonly (string Process, string Display)[] KnownBackgroundApps =
        {
            ("chrome", "Google Chrome"),
            ("msedge", "Microsoft Edge"),
            ("firefox", "Mozilla Firefox"),
            ("brave", "Brave"),
            ("opera", "Opera"),
            ("Discord", "Discord"),
            ("EpicWebHelper", "Epic Games Web Helper"),
            ("SearchApp", "Wyszukiwanie Windows (SearchApp)"),
            ("YourPhone", "Link z telefonem (YourPhone)"),
            ("GameBar", "Xbox Game Bar"),
            ("OneDrive.Sync.Service", "OneDrive Sync"),
            ("OneDrive", "Microsoft OneDrive"),
            ("Teams", "Microsoft Teams (klasyczny)"),
            ("ms-teams", "Microsoft Teams"),
            ("Skype", "Skype"),
            ("Dropbox", "Dropbox"),
            ("GoogleDriveFS", "Google Drive"),
            ("Slack", "Slack"),
            ("Zoom", "Zoom"),
            ("Telegram", "Telegram"),
            ("Spotify", "Spotify"),
            ("iCloudServices", "iCloud"),
            ("iTunesHelper", "iTunes Helper"),
            ("AdobeCollabSync", "Adobe Collab Sync"),
            ("Creative Cloud", "Adobe Creative Cloud"),
            ("CCXProcess", "Adobe CCX Process"),
            ("PhoneExperienceHost", "Link z telefonem"),
            ("Widgets", "Widgety Windows"),
            ("MEGAsync", "MEGAsync"),
            ("wallpaper32", "Wallpaper Engine"),
            ("wallpaper64", "Wallpaper Engine"),
            ("GameBarFTServer", "Xbox Game Bar (usługa)"),
            ("Cortana", "Cortana"),
            ("HxOutlook", "Poczta Windows"),
            ("WhatsApp", "WhatsApp"),
            ("Messenger", "Messenger"),
            ("Viber", "Viber"),
            ("EpicGamesLauncher", "Epic Games Launcher (opcjonalnie)")
        };

        private readonly string _statePath;
        private readonly ProcessMonitorService _processService = new();

        public GamingProfileService()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sweeply");
            Directory.CreateDirectory(dir);
            _statePath = Path.Combine(dir, "gaming_profile.json");
        }

        public GamingProfileState? LoadState()
        {
            try
            {
                if (!File.Exists(_statePath)) return null;
                var state = JsonSerializer.Deserialize<GamingProfileState>(File.ReadAllText(_statePath));
                return state != null && (state.StoppedApps.Count > 0 || !string.IsNullOrWhiteSpace(state.PreviousPowerPlan) || state.NotificationsMuted || state.GameModeSet) ? state : null;
            }
            catch
            {
                return null;
            }
        }

        private void SaveState(GamingProfileState state)
        {
            File.WriteAllText(_statePath, JsonSerializer.Serialize(state, new JsonSerializerOptions { WriteIndented = true }));
        }

        private void ClearState()
        {
            try { if (File.Exists(_statePath)) File.Delete(_statePath); } catch { }
        }

        public async Task<List<GamingCandidateItem>> ScanBackgroundAppsAsync(IEnumerable<string>? extraProcessNames)
        {
            return await Task.Run(() =>
            {
                int mySession = Process.GetCurrentProcess().SessionId;
                var names = KnownBackgroundApps.ToDictionary(k => k.Process, k => k.Display, StringComparer.OrdinalIgnoreCase);

                foreach (var raw in extraProcessNames ?? Array.Empty<string>())
                {
                    string n = (raw ?? string.Empty).Trim();
                    if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) n = n[..^4];
                    if (string.IsNullOrWhiteSpace(n) || ProcessMonitorService.IsProtectedName(n)) continue;
                    if (!names.ContainsKey(n)) names[n] = n;
                }

                var result = new List<GamingCandidateItem>();
                foreach (var kv in names)
                {
                    Process[] procs = Array.Empty<Process>();
                    try
                    {
                        procs = Process.GetProcessesByName(kv.Key).Where(p => SafeSession(p) == mySession).ToArray();
                        if (procs.Length == 0) continue;

                        long mem = 0;
                        string exe = string.Empty;
                        foreach (var p in procs)
                        {
                            try { mem += p.WorkingSet64; } catch { }
                            if (string.IsNullOrEmpty(exe))
                            {
                                try { exe = p.MainModule?.FileName ?? string.Empty; } catch { }
                            }
                        }

                        result.Add(new GamingCandidateItem
                        {
                            ProcessName = kv.Key,
                            DisplayName = kv.Value,
                            InstanceCount = procs.Length,
                            MemoryBytes = mem,
                            FormattedMemory = FormatHelper.FormatBytes(mem),
                            ExePath = exe,
                            IsSelected = !OptionalApps.Contains(kv.Key),
                            Group = OptionalApps.Contains(kv.Key) ? "Opcjonalne" : "Tło"
                        });
                    }
                    catch { }
                    finally
                    {
                        foreach (var p in procs) p.Dispose();
                    }
                }

                return result.OrderByDescending(r => r.MemoryBytes).ToList();
            });
        }

        private static int SafeSession(Process p)
        {
            try { return p.SessionId; } catch { return -1; }
        }

        public async Task<(int Stopped, long FreedBytes, List<string> Failed, bool PowerBoosted)> ActivateAsync(IEnumerable<GamingCandidateItem> selected, bool boostPower, CancellationToken token, bool muteNotifications = false, bool enableGameMode = false)
        {
            return await Task.Run(async () =>
            {
                var existing = LoadState();
                var state = existing ?? new GamingProfileState { ActivatedAtUtc = DateTime.UtcNow };
                int stopped = 0;
                long freed = 0;
                var failed = new List<string>();
                int mySession = Process.GetCurrentProcess().SessionId;
                bool powerBoosted = false;

                if (boostPower)
                {
                    string? current = GetActivePowerPlan();
                    if (!string.IsNullOrWhiteSpace(current) && !string.Equals(current, HighPerformanceGuid, StringComparison.OrdinalIgnoreCase))
                    {
                        if (RunPowerCfg("/setactive " + HighPerformanceGuid))
                        {
                            powerBoosted = true;
                            state.PreviousPowerPlan ??= current;
                        }
                    }
                }

                if (muteNotifications && !state.NotificationsMuted)
                {
                    try
                    {
                        using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\PushNotifications");
                        state.PreviousToastEnabled = k.GetValue("ToastEnabled") as int? ?? 1;
                        k.SetValue("ToastEnabled", 0, Microsoft.Win32.RegistryValueKind.DWord);
                        state.NotificationsMuted = true;
                    }
                    catch { }
                }

                if (enableGameMode && !state.GameModeSet)
                {
                    try
                    {
                        using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\GameBar");
                        state.PreviousAutoGameMode = k.GetValue("AutoGameModeEnabled") as int?;
                        k.SetValue("AutoGameModeEnabled", 1, Microsoft.Win32.RegistryValueKind.DWord);
                        k.SetValue("AllowAutoGameMode", 1, Microsoft.Win32.RegistryValueKind.DWord);
                        state.GameModeSet = true;
                    }
                    catch { }
                }

                foreach (var cand in selected.Where(c => c.IsSelected))
                {
                    token.ThrowIfCancellationRequested();
                    if (ProcessMonitorService.IsProtectedName(cand.ProcessName)) continue;

                    Process[] procs = Process.GetProcessesByName(cand.ProcessName).Where(p => SafeSession(p) == mySession).ToArray();
                    bool anyFailed = false;
                    long memBefore = 0;

                    foreach (var p in procs)
                    {
                        try
                        {
                            memBefore += SafeWorkingSet(p);
                            bool hasWindow = false;
                            try { hasWindow = p.MainWindowHandle != IntPtr.Zero; } catch { }
                            if (hasWindow)
                            {
                                try { p.CloseMainWindow(); } catch { }
                                if (await WaitAsync(p, 2500)) continue;
                            }
                            p.Kill(false);
                            if (!await WaitAsync(p, 3000)) anyFailed = true;
                        }
                        catch (InvalidOperationException) { }
                        catch { anyFailed = true; }
                        finally { p.Dispose(); }
                    }

                    if (anyFailed)
                    {
                        failed.Add(cand.DisplayName);
                        continue;
                    }

                    stopped++;
                    freed += memBefore;
                    if (!state.StoppedApps.Any(s => string.Equals(s.ProcessName, cand.ProcessName, StringComparison.OrdinalIgnoreCase)))
                    {
                        state.StoppedApps.Add(new GamingStoppedApp
                        {
                            ProcessName = cand.ProcessName,
                            DisplayName = cand.DisplayName,
                            ExePath = cand.ExePath
                        });
                    }
                }

                if (state.StoppedApps.Count > 0 || !string.IsNullOrWhiteSpace(state.PreviousPowerPlan) || state.NotificationsMuted || state.GameModeSet)
                    SaveState(state);

                return (stopped, freed, failed, powerBoosted);
            }, token);
        }

        private static string? GetActivePowerPlan()
        {
            try
            {
                var psi = new ProcessStartInfo("powercfg.exe", "/getactivescheme")
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true
                };
                using var p = Process.Start(psi);
                if (p == null) return null;
                string o = p.StandardOutput.ReadToEnd();
                p.WaitForExit(4000);
                var m = System.Text.RegularExpressions.Regex.Match(o, "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
                return m.Success ? m.Value : null;
            }
            catch { return null; }
        }

        private static bool RunPowerCfg(string args)
        {
            try
            {
                var psi = new ProcessStartInfo("powercfg.exe", args) { UseShellExecute = false, CreateNoWindow = true };
                using var p = Process.Start(psi);
                if (p == null) return false;
                if (!p.WaitForExit(5000)) return false;
                return p.ExitCode == 0;
            }
            catch { return false; }
        }

        private static long SafeWorkingSet(Process p)
        {
            try { return p.WorkingSet64; } catch { return 0; }
        }

        private static async Task<bool> WaitAsync(Process p, int timeoutMs)
        {
            try
            {
                using var cts = new CancellationTokenSource(timeoutMs);
                await p.WaitForExitAsync(cts.Token);
                return true;
            }
            catch (OperationCanceledException) { return false; }
            catch { return p.HasExited; }
        }

        public async Task<(int Restored, List<string> Failed)> RestoreAsync()
        {
            return await Task.Run(async () =>
            {
                var state = LoadState();
                var failed = new List<string>();
                int restored = 0;
                if (state == null) return (0, failed);

                if (!string.IsNullOrWhiteSpace(state.PreviousPowerPlan))
                {
                    if (!RunPowerCfg("/setactive " + state.PreviousPowerPlan))
                        failed.Add("plan zasilania (przywróć ręcznie w Opcjach zasilania)");
                }

                if (state.NotificationsMuted)
                {
                    try
                    {
                        using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\PushNotifications");
                        k.SetValue("ToastEnabled", state.PreviousToastEnabled ?? 1, Microsoft.Win32.RegistryValueKind.DWord);
                    }
                    catch { failed.Add("powiadomienia (włącz ręcznie w Ustawieniach Windows)"); }
                }
                if (state.GameModeSet)
                {
                    try
                    {
                        using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\GameBar");
                        if (state.PreviousAutoGameMode.HasValue) k.SetValue("AutoGameModeEnabled", state.PreviousAutoGameMode.Value, Microsoft.Win32.RegistryValueKind.DWord);
                        else k.DeleteValue("AutoGameModeEnabled", false);
                    }
                    catch { }
                }

                foreach (var app in state.StoppedApps)
                {
                    try
                    {
                        if (Process.GetProcessesByName(app.ProcessName).Length > 0)
                        {
                            restored++;
                            continue;
                        }

                        if (string.IsNullOrWhiteSpace(app.ExePath) || !File.Exists(app.ExePath))
                        {
                            failed.Add($"{app.DisplayName} (brak pliku programu)");
                            continue;
                        }

                        // Uruchomienie przez Eksploratora: program startuje z uprawnieniami zwyklego uzytkownika, nie administratora.
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = "explorer.exe",
                            Arguments = $"\"{app.ExePath}\"",
                            UseShellExecute = true
                        });
                        restored++;
                        await Task.Delay(400);
                    }
                    catch (Exception ex)
                    {
                        failed.Add($"{app.DisplayName} ({ex.Message})");
                    }
                }

                ClearState();
                return (restored, failed);
            });
        }
    }
}
