using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Sweeply.App.Helpers;
using Sweeply.App.Models;

namespace Sweeply.App.Services
{
    public class DuplicateFinderService
    {
        public async Task<List<DuplicateFileItem>> FindDuplicatesAsync(string folderPath, long minSizeBytes, IProgress<string>? progress, CancellationToken token, IEnumerable<string>? excludedPaths = null)
        {
            return await Task.Run(() =>
            {
                progress?.Report("Zbieranie listy plików...");
                var excluded = (excludedPaths ?? Array.Empty<string>()).Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()).ToList();
                var allFiles = new List<FileInfo>();
                var stack = new Stack<DirectoryInfo>();
                stack.Push(new DirectoryInfo(folderPath));

                while (stack.Count > 0)
                {
                    token.ThrowIfCancellationRequested();
                    var dir = stack.Pop();
                    try
                    {
                        foreach (var f in dir.GetFiles())
                        {
                            try
                            {
                                if (f.Length >= minSizeBytes)
                                    allFiles.Add(f);
                            }
                            catch { }
                        }

                        foreach (var sub in dir.GetDirectories())
                        {
                            if ((sub.Attributes & FileAttributes.ReparsePoint) == 0 && !excluded.Any(ex => sub.FullName.StartsWith(ex, StringComparison.OrdinalIgnoreCase)))
                                stack.Push(sub);
                        }
                    }
                    catch { }
                }

                var sizeGroups = allFiles.GroupBy(f => f.Length).Where(g => g.Count() > 1).ToList();
                progress?.Report($"Sprawdzanie sum kontrolnych dla {sizeGroups.Count} grup rozmiarów...");

                var hashResults = new ConcurrentBag<(string Hash, FileInfo File)>();

                Parallel.ForEach(sizeGroups, new ParallelOptions { CancellationToken = token, MaxDegreeOfParallelism = Environment.ProcessorCount }, group =>
                {
                    foreach (var file in group)
                    {
                        token.ThrowIfCancellationRequested();
                        string? hash = ComputeFileHash(file.FullName);
                        if (!string.IsNullOrEmpty(hash))
                        {
                            hashResults.Add((hash, file));
                        }
                    }
                });

                var duplicates = new List<DuplicateFileItem>();
                var duplicateGroups = hashResults.GroupBy(x => x.Hash).Where(g => g.Count() > 1);

                // grupy od tych, które marnują najwięcej miejsca (rozmiar × liczba zbędnych kopii)
                var ordered = duplicateGroups
                    .Select(g => new { Group = g, Wasted = g.First().File.Length * (g.Count() - 1L) })
                    .OrderByDescending(x => x.Wasted)
                    .ToList();

                int groupNo = 0;
                foreach (var item in ordered)
                {
                    groupNo++;
                    var grp = item.Group;
                    int count = grp.Count();
                    string label = $"#{groupNo}  ·  {count}× po {FormatHelper.FormatBytes(grp.First().File.Length)}  ·  do odzyskania {FormatHelper.FormatBytes(item.Wasted)}";
                    bool first = true;
                    foreach (var entry in grp.OrderBy(e => e.File.CreationTimeUtc))
                    {
                        duplicates.Add(new DuplicateFileItem
                        {
                            GroupHash = label,
                            FileName = entry.File.Name,
                            FullPath = entry.File.FullName,
                            SizeBytes = entry.File.Length,
                            FormattedSize = FormatHelper.FormatBytes(entry.File.Length),
                            LastModified = entry.File.LastWriteTime,
                            IsSelected = !first
                        });
                        first = false;
                    }
                }

                return duplicates;
            }, token);
        }

        private string? ComputeFileHash(string filePath)
        {
            try
            {
                using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536);
                using var sha = SHA256.Create();
                byte[] hashBytes = sha.ComputeHash(stream);
                return Convert.ToHexString(hashBytes);
            }
            catch
            {
                return null;
            }
        }
    }
}
