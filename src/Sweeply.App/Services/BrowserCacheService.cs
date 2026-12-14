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
    /// Czysci wylacznie jawnie wskazane katalogi pamieci podrecznej. Nigdy nie dotyka ciasteczek,
    /// zapisanych hasel, Local Storage, IndexedDB, Service Worker ani historii - uzytkownik zostaje zalogowany.
    /// </summary>
    public class BrowserCacheService
    {
        private record BrowserDef(string Name, string UserDataRoot, string[] ProcessNames, bool RootIsProfile, bool IsFirefox = false);

        private static readonly string[] ChromiumProfileCacheDirs =
        {
            "Cache", "Code Cache", "GPUCache", "DawnGraphiteCache", "DawnWebGPUCache"
        };

        private static readonly string[] ChromiumRootCacheDirs =
        {
            "ShaderCache", "GrShaderCache", "GraphiteDawnCache"
        };

        private static readonly string[] FirefoxProfileCacheDirs =
        {
            "cache2", "startupCache", "shader-cache", "jumpListCache"
        };

        private static List<BrowserDef> GetBrowsers()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return new List<BrowserDef>
            {
                new("Google Chrome", Path.Combine(local, @"Google\Chrome\User Data"), new[] { "chrome" }, false),
                new("Microsoft Edge", Path.Combine(local, @"Microsoft\Edge\User Data"), new[] { "msedge" }, false),
                new("Brave", Path.Combine(local, @"BraveSoftware\Brave-Browser\User Data"), new[] { "brave" }, false),
                new("Vivaldi", Path.Combine(local, @"Vivaldi\User Data"), new[] { "vivaldi" }, false),
                new("Opera", Path.Combine(local, @"Opera Software\Opera Stable"), new[] { "opera" }, true),
                new("Opera GX", Path.Combine(local, @"Opera Software\Opera GX Stable"), new[] { "opera" }, true),
                new("Mozilla Firefox", Path.Combine(local, @"Mozilla\Firefox\Profiles"), new[] { "firefox" }, false, true)
            };
        }

        public async Task<List<BrowserCacheItem>> AnalyzeAsync(IEnumerable<string>? excludedPaths, IProgress<string>? progress, CancellationToken token)
        {
            return await Task.Run(() =>
            {
                var excluded = FileSystemHelper.NormalizeExclusions(excludedPaths);
                var results = new List<BrowserCacheItem>();

                foreach (var browser in GetBrowsers())
                {
                    token.ThrowIfCancellationRequested();
                    if (!Directory.Exists(browser.UserDataRoot)) continue;

                    progress?.Report($"Analiza pamięci podręcznej: {browser.Name}...");
                    var (paths, profiles) = CollectCachePaths(browser);
                    paths = paths.Where(p => !FileSystemHelper.IsExcluded(p, excluded)).ToList();
                    if (paths.Count == 0) continue;

                    long bytes = 0;
                    int files = 0;
                    foreach (var path in paths)
                    {
                        var (b, f) = FileSystemHelper.MeasureFolder(path, token);
                        bytes += b;
                        files += f;
                    }

                    if (bytes <= 0) continue;

                    bool running = IsRunning(browser.ProcessNames);
                    results.Add(new BrowserCacheItem
                    {
                        Browser = browser.Name,
                        ProfilesCount = profiles,
                        SizeBytes = bytes,
                        FormattedSize = FormatHelper.FormatBytes(bytes),
                        FilesCount = files,
                        CachePaths = paths,
                        ProcessNames = browser.ProcessNames,
                        IsRunning = running,
                        IsSelected = !running,
                        StatusText = running ? "Działa - zamknij przeglądarkę" : "Gotowe do czyszczenia"
                    });
                }

                return results.OrderByDescending(r => r.SizeBytes).ToList();
            }, token);
        }

        private static (List<string> Paths, int Profiles) CollectCachePaths(BrowserDef browser)
        {
            var paths = new List<string>();
            int profiles = 0;

            try
            {
                if (browser.IsFirefox)
                {
                    foreach (var profile in Directory.EnumerateDirectories(browser.UserDataRoot))
                    {
                        bool any = false;
                        foreach (var name in FirefoxProfileCacheDirs)
                        {
                            string p = Path.Combine(profile, name);
                            if (Directory.Exists(p)) { paths.Add(p); any = true; }
                        }
                        if (any) profiles++;
                    }
                    return (paths, profiles);
                }

                var profileDirs = new List<string>();
                if (browser.RootIsProfile)
                {
                    profileDirs.Add(browser.UserDataRoot);
                }
                else
                {
                    foreach (var dir in Directory.EnumerateDirectories(browser.UserDataRoot))
                    {
                        string name = Path.GetFileName(dir);
                        if (name.Equals("Default", StringComparison.OrdinalIgnoreCase) ||
                            name.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase) ||
                            name.Equals("Guest Profile", StringComparison.OrdinalIgnoreCase))
                            profileDirs.Add(dir);
                    }

                    foreach (var name in ChromiumRootCacheDirs)
                    {
                        string p = Path.Combine(browser.UserDataRoot, name);
                        if (Directory.Exists(p)) paths.Add(p);
                    }
                }

                foreach (var profile in profileDirs)
                {
                    bool any = false;
                    foreach (var name in ChromiumProfileCacheDirs)
                    {
                        string p = Path.Combine(profile, name);
                        if (Directory.Exists(p)) { paths.Add(p); any = true; }
                    }
                    if (any) profiles++;
                }
            }
            catch { }

            return (paths, profiles);
        }

        public static bool IsRunning(IEnumerable<string> processNames)
        {
            foreach (var name in processNames)
            {
                Process[] procs = Array.Empty<Process>();
                try
                {
                    procs = Process.GetProcessesByName(name);
                    if (procs.Length > 0) return true;
                }
                catch { }
                finally
                {
                    foreach (var p in procs) p.Dispose();
                }
            }
            return false;
        }

        public async Task<(long FreedBytes, int DeletedFiles, int SkippedFiles, List<string> SkippedBrowsers)> CleanAsync(
            IEnumerable<BrowserCacheItem> items, IEnumerable<string>? excludedPaths, IProgress<string>? progress, CancellationToken token)
        {
            return await Task.Run(() =>
            {
                var excluded = FileSystemHelper.NormalizeExclusions(excludedPaths);
                long freed = 0;
                int deleted = 0, skipped = 0;
                var skippedBrowsers = new List<string>();

                foreach (var item in items.Where(i => i.IsSelected))
                {
                    token.ThrowIfCancellationRequested();

                    if (IsRunning(item.ProcessNames))
                    {
                        skippedBrowsers.Add(item.Browser);
                        continue;
                    }

                    progress?.Report($"Czyszczenie: {item.Browser}...");
                    foreach (var path in item.CachePaths)
                    {
                        if (!Directory.Exists(path) || FileSystemHelper.IsExcluded(path, excluded)) continue;
                        CleanDirectoryContents(path, token, ref freed, ref deleted, ref skipped);
                    }
                }

                return (freed, deleted, skipped, skippedBrowsers);
            }, token);
        }

        private static void CleanDirectoryContents(string path, CancellationToken token, ref long freed, ref int deleted, ref int skipped)
        {
            var dir = new DirectoryInfo(path);

            foreach (var file in FileSystemHelper.EnumerateFilesSafe(path, token).ToList())
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    long len = file.Length;
                    file.Attributes = FileAttributes.Normal;
                    file.Delete();
                    freed += len;
                    deleted++;
                }
                catch (OperationCanceledException) { throw; }
                catch { skipped++; }
            }

            try
            {
                foreach (var sub in dir.EnumerateDirectories())
                {
                    if ((sub.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    try { sub.Delete(true); } catch { }
                }
            }
            catch { }
        }
    }
}
