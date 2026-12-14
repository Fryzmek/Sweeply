using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Sweeply.App.Helpers;
using Sweeply.App.Models;

namespace Sweeply.App.Services
{
    public class DiskInsightService
    {
        private static readonly string[] ProtectedFolderNames =
        {
            "$Recycle.Bin", "System Volume Information", "Recovery", "$WinREAgent", "Config.Msi", "Windows.old"
        };

        private static readonly Dictionary<string, string[]> CategoryExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Filmy"] = new[] { ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".flv", ".webm", ".m4v", ".mpg", ".mpeg", ".3gp", ".vob" },
            ["Obrazy"] = new[] { ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp", ".tif", ".tiff", ".heic", ".svg", ".raw", ".cr2", ".nef", ".arw", ".psd", ".ico" },
            ["Muzyka i audio"] = new[] { ".mp3", ".wav", ".flac", ".aac", ".ogg", ".m4a", ".wma", ".opus" },
            ["Archiwa"] = new[] { ".zip", ".rar", ".7z", ".tar", ".gz", ".bz2", ".xz", ".cab", ".tgz", ".zst" },
            ["Instalatory"] = new[] { ".msi", ".msix", ".msp", ".appx", ".appxbundle", ".msixbundle" },
            ["Obrazy dysków i maszyn wirtualnych"] = new[] { ".iso", ".img", ".vhd", ".vhdx", ".vmdk", ".vdi", ".wim", ".esd" },
            ["Dokumenty"] = new[] { ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".odt", ".ods", ".rtf", ".txt", ".csv", ".epub" },
            ["Programy i biblioteki"] = new[] { ".exe", ".dll", ".sys", ".ocx", ".com" },
            ["Logi i pliki tymczasowe"] = new[] { ".log", ".tmp", ".temp", ".bak", ".old", ".dmp", ".etl" }
        };

        private static readonly string[] InstallerNameHints = { "setup", "install", "installer", "instalator" };

        private static readonly Dictionary<string, string> ExtensionToCategory = BuildExtensionMap();

