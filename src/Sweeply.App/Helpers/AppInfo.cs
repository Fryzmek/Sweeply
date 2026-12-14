using System;
using System.IO;
using Microsoft.Win32;

namespace Sweeply.App.Helpers
{
    /// <summary>Podstawowe dane produktu oraz jednorazowa migracja danych po zmianie nazwy z OmniClean na Sweeply.</summary>
    public static class AppInfo
    {
        public const string ProductName = "Sweeply";
        private const string LegacyName = "OmniClean";

        /// <summary>Domyslny adres strony produktu i serwera licencji (zmien przed publikacja albo nadpisz plikiem / zmienna srodowiskowa).</summary>
        public const string DefaultWebsiteUrl = "https://sweeply.app";

        /// <summary>Adres strony z zakupem Plus. Nadpisanie: plik website.url obok programu lub zmienna SWEEPLY_WEBSITE.</summary>
        public static string PurchaseUrl => WebsiteUrl.TrimEnd('/') + "/#cennik";

        public static string WebsiteUrl => ReadOverride("SWEEPLY_WEBSITE", "website.url") ?? DefaultWebsiteUrl;

        /// <summary>Adres API licencji. Nadpisanie: plik server.url obok programu lub zmienna SWEEPLY_SERVER (domyslnie ta sama domena co strona).</summary>
        public static string ServerUrl => (ReadOverride("SWEEPLY_SERVER", "server.url") ?? WebsiteUrl).TrimEnd('/');

        /// <summary>Adres API GitHub z najnowszym wydaniem, np. https://api.github.com/repos/WLASCICIEL/REPO/releases/latest (puste = wylaczone).
        /// Nadpisanie: plik update.url obok programu lub zmienna SWEEPLY_UPDATE.</summary>
        public const string DefaultGithubReleasesApi = "";
        public static string GithubReleasesApi => ReadOverride("SWEEPLY_UPDATE", "update.url") ?? DefaultGithubReleasesApi;

        private static string? ReadOverride(string envName, string fileName)
        {
            try
            {
                string? env = Environment.GetEnvironmentVariable(envName);
                if (!string.IsNullOrWhiteSpace(env)) return env.Trim();

                foreach (string dir in new[]
                {
                    AppContext.BaseDirectory,
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), ProductName)
                })
                {
                    string path = Path.Combine(dir, fileName);
                    if (File.Exists(path))
                    {
                        string text = File.ReadAllText(path).Trim();
                        if (text.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return text;
                    }
                }
            }
            catch { }
            return null;
        }

        public static void MigrateLegacyData()
        {
            try
            {
                MoveOrMerge(
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), LegacyName),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), ProductName));

                MoveOrMerge(
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), LegacyName),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ProductName));

                MoveOrMerge(
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), LegacyName + "_RegistryBackups"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), ProductName + "_RegistryBackups"));
            }
            catch { }

            try
            {
                using var oldKey = Registry.CurrentUser.OpenSubKey(@"Software\" + LegacyName, false);
                if (oldKey != null)
                {
                    using var newKey = Registry.CurrentUser.CreateSubKey(@"Software\" + ProductName);
                    foreach (var name in oldKey.GetValueNames())
                    {
                        if (newKey!.GetValue(name) == null)
                            newKey.SetValue(name, oldKey.GetValue(name)!, oldKey.GetValueKind(name));
                    }
                }
            }
            catch { }

            try
            {
                using var run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
                if (run?.GetValue("OmniCleanSuiteApp") != null)
                {
                    run.DeleteValue("OmniCleanSuiteApp", false);
                    string? exe = Environment.ProcessPath;
                    if (!string.IsNullOrWhiteSpace(exe))
                        run.SetValue("SweeplyApp", $"\"{exe}\"");
                }
            }
            catch { }
        }

        private static void MoveOrMerge(string oldDir, string newDir)
        {
            if (!Directory.Exists(oldDir)) return;

            if (!Directory.Exists(newDir))
            {
                Directory.Move(oldDir, newDir);
                return;
            }

            foreach (var file in Directory.EnumerateFiles(oldDir, "*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(oldDir, file);
                string target = Path.Combine(newDir, rel);
                if (File.Exists(target)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target);
            }
        }
    }
}
