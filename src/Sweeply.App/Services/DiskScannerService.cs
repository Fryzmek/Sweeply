using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Enumeration;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Sweeply.App.Helpers;
using Sweeply.App.Models;

namespace Sweeply.App.Services
{
    public class DiskScannerService
    {
        public List<DiskDriveInfoItem> GetReadyDrives()
        {
            var list = new List<DiskDriveInfoItem>();
            foreach (var d in DriveInfo.GetDrives().Where(x => x.IsReady))
            {
                long total = d.TotalSize;
                long free = d.AvailableFreeSpace;
                long used = Math.Max(0, total - free);
                double pct = total > 0 ? Math.Round((double)used / total * 100.0, 1) : 0;
                string label = string.IsNullOrWhiteSpace(d.VolumeLabel) ? "Dysk lokalny" : d.VolumeLabel;

                list.Add(new DiskDriveInfoItem
                {
                    DriveName = d.Name,
                    VolumeLabel = label,
                    DriveFormat = d.DriveFormat,
                    TotalFormatted = FormatHelper.FormatBytes(total),
                    FreeFormatted = FormatHelper.FormatBytes(free),
                    UsedFormatted = FormatHelper.FormatBytes(used),
                    UsedPercent = pct,
                    DisplayText = $"{d.Name} ({label}) · {d.DriveFormat} · Wolne: {FormatHelper.FormatBytes(free)} / {FormatHelper.FormatBytes(total)} ({pct}% zajęte)"
                });
            }
            return list;
        }

        private static readonly EnumerationOptions FastOpts = new()
        {
            RecurseSubdirectories = false,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
            ReturnSpecialDirectories = false,
            BufferSize = 64 * 1024
        };

        /// <summary>Szybki jednoprzebiegowy skan: rozmiary wszystkich folderow trafiaja do indeksu (rownolegle na plytkich poziomach).</summary>
        public Task<DiskIndex> BuildIndexAsync(string root, IProgress<string>? progress, CancellationToken token)
        {
            return Task.Run(() =>
            {
                var idx = new DiskIndex(root);
                ScanDir(NormalizePath(root), 0, idx, progress, token);
                return idx;
            }, token);
        }

        public static string NormalizePath(string p)
        {
            string full = Path.GetFullPath(p);
            string rootOf = Path.GetPathRoot(full) ?? string.Empty;
            return full.Length > rootOf.Length ? full.TrimEnd(Path.DirectorySeparatorChar) : full;
        }

        private DirStat ScanDir(string path, int depth, DiskIndex idx, IProgress<string>? progress, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var stat = new DirStat();
            var subs = new List<string>();

            try
            {
                var entries = new FileSystemEnumerable<(bool Dir, string Path, long Len)>(
                    path,
                    (ref FileSystemEntry en) => (en.IsDirectory, en.IsDirectory ? en.ToFullPath() : string.Empty, en.IsDirectory ? 0L : en.Length),
                    FastOpts);

                foreach (var e in entries)
                {
                    if (e.Dir) subs.Add(e.Path);
                    else { stat.Size += e.Len; stat.Files++; }
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { }

            stat.Folders = subs.Count;

            if (depth <= 1 && subs.Count > 1)
            {
                var opts = new ParallelOptions { CancellationToken = token, MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount) };
                Parallel.ForEach(subs, opts, sub =>
                {
                    if (depth == 0) progress?.Report($"Analiza: {Path.GetFileName(sub)}");
                    var s = ScanDir(sub, depth + 1, idx, progress, token);
                    lock (stat)
                    {
                        stat.Size += s.Size;
                        stat.Files += s.Files;
                        stat.Folders += s.Folders;
                    }
                });
            }
            else
            {
                foreach (var sub in subs)
                {
                    var s = ScanDir(sub, depth + 1, idx, progress, token);
                    stat.Size += s.Size;
                    stat.Files += s.Files;
                    stat.Folders += s.Folders;
                }
            }

            idx.Stats[path] = stat;
            return stat;
        }

        /// <summary>Zawartosc folderu (podfoldery z indeksu + pliki), posortowana po rozmiarze.</summary>
        public List<DiskEntryItem> ListFolder(DiskIndex idx, string path)
        {
            var list = new List<DiskEntryItem>();
            long parentSize = idx.Stats.TryGetValue(path, out var ps) ? ps.Size : 0;

            try
            {
                var entries = new FileSystemEnumerable<(bool Dir, string Path, string Name, long Len, DateTime Mod)>(
                    path,
                    (ref FileSystemEntry en) => (en.IsDirectory, en.ToFullPath(), en.FileName.ToString(), en.IsDirectory ? 0L : en.Length, en.LastWriteTimeUtc.LocalDateTime),
                    FastOpts);

                foreach (var e in entries)
                {
                    var item = new DiskEntryItem
                    {
                        Name = e.Name,
                        FullPath = e.Path,
                        IsFolder = e.Dir,
                        ModifiedText = e.Mod.Year > 1700 ? e.Mod.ToString("yyyy-MM-dd HH:mm") : "-"
                    };

                    if (e.Dir)
                    {
                        if (idx.Stats.TryGetValue(e.Path, out var st))
                        {
                            item.SizeBytes = st.Size;
                            item.FileCount = st.Files;
                        }
                        item.TypeLabel = "Folder";
                    }
                    else
                    {
                        item.SizeBytes = e.Len;
                        item.FileCount = 1;
                        string ext = Path.GetExtension(e.Name).TrimStart('.').ToUpperInvariant();
                        item.TypeLabel = string.IsNullOrEmpty(ext) ? "Plik" : ext;
                    }

                    item.FormattedSize = FormatHelper.FormatBytes(item.SizeBytes);
                    item.Percentage = parentSize > 0 ? Math.Round((double)item.SizeBytes / parentSize * 100.0, 1) : 0;
                    list.Add(item);
                }
            }
            catch { }

            return list.OrderByDescending(i => i.SizeBytes).ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).Take(6000).ToList();
        }

