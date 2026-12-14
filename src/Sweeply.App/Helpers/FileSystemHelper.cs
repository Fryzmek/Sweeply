using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Sweeply.App.Helpers
{
    public static class FileSystemHelper
    {
        private static readonly EnumerationOptions RecursiveOptions = new()
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
            ReturnSpecialDirectories = false
        };

        private static readonly EnumerationOptions FlatOptions = new()
        {
            RecurseSubdirectories = false,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
            ReturnSpecialDirectories = false
        };

        public static IEnumerable<FileInfo> EnumerateFilesSafe(string root, CancellationToken token)
        {
            var dir = new DirectoryInfo(root);
            if (!dir.Exists) yield break;

            foreach (var file in dir.EnumerateFiles("*", RecursiveOptions))
            {
                token.ThrowIfCancellationRequested();
                yield return file;
            }
        }

        public static IEnumerable<FileInfo> EnumerateFilesFlat(string root)
        {
            var dir = new DirectoryInfo(root);
            if (!dir.Exists) return Enumerable.Empty<FileInfo>();
            return dir.EnumerateFiles("*", FlatOptions);
        }

        public static IEnumerable<DirectoryInfo> EnumerateDirectoriesFlat(string root)
        {
            var dir = new DirectoryInfo(root);
            if (!dir.Exists) return Enumerable.Empty<DirectoryInfo>();
            return dir.EnumerateDirectories("*", FlatOptions);
        }

        public static (long Bytes, int Files) MeasureFolder(string path, CancellationToken token)
        {
            long total = 0;
            int count = 0;
            try
            {
                foreach (var file in EnumerateFilesSafe(path, token))
                {
                    try
                    {
                        total += file.Length;
                        count++;
                    }
                    catch (OperationCanceledException) { throw; }
                    catch { }
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { }
            return (total, count);
        }

        public static bool IsExcluded(string path, IReadOnlyCollection<string> excluded)
        {
            foreach (var ex in excluded)
            {
                if (IsSameOrUnder(path, ex))
                    return true;
            }
            return false;
        }

        public static bool IsSameOrUnder(string path, string parent)
        {
            if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(parent)) return false;
            string p = path.TrimEnd('\\', '/');
            string r = parent.TrimEnd('\\', '/');
            if (p.Length < r.Length) return false;
            if (!p.StartsWith(r, StringComparison.OrdinalIgnoreCase)) return false;
            return p.Length == r.Length || p[r.Length] == '\\' || p[r.Length] == '/';
        }

        public static List<string> NormalizeExclusions(IEnumerable<string>? excluded)
        {
            return (excluded ?? Array.Empty<string>())
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(p => p.Trim())
                .ToList();
        }

        public static string GetDownloadsFolder()
        {
            try
            {
                var id = new Guid("374DE290-123F-4565-9164-39C6925A9B5E");
                if (SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out string path) == 0 && !string.IsNullOrWhiteSpace(path))
                    return path;
            }
            catch { }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHGetKnownFolderPath(ref Guid rfid, uint dwFlags, IntPtr hToken, [MarshalAs(UnmanagedType.LPWStr)] out string pszPath);

        public static void SendToRecycleBin(string path)
        {
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(
                path,
                Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
        }
    }
}
