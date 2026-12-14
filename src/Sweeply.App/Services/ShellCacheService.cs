using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Sweeply.App.Helpers;
using Sweeply.App.Models;

namespace Sweeply.App.Services
{
    /// <summary>
    /// Czyszczenie buforow ikon (iconcache) i miniatur (thumbcache). Pliki sa zablokowane przez Eksploratora,
    /// dlatego Eksplorator jest na chwile zatrzymywany i zawsze uruchamiany ponownie (takze po bledzie).
    /// </summary>
    public class ShellCacheService
    {
        public List<ShellCacheFileItem> GetCacheFiles()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var list = new List<ShellCacheFileItem>();

            string legacy = Path.Combine(local, "IconCache.db");
            if (File.Exists(legacy))
                list.Add(Describe(new FileInfo(legacy), "Ikony"));

            string explorerDir = Path.Combine(local, @"Microsoft\Windows\Explorer");
            if (Directory.Exists(explorerDir))
            {
                try
                {
                    foreach (var f in new DirectoryInfo(explorerDir).EnumerateFiles("iconcache_*.db"))
                        list.Add(Describe(f, "Ikony"));
                    foreach (var f in new DirectoryInfo(explorerDir).EnumerateFiles("thumbcache_*.db"))
                        list.Add(Describe(f, "Miniatury"));
                }
                catch { }
            }

            return list.OrderByDescending(i => i.SizeBytes).ToList();
        }

        private static ShellCacheFileItem Describe(FileInfo f, string kind)
        {
            long len = 0;
            try { len = f.Length; } catch { }
            return new ShellCacheFileItem
            {
                Name = f.Name,
                FullPath = f.FullName,
                SizeBytes = len,
                FormattedSize = FormatHelper.FormatBytes(len),
                Kind = kind
            };
        }

        public async Task<(bool Success, long FreedBytes, int DeletedFiles, int FailedFiles, string Message)> ClearAsync(IProgress<string>? progress)
        {
            return await Task.Run(async () =>
            {
                var files = GetCacheFiles();
                if (files.Count == 0)
                    return (true, 0L, 0, 0, "Bufor ikon i miniatur jest juz pusty.");

                long freed = 0;
                int deleted = 0, failed = 0;
                bool explorerStopped = false;

                try
                {
                    progress?.Report("Zatrzymywanie Eksploratora Windows...");
                    int mySession = Process.GetCurrentProcess().SessionId;
                    foreach (var p in Process.GetProcessesByName("explorer"))
                    {
                        try
                        {
                            if (p.SessionId != mySession) continue;
                            p.Kill(false);
                            await p.WaitForExitAsync(new CancellationTokenSource(4000).Token);
                            explorerStopped = true;
                        }
                        catch { }
                        finally { p.Dispose(); }
                    }

                    await Task.Delay(500);
                    progress?.Report("Usuwanie plików buforu ikon i miniatur...");

                    foreach (var f in files)
                    {
                        bool ok = false;
                        for (int attempt = 0; attempt < 4 && !ok; attempt++)
                        {
                            try
                            {
                                if (!File.Exists(f.FullPath)) { ok = true; break; }
                                File.SetAttributes(f.FullPath, FileAttributes.Normal);
                                File.Delete(f.FullPath);
                                freed += f.SizeBytes;
                                deleted++;
                                ok = true;
                            }
                            catch
                            {
                                await Task.Delay(400);
                            }
                        }
                        if (!ok) failed++;
                    }
                }
                finally
                {
                    progress?.Report("Uruchamianie Eksploratora Windows...");
                    await EnsureExplorerRunningAsync(explorerStopped);
                }

                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = "ie4uinit.exe",
                        Arguments = "-show",
                        UseShellExecute = false,
                        CreateNoWindow = true
                    };
                    using var refresh = Process.Start(psi);
                    if (refresh != null)
                        await refresh.WaitForExitAsync(new CancellationTokenSource(8000).Token);
                }
                catch { }

                string msg = failed == 0
                    ? $"Wyczyszczono bufor ikon i miniatur: {deleted} plików, {FormatHelper.FormatBytes(freed)}. Windows odbuduje go automatycznie."
                    : $"Usunięto {deleted} plików ({FormatHelper.FormatBytes(freed)}), nie udało się usunąć {failed}. Uruchom ponownie komputer i spróbuj jeszcze raz.";
                return (failed == 0, freed, deleted, failed, msg);
            });
        }

        private static async Task EnsureExplorerRunningAsync(bool wasStopped)
        {
            // Winlogon sam wznawia powloke - dajemy mu chwile.
            for (int i = 0; i < 16; i++)
            {
                if (IsExplorerRunning()) return;
                await Task.Delay(500);
            }

            if (!wasStopped && IsExplorerRunning()) return;

            // Awaryjnie: start powloki z uprawnieniami zwyklego uzytkownika (aplikacja dziala jako administrator).
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "runas.exe",
                    Arguments = "/trustlevel:0x20000 \"explorer.exe\"",
                    UseShellExecute = false,
                    CreateNoWindow = true
                });
                await Task.Delay(2500);
            }
            catch { }

            if (!IsExplorerRunning())
            {
                try { Process.Start(new ProcessStartInfo { FileName = "explorer.exe", UseShellExecute = true }); } catch { }
            }
        }

        private static bool IsExplorerRunning()
        {
            Process[] procs = Array.Empty<Process>();
            try
            {
                procs = Process.GetProcessesByName("explorer");
                return procs.Length > 0;
            }
            catch { return false; }
            finally { foreach (var p in procs) p.Dispose(); }
        }
    }
}