        public List<TopFolderStatItem> GetTopFolders(DiskIndex idx, int count = 10)
        {
            long baseSize = Math.Max(1, idx.TotalSize);
            int rootDepth = idx.Root.Count(c => c == Path.DirectorySeparatorChar);
            return idx.Stats
                .Where(kv => !string.Equals(kv.Key, idx.Root, StringComparison.OrdinalIgnoreCase)
                             && kv.Key.Count(c => c == Path.DirectorySeparatorChar) - rootDepth <= 3)
                .OrderByDescending(kv => kv.Value.Size)
                .Take(count)
                .Select(kv => new TopFolderStatItem
                {
                    Name = Path.GetFileName(kv.Key),
                    FullPath = kv.Key,
                    FormattedSize = FormatHelper.FormatBytes(kv.Value.Size),
                    Percentage = Math.Round((double)kv.Value.Size / baseSize * 100.0, 1),
                    FileCount = kv.Value.Files
                })
                .ToList();
        }

        /// <summary>Po usunieciu zmniejsza rozmiary wszystkich folderow nadrzednych w indeksie.</summary>
        public void ApplyRemoval(DiskIndex idx, string removedPath, long size, int files)
        {
            string? cur = Path.GetDirectoryName(removedPath);
            while (!string.IsNullOrEmpty(cur))
            {
                if (idx.Stats.TryGetValue(cur, out var st))
                {
                    st.Size = Math.Max(0, st.Size - size);
                    st.Files = Math.Max(0, st.Files - files);
                }
                if (string.Equals(cur, idx.Root, StringComparison.OrdinalIgnoreCase)) break;
                cur = Path.GetDirectoryName(cur);
            }
            idx.Stats.TryRemove(removedPath, out _);
        }