        private static Dictionary<string, string> BuildExtensionMap()
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in CategoryExtensions)
                foreach (var ext in kv.Value)
                    map[ext] = kv.Key;
            return map;
        }

        // ---------- Puste foldery ----------

        public async Task<List<EmptyFolderItem>> FindEmptyFoldersAsync(string root, IEnumerable<string>? excludedPaths, IProgress<string>? progress, CancellationToken token)
        {
            return await Task.Run(() =>
            {
                var excluded = FileSystemHelper.NormalizeExclusions(excludedPaths);
                var skipPrefixes = BuildEmptyFolderSkipList(root);
                var result = new List<EmptyFolderItem>();
                var stack = new Stack<string>();
                stack.Push(root);
                int visited = 0;

                while (stack.Count > 0)
                {
                    token.ThrowIfCancellationRequested();
                    string current = stack.Pop();
                    visited++;
                    if (visited % 400 == 0)
                        progress?.Report($"Sprawdzono {visited} folderów, znaleziono puste: {result.Count}...");

                    try
                    {
                        var di = new DirectoryInfo(current);
                        if ((di.Attributes & FileAttributes.ReparsePoint) != 0) continue;

                        bool hasEntries = false;
                        foreach (var sub in di.EnumerateFileSystemInfos())
                        {
                            hasEntries = true;
                            if (sub is DirectoryInfo subDir && (subDir.Attributes & FileAttributes.ReparsePoint) == 0)
                            {
                                string full = subDir.FullName;
                                if (IsProtectedFolder(full, skipPrefixes) || FileSystemHelper.IsExcluded(full, excluded)) continue;
                                stack.Push(full);
                            }
                        }

                        if (!hasEntries && !string.Equals(current.TrimEnd('\\'), root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                        {
                            result.Add(new EmptyFolderItem { Name = di.Name, FullPath = di.FullName });
                        }
                    }
                    catch (OperationCanceledException) { throw; }
                    catch { }
                }

                return result.OrderBy(r => r.FullPath, StringComparer.OrdinalIgnoreCase).ToList();
            }, token);
        }

        private static List<string> BuildEmptyFolderSkipList(string root)
        {
            var all = new List<string>();
            string sysRoot = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (!string.IsNullOrWhiteSpace(sysRoot)) all.Add(sysRoot);
            all.Add(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
            all.Add(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));
            all.Add(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData));
            all.Add(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
            all.Add(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));

            return all
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Where(p => !FileSystemHelper.IsSameOrUnder(root, p))
                .ToList();
        }

        private static bool IsProtectedFolder(string fullPath, List<string> skipPrefixes)
        {
            string name = Path.GetFileName(fullPath.TrimEnd('\\'));
            if (ProtectedFolderNames.Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)))
                return true;
            return skipPrefixes.Any(p => FileSystemHelper.IsSameOrUnder(fullPath, p));
        }

        public (int Deleted, int Skipped, List<string> Errors) DeleteEmptyFolders(IEnumerable<EmptyFolderItem> items, IEnumerable<string>? excludedPaths)
        {
            var excluded = FileSystemHelper.NormalizeExclusions(excludedPaths);
            int deleted = 0, skipped = 0;
            var errors = new List<string>();

            foreach (var item in items.OrderByDescending(i => i.FullPath.Length))
            {
                try
                {
                    if (!Directory.Exists(item.FullPath)) { skipped++; continue; }
                    if (FileSystemHelper.IsExcluded(item.FullPath, excluded)) { skipped++; continue; }
                    if (Directory.EnumerateFileSystemEntries(item.FullPath).Any()) { skipped++; continue; }

                    var attrs = File.GetAttributes(item.FullPath);
                    if ((attrs & FileAttributes.ReparsePoint) != 0) { skipped++; continue; }
                    if ((attrs & FileAttributes.ReadOnly) != 0)
                        File.SetAttributes(item.FullPath, attrs & ~FileAttributes.ReadOnly);

                    Directory.Delete(item.FullPath, false);
                    deleted++;
                }
                catch (Exception ex)
                {
                    skipped++;
                    errors.Add($"{item.FullPath}: {ex.Message}");
                }
            }

            return (deleted, skipped, errors);
        }

        // ---------- Duze pliki ----------

        public async Task<List<LargeFileItem>> FindLargestFilesAsync(string root, int topCount, long minBytes, IEnumerable<string>? excludedPaths, IProgress<string>? progress, CancellationToken token)
        {
            return await Task.Run(() =>
            {
                var excluded = FileSystemHelper.NormalizeExclusions(excludedPaths);
                var heap = new PriorityQueue<(string Path, long Size, DateTime Modified), long>();
                int scanned = 0;

                foreach (var file in FileSystemHelper.EnumerateFilesSafe(root, token))
                {
                    scanned++;
                    if (scanned % 5000 == 0)
                        progress?.Report($"Przeskanowano {scanned:n0} plików...");

                    try
                    {
                        long len = file.Length;
                        if (len < minBytes) continue;
                        if (heap.Count >= topCount && heap.TryPeek(out _, out long smallest) && len <= smallest) continue;
                        if (excluded.Count > 0 && FileSystemHelper.IsExcluded(file.FullName, excluded)) continue;

                        heap.Enqueue((file.FullName, len, file.LastWriteTime), len);
                        if (heap.Count > topCount)
                            heap.Dequeue();
                    }
                    catch (OperationCanceledException) { throw; }
                    catch { }
                }

                var list = new List<LargeFileItem>();
                while (heap.Count > 0)
                {
                    var (path, size, modified) = heap.Dequeue();
                    list.Add(new LargeFileItem
                    {
                        FileName = Path.GetFileName(path),
                        FullPath = path,
                        Extension = Path.GetExtension(path).ToLowerInvariant(),
                        SizeBytes = size,
                        FormattedSize = FormatHelper.FormatBytes(size),
                        LastModified = modified,
                        LastModifiedText = modified.ToString("yyyy-MM-dd HH:mm")
                    });
                }

                list.Reverse();
                return list;
            }, token);
        }

        // ---------- Typy plikow ----------

        public async Task<List<FileTypeStatItem>> AnalyzeFileTypesAsync(string root, IEnumerable<string>? excludedPaths, IProgress<string>? progress, CancellationToken token)
        {
            return await Task.Run(() =>
            {
                var excluded = FileSystemHelper.NormalizeExclusions(excludedPaths);
                var sizes = new Dictionary<string, long>();
                var counts = new Dictionary<string, int>();
                var extSizes = new Dictionary<string, Dictionary<string, long>>();
                int scanned = 0;
                long grand = 0;

                foreach (var file in FileSystemHelper.EnumerateFilesSafe(root, token))
                {
                    scanned++;
                    if (scanned % 5000 == 0)
                        progress?.Report($"Przeskanowano {scanned:n0} plików...");

                    try
                    {
                        if (excluded.Count > 0 && FileSystemHelper.IsExcluded(file.FullName, excluded)) continue;

                        long len = file.Length;
                        string ext = file.Extension.ToLowerInvariant();
                        string category = ResolveCategory(file.Name, ext);

                        sizes[category] = sizes.GetValueOrDefault(category) + len;
                        counts[category] = counts.GetValueOrDefault(category) + 1;
                        grand += len;

                        if (!extSizes.TryGetValue(category, out var perExt))
                            extSizes[category] = perExt = new Dictionary<string, long>();
                        string key = string.IsNullOrEmpty(ext) ? "(brak)" : ext;
                        perExt[key] = perExt.GetValueOrDefault(key) + len;
                    }
                    catch (OperationCanceledException) { throw; }
                    catch { }
                }

                return sizes
                    .OrderByDescending(kv => kv.Value)
                    .Select(kv => new FileTypeStatItem
                    {
                        Category = kv.Key,
                        SizeBytes = kv.Value,
                        FormattedSize = FormatHelper.FormatBytes(kv.Value),
                        FileCount = counts[kv.Key],
                        Percentage = grand <= 0 ? 0 : kv.Value * 100.0 / grand,
                        TopExtensions = string.Join(", ", extSizes[kv.Key].OrderByDescending(e => e.Value).Take(4).Select(e => e.Key))
                    })
                    .ToList();
            }, token);
        }

        private static string ResolveCategory(string fileName, string ext)
        {
            if (ext == ".exe")
            {
                string lower = fileName.ToLowerInvariant();
                if (InstallerNameHints.Any(h => lower.Contains(h)))
                    return "Instalatory";
            }

            return ExtensionToCategory.TryGetValue(ext, out var cat) ? cat : "Inne";
        }

        // ---------- Foldery uzytkownika ----------

        public List<(string Name, string Path)> GetUserFolders()
        {
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var all = new List<(string, string)>
            {
                ("Pulpit", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)),
                ("Dokumenty", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)),
                ("Pobrane", FileSystemHelper.GetDownloadsFolder()),
                ("Obrazy", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)),
                ("Wideo", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos)),
                ("Muzyka", Environment.GetFolderPath(Environment.SpecialFolder.MyMusic)),
                ("AppData\\Local", Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)),
                ("AppData\\Roaming", Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)),
                ("AppData\\LocalLow", Path.Combine(profile, "AppData", "LocalLow"))
            };

            return all
                .Where(f => !string.IsNullOrWhiteSpace(f.Item2) && Directory.Exists(f.Item2))
                .GroupBy(f => f.Item2, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .ToList();
        }

        public async Task<List<UserFolderStatItem>> AnalyzeUserFoldersAsync(IProgress<string>? progress, CancellationToken token)
        {
            return await Task.Run(() =>
            {
                var folders = GetUserFolders();
                var results = new List<UserFolderStatItem>();
                int idx = 0;

                foreach (var (name, path) in folders)
                {
                    token.ThrowIfCancellationRequested();
                    idx++;
                    progress?.Report($"Liczenie rozmiaru ({idx}/{folders.Count}): {name}...");
                    var (bytes, files) = FileSystemHelper.MeasureFolder(path, token);
                    results.Add(new UserFolderStatItem
                    {
                        Name = name,
                        FullPath = path,
                        SizeBytes = bytes,
                        FormattedSize = FormatHelper.FormatBytes(bytes),
                        FileCount = files
                    });
                }

                long max = results.Count == 0 ? 0 : results.Max(r => r.SizeBytes);
                foreach (var r in results)
                    r.Percentage = max <= 0 ? 0 : r.SizeBytes * 100.0 / max;

                return results.OrderByDescending(r => r.SizeBytes).ToList();
            }, token);
        }

        public async Task<List<TopFolderStatItem>> GetTopSubfoldersAsync(string path, int top, IProgress<string>? progress, CancellationToken token)
        {
            return await Task.Run(() =>
            {
                var measured = new List<(string Name, string Path, long Bytes, int Files)>();
                var subs = FileSystemHelper.EnumerateDirectoriesFlat(path).ToList();
                int idx = 0;

                foreach (var sub in subs)
                {
                    token.ThrowIfCancellationRequested();
                    idx++;
                    progress?.Report($"Liczenie podfolderów ({idx}/{subs.Count}): {sub.Name}...");
                    var (bytes, files) = FileSystemHelper.MeasureFolder(sub.FullName, token);
                    measured.Add((sub.Name, sub.FullName, bytes, files));
                }

                long looseBytes = 0;
                int looseCount = 0;
                foreach (var f in FileSystemHelper.EnumerateFilesFlat(path))
                {
                    try { looseBytes += f.Length; looseCount++; } catch { }
                }
                if (looseCount > 0)
                    measured.Add(("(pliki bezpośrednio w tym folderze)", path, looseBytes, looseCount));

                long max = measured.Count == 0 ? 0 : measured.Max(m => m.Bytes);

                return measured
                    .OrderByDescending(m => m.Bytes)
                    .Take(Math.Max(1, top))
                    .Select(m => new TopFolderStatItem
                    {
                        Name = m.Name,
                        FullPath = m.Path,
                        FormattedSize = FormatHelper.FormatBytes(m.Bytes),
                        FileCount = m.Files,
                        Percentage = max <= 0 ? 0 : m.Bytes * 100.0 / max
                    })
                    .ToList();
            }, token);
        }
    }
}
