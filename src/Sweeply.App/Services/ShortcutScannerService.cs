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
    /// <summary>
    /// Wyszukuje skroty (.lnk) prowadzace do nieistniejacych plikow lub uszkodzone. Skroty do obiektow powloki
    /// (aplikacje ze Sklepu, Panel sterowania) oraz do niedostepnych dyskow sieciowych/wymiennych sa pomijane.
    /// Usuniete skroty trafiaja do Kosza.
    /// </summary>
    public class ShortcutScannerService
    {
        public List<string> GetShortcutRoots()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string commonAppData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            var roots = new List<string>
            {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
                Path.Combine(appData, @"Microsoft\Windows\Start Menu\Programs"),
                Path.Combine(commonAppData, @"Microsoft\Windows\Start Menu\Programs")
            };

            return roots
                .Where(r => !string.IsNullOrWhiteSpace(r) && Directory.Exists(r))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public Task<List<BrokenShortcutItem>> ScanAsync(IEnumerable<string>? excludedPaths, IProgress<string>? progress, CancellationToken token)
        {
            var tcs = new TaskCompletionSource<List<BrokenShortcutItem>>();
            var thread = new Thread(() =>
            {
                try
                {
                    tcs.SetResult(ScanCore(excludedPaths, progress, token));
                }
                catch (OperationCanceledException)
                {
                    tcs.SetCanceled();
                }
                catch (Exception ex)
                {
                    tcs.SetException(ex);
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();
            return tcs.Task;
        }

        private List<BrokenShortcutItem> ScanCore(IEnumerable<string>? excludedPaths, IProgress<string>? progress, CancellationToken token)
        {
            var excluded = FileSystemHelper.NormalizeExclusions(excludedPaths);
            var results = new List<BrokenShortcutItem>();

            Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
            object? shell = shellType == null ? null : Activator.CreateInstance(shellType);
            int checkedCount = 0;

            try
            {
                foreach (var root in GetShortcutRoots())
                {
                    foreach (var file in FileSystemHelper.EnumerateFilesSafe(root, token))
                    {
                        token.ThrowIfCancellationRequested();
                        if (!file.Extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase)) continue;
                        if (FileSystemHelper.IsExcluded(file.FullName, excluded)) continue;

                        checkedCount++;
                        if (checkedCount % 25 == 0)
                            progress?.Report($"Sprawdzono {checkedCount} skrótów, uszkodzonych: {results.Count}...");

                        var verdict = Inspect(file, shell);
                        if (verdict != null)
                            results.Add(verdict);
                    }
                }
            }
            finally
            {
                if (shell != null)
                {
                    try { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell); } catch { }
                }
            }

            return results.OrderBy(r => r.Reason).ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static BrokenShortcutItem? Inspect(FileInfo file, object? shell)
        {
            string name = Path.GetFileNameWithoutExtension(file.Name);
            long length;
            try { length = file.Length; } catch { return null; }

            if (length == 0)
                return Make(name, file.FullName, string.Empty, "Pusty plik skrótu (0 B)");

            ShortcutHeader header = ReadHeader(file.FullName);
            if (header == ShortcutHeader.Unreadable)
                return null;
            if (header == ShortcutHeader.Corrupt)
                return Make(name, file.FullName, string.Empty, "Uszkodzony plik skrótu");

            string target = string.Empty;
            try
            {
                if (shell != null)
                {
                    dynamic link = ((dynamic)shell).CreateShortcut(file.FullName);
                    target = (string?)link.TargetPath ?? string.Empty;
                    System.Runtime.InteropServices.Marshal.FinalReleaseComObject(link);
                }
            }
            catch
            {
                return null;
            }

            target = Environment.ExpandEnvironmentVariables(target ?? string.Empty).Trim();

            if (string.IsNullOrWhiteSpace(target))
            {
                // Brak sciezki: jesli skrot ma liste ID powloki lub LinkInfo, wskazuje obiekt specjalny - nie ruszamy.
                if (header == ShortcutHeader.HasTargetData)
                    return null;
                return Make(name, file.FullName, string.Empty, "Skrót nie wskazuje żadnego celu");
            }

            try
            {
                string? root = Path.GetPathRoot(target);
                if (!string.IsNullOrEmpty(root) && !Directory.Exists(root))
                    return null; // dysk niedostepny (wymienny/sieciowy) - nie wiemy, czy cel istnieje

                if (File.Exists(target) || Directory.Exists(target))
                    return null;

                return Make(name, file.FullName, target, "Cel skrótu nie istnieje (program/gra usunięta?)");
            }
            catch
            {
                return null;
            }
        }

        private enum ShortcutHeader { Unreadable, Corrupt, HasTargetData, NoTargetData }

        private static ShortcutHeader ReadHeader(string path)
        {
            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                if (fs.Length < 76) return ShortcutHeader.Corrupt;

                var buf = new byte[76];
                int read = fs.Read(buf, 0, buf.Length);
                if (read < 76) return ShortcutHeader.Corrupt;

                uint headerSize = BitConverter.ToUInt32(buf, 0);
                if (headerSize != 0x4C) return ShortcutHeader.Corrupt;

                uint flags = BitConverter.ToUInt32(buf, 0x14);
                bool hasIdList = (flags & 0x1) != 0;
                bool hasLinkInfo = (flags & 0x2) != 0;
                return hasIdList || hasLinkInfo ? ShortcutHeader.HasTargetData : ShortcutHeader.NoTargetData;
            }
            catch
            {
                return ShortcutHeader.Unreadable;
            }
        }

        private static BrokenShortcutItem Make(string name, string shortcutPath, string target, string reason)
        {
            return new BrokenShortcutItem
            {
                Name = name,
                ShortcutPath = shortcutPath,
                TargetPath = target,
                Reason = reason,
                IsSelected = true
            };
        }

        public (int Deleted, int Failed, List<string> Errors) DeleteShortcuts(IEnumerable<BrokenShortcutItem> items)
        {
            int deleted = 0, failed = 0;
            var errors = new List<string>();

            foreach (var item in items)
            {
                try
                {
                    if (!File.Exists(item.ShortcutPath)) continue;
                    if (!item.ShortcutPath.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) { failed++; continue; }
                    FileSystemHelper.SendToRecycleBin(item.ShortcutPath);
                    deleted++;
                }
                catch (Exception ex)
                {
                    failed++;
                    errors.Add($"{item.Name}: {ex.Message}");
                }
            }

            return (deleted, failed, errors);
        }
    }
}