        public static bool IsProtectedPath(string path)
        {
            try
            {
                string full = NormalizePath(path);
                if (string.Equals(full, Path.GetPathRoot(full), StringComparison.OrdinalIgnoreCase)) return true;

                string win = NormalizePath(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
                if (full.StartsWith(win + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || string.Equals(full, win, StringComparison.OrdinalIgnoreCase)) return true;

                foreach (var sf in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.CommonApplicationData })
                {
                    string p = Environment.GetFolderPath(sf);
                    if (!string.IsNullOrEmpty(p) && string.Equals(full, NormalizePath(p), StringComparison.OrdinalIgnoreCase)) return true;
                }

                string name = Path.GetFileName(full);
                if (string.Equals(name, "System Volume Information", StringComparison.OrdinalIgnoreCase) || string.Equals(name, "$Recycle.Bin", StringComparison.OrdinalIgnoreCase)) return true;
            }
            catch { return true; }
            return false;
        }

        public async Task<DiskNodeItem> ScanDirectoryAsync(string rootPath, IProgress<string>? statusProgress, CancellationToken token)
        {
            return await Task.Run(() =>
            {
                var rootInfo = new DirectoryInfo(rootPath);
                var rootNode = BuildNode(rootInfo, 0, 3, statusProgress, token);
                CalculatePercentages(rootNode, rootNode.SizeBytes);
                return rootNode;
            }, token);
        }

        private DiskNodeItem BuildNode(DirectoryInfo dirInfo, int currentDepth, int maxTreeDepth, IProgress<string>? statusProgress, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();

            DateTime mod = DateTime.MinValue;
            try { mod = dirInfo.LastWriteTime; } catch { }

            var node = new DiskNodeItem
            {
                Name = string.IsNullOrEmpty(dirInfo.Name) ? dirInfo.FullName : dirInfo.Name,
                FullPath = dirInfo.FullName,
                IsFolder = true,
                IsExpanded = currentDepth == 0,
                FileTypeLabel = "Folder",
                LastModifiedText = mod > DateTime.MinValue ? mod.ToString("yyyy-MM-dd HH:mm") : "-"
            };

            long totalSize = 0;
            int totalFiles = 0;
            int totalFolders = 0;
            var childNodes = new List<DiskNodeItem>();

            try
            {
                var files = dirInfo.GetFiles();
                foreach (var file in files)
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        long len = file.Length;
                        totalSize += len;
                        totalFiles++;

                        if (currentDepth < maxTreeDepth && len > 2 * 1024 * 1024)
                        {
                            string ext = string.IsNullOrWhiteSpace(file.Extension) ? "PLIK" : file.Extension.TrimStart('.').ToUpperInvariant();
                            childNodes.Add(new DiskNodeItem
                            {
                                Name = file.Name,
                                FullPath = file.FullName,
                                SizeBytes = len,
                                FormattedSize = FormatHelper.FormatBytes(len),
                                IsFolder = false,
                                FileCount = 1,
                                FolderCount = 0,
                                FileTypeLabel = $"Plik ({ext})",
                                LastModifiedText = file.LastWriteTime.ToString("yyyy-MM-dd HH:mm")
                            });
                        }
                    }
                    catch { }
                }

                var subDirs = dirInfo.GetDirectories();
                totalFolders += subDirs.Length;

                if (currentDepth == 0)
                {
                    statusProgress?.Report($"Skanowanie folderów głównych w {dirInfo.FullName}...");
                    var bag = new ConcurrentBag<DiskNodeItem>();
                    Parallel.ForEach(subDirs, new ParallelOptions { CancellationToken = token, MaxDegreeOfParallelism = Environment.ProcessorCount }, sub =>
                    {
                        if ((sub.Attributes & FileAttributes.ReparsePoint) != 0)
                            return;

                        statusProgress?.Report($"Analiza: {sub.Name}");
                        var subNode = BuildNode(sub, currentDepth + 1, maxTreeDepth, null, token);
                        bag.Add(subNode);
                    });

                    foreach (var item in bag)
                    {
                        totalSize += item.SizeBytes;
                        totalFiles += item.FileCount;
                        totalFolders += item.FolderCount;
                        childNodes.Add(item);
                    }
                }
                else
                {
                    foreach (var sub in subDirs)
                    {
                        token.ThrowIfCancellationRequested();
                        if ((sub.Attributes & FileAttributes.ReparsePoint) != 0)
                            continue;

                        if (currentDepth < maxTreeDepth)
                        {
                            var subNode = BuildNode(sub, currentDepth + 1, maxTreeDepth, null, token);
                            totalSize += subNode.SizeBytes;
                            totalFiles += subNode.FileCount;
                            totalFolders += subNode.FolderCount;
                            childNodes.Add(subNode);
                        }
                        else
                        {
                            var (deepSize, deepFiles, deepFolders) = FastSumDirectory(sub, token);
                            totalSize += deepSize;
                            totalFiles += deepFiles;
                            totalFolders += deepFolders;
                        }
                    }
                }
            }
            catch { }

            node.SizeBytes = totalSize;
            node.FileCount = totalFiles;
            node.FolderCount = totalFolders;
            node.FormattedSize = FormatHelper.FormatBytes(totalSize);

            foreach (var child in childNodes.OrderByDescending(c => c.SizeBytes).Take(140))
            {
                node.Children.Add(child);
            }

            return node;
        }

        private (long Size, int Files, int Folders) FastSumDirectory(DirectoryInfo dir, CancellationToken token)
        {
            long size = 0;
            int files = 0;
            int folders = 0;
            var stack = new Stack<DirectoryInfo>();
            stack.Push(dir);

            while (stack.Count > 0)
            {
                token.ThrowIfCancellationRequested();
                var current = stack.Pop();
                try
                {
                    foreach (var f in current.GetFiles())
                    {
                        try
                        {
                            size += f.Length;
                            files++;
                        }
                        catch { }
                    }

                    foreach (var d in current.GetDirectories())
                    {
                        if ((d.Attributes & FileAttributes.ReparsePoint) == 0)
                        {
                            folders++;
                            stack.Push(d);
                        }
                    }
                }
                catch { }
            }

            return (size, files, folders);
        }


        public List<TopFolderStatItem> GetTopFolders(DiskNodeItem? rootNode, int count = 10)
        {
            if (rootNode == null) return new List<TopFolderStatItem>();
            long baseSize = Math.Max(1, rootNode.SizeBytes);

            var folders = new List<DiskNodeItem>();
            void Collect(DiskNodeItem n)
            {
                foreach (var ch in n.Children)
                {
                    if (ch.IsFolder)
                    {
                        folders.Add(ch);
                        Collect(ch);
                    }
                }
            }
            Collect(rootNode);

            return folders
                .OrderByDescending(f => f.SizeBytes)
                .Take(count)
                .Select(f => new TopFolderStatItem
                {
                    Name = f.Name,
                    FullPath = f.FullPath,
                    FormattedSize = f.FormattedSize,
                    Percentage = Math.Round((double)f.SizeBytes / baseSize * 100.0, 1),
                    FileCount = f.FileCount
                })
                .ToList();
        }

        private void CalculatePercentages(DiskNodeItem node, long rootTotal)
        {
            if (rootTotal <= 0) return;
            node.Percentage = Math.Round((double)node.SizeBytes / rootTotal * 100.0, 1);
            foreach (var child in node.Children)
            {
                CalculatePercentages(child, rootTotal);
            }
        }
    }
}
