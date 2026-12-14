using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Sweeply.App.Helpers;
using Sweeply.App.Models;

namespace Sweeply.App.Services
{
    public class SystemCleanerService
    {
        [DllImport("Shell32.dll", CharSet = CharSet.Unicode)]
        private static extern uint SHEmptyRecycleBin(IntPtr hwnd, string? pszRootPath, uint dwFlags);

        [DllImport("Shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHQueryRecycleBin(string? pszRootPath, ref SHQUERYRBINFO pSHQueryRBInfo);

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        private struct SHQUERYRBINFO
        {
            public int cbSize;
            public long i64Size;
            public long i64NumItems;
        }

        public bool IsAutoCleanDue(string schedule, DateTime lastRunUtc)
        {
            if (string.IsNullOrWhiteSpace(schedule) || schedule == "Off")
                return false;

            if (lastRunUtc == DateTime.MinValue)
                return true;

            TimeSpan elapsed = DateTime.UtcNow - lastRunUtc;
            return schedule switch
            {
                "Startup" => true,
                "Daily" => elapsed.TotalHours >= 24,
                "Every3Days" => elapsed.TotalDays >= 3,
                "Weekly" => elapsed.TotalDays >= 7,
                "Monthly" => elapsed.TotalDays >= 30,
                _ => false
            };
        }

        public async Task<List<JunkCleanItem>> AnalyzeSystemAndBrowsersAsync(IEnumerable<string>? excludedPaths = null)
        {
            return await Task.Run(() =>
            {
                var excluded = (excludedPaths ?? Array.Empty<string>()).Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()).ToList();
                var results = new List<JunkCleanItem>();
                string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

                var targets = new List<(string Category, string Name, string Path)>
                {
                    ("System Windows", "Pliki tymczasowe użytkownika", Path.GetTempPath()),
                    ("System Windows", "Pliki tymczasowe Windows", Path.Combine(winDir, "Temp")),
                    ("System Windows", "Pamięć podręczna miniatur", Path.Combine(localApp, @"Microsoft\Windows\Explorer")),
                    ("System Windows", "Raporty błędów Windows", Path.Combine(localApp, @"Microsoft\Windows\WER")),
                    ("System Windows", "Pobrane aktualizacje Windows", Path.Combine(winDir, @"SoftwareDistribution\Download")),
                    ("Przeglądarki", "Google Chrome - Cache", Path.Combine(localApp, @"Google\Chrome\User Data\Default\Cache")),
                    ("Przeglądarki", "Google Chrome - Code Cache", Path.Combine(localApp, @"Google\Chrome\User Data\Default\Code Cache")),
                    ("Przeglądarki", "Microsoft Edge - Cache", Path.Combine(localApp, @"Microsoft\Edge\User Data\Default\Cache")),
                    ("Przeglądarki", "Brave - Cache", Path.Combine(localApp, @"BraveSoftware\Brave-Browser\User Data\Default\Cache")),
                    ("Przeglądarki", "Opera GX - Cache", Path.Combine(localApp, @"Opera Software\Opera GX Stable\Cache")),
                    ("Aplikacje", "Discord - Cache", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"discord\Cache")),
                    ("Aplikacje", "NVIDIA - DXCache", Path.Combine(localApp, @"NVIDIA\DXCache"))
                };

                foreach (var target in targets)
                {
                    if (!Directory.Exists(target.Path)) continue;
                    if (excluded.Any(ex => target.Path.StartsWith(ex, StringComparison.OrdinalIgnoreCase))) continue;
                    var (bytes, count) = MeasureDirectory(target.Path, target.Name.Contains("miniatur") ? "thumbcache*" : "*");
                    if (bytes > 0)
                    {
                        results.Add(new JunkCleanItem
                        {
                            Category = target.Category,
                            Name = target.Name,
                            Path = target.Path,
                            SizeBytes = bytes,
                            FormattedSize = FormatHelper.FormatBytes(bytes),
                            FilesCount = count,
                            IsSelected = true
                        });
                    }
                }

                var binInfo = new SHQUERYRBINFO { cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO)) };
                if (SHQueryRecycleBin(null, ref binInfo) == 0 && binInfo.i64Size > 0)
                {
                    results.Add(new JunkCleanItem
                    {
                        Category = "System Windows",
                        Name = "Kosz systemowy",
                        Path = "RECYCLE_BIN",
                        SizeBytes = binInfo.i64Size,
                        FormattedSize = FormatHelper.FormatBytes(binInfo.i64Size),
                        FilesCount = (int)binInfo.i64NumItems,
                        IsSelected = true
                    });
                }

                return results.OrderByDescending(r => r.SizeBytes).ToList();
            });
        }

        private static readonly EnumerationOptions SafeRecursive = new()
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint
        };

        private (long Size, int Count) MeasureDirectory(string path, string pattern)
        {
            long total = 0;
            int count = 0;
            try
            {
                var dir = new DirectoryInfo(path);
                foreach (var file in dir.EnumerateFiles(pattern, SafeRecursive))
                {
                    try
                    {
                        total += file.Length;
                        count++;
                    }
                    catch { }
                }
            }
            catch { }
            return (total, count);
        }

        public async Task<(long FreedBytes, int DeletedFiles)> CleanSelectedAsync(IEnumerable<JunkCleanItem> items, IEnumerable<string>? excludedPaths = null)
        {
            return await Task.Run(() =>
            {
                long freed = 0;
                int deleted = 0;

                foreach (var item in items.Where(i => i.IsSelected))
                {
                    if (item.Path == "RECYCLE_BIN")
                    {
                        SHEmptyRecycleBin(IntPtr.Zero, null, 0x00000001 | 0x00000002 | 0x00000004);
                        freed += item.SizeBytes;
                        deleted += item.FilesCount;
                        continue;
                    }

                    var excl = (excludedPaths ?? Array.Empty<string>()).Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()).ToList();
                    if (!Directory.Exists(item.Path)) continue;
                    if (excl.Any(ex => item.Path.StartsWith(ex, StringComparison.OrdinalIgnoreCase))) continue;

                    string pattern = item.Name.Contains("miniatur") ? "thumbcache*" : "*";
                    try
                    {
                        var dir = new DirectoryInfo(item.Path);
                        foreach (var file in dir.EnumerateFiles(pattern, SafeRecursive))
                        {
                            try
                            {
                                long len = file.Length;
                                file.Attributes = FileAttributes.Normal;
                                file.Delete();
                                freed += len;
                                deleted++;
                            }
                            catch { }
                        }

                        if (pattern == "*")
                        {
                            foreach (var sub in dir.EnumerateDirectories("*", new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint }))
                            {
                                try { sub.Delete(true); } catch { }
                            }
                        }
                    }
                    catch (Exception)
                    {
                        // brak dostepu do czesci katalogu - pomijamy i czyscimy dalej
                    }
                }

                return (freed, deleted);
            });
        }
    }
}
