using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Sweeply.App.Helpers;
using Sweeply.App.Models;

namespace Sweeply.App.Services
{
    /// <summary>Wyszukuje gry i aplikacje spoza standardowej listy „Dodaj/Usuń programy”: Steam, Epic Games i aplikacje Sklepu Microsoft.</summary>
    public static class GameLibraryService
    {
        public static List<InstalledProgramItem> FindGames()
        {
            var list = new List<InstalledProgramItem>();
            try { list.AddRange(FindEpic()); } catch { }
            try { list.AddRange(FindSteam()); } catch { }
            return list;
        }

        // ---------- Epic Games ----------

        private static IEnumerable<InstalledProgramItem> FindEpic()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic", "EpicGamesLauncher", "Data", "Manifests");
            if (!Directory.Exists(dir)) yield break;

            foreach (string file in Directory.EnumerateFiles(dir, "*.item"))
            {
                InstalledProgramItem? item = null;
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(file));
                    var r = doc.RootElement;
                    string name = r.TryGetProperty("DisplayName", out var dn) ? dn.GetString() ?? "" : "";
                    string loc = r.TryGetProperty("InstallLocation", out var il) ? il.GetString() ?? "" : "";
                    long size = r.TryGetProperty("InstallSize", out var sz) && sz.TryGetInt64(out var s64) ? s64 : 0;
                    string ver = r.TryGetProperty("AppVersionString", out var av) ? av.GetString() ?? "-" : "-";
                    string app = r.TryGetProperty("AppName", out var an) ? an.GetString() ?? "" : "";
                    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(loc)) continue;

                    item = new InstalledProgramItem
                    {
                        DisplayName = name.Trim(),
                        Publisher = "Epic Games",
                        DisplayVersion = ver,
                        InstallLocation = loc,
                        EstimatedSize = size > 0 ? FormatHelper.FormatBytes(size) : "-",
                        SizeBytes = size,
                        InstalledOn = Directory.Exists(loc) ? Directory.GetCreationTime(loc) : null,
                        Source = "Epic Games",
                        ExternalId = app,
                        ManifestPath = file,
                        UninstallString = string.Empty // Epic nie ma osobnego dezinstalatora - usuwamy folder i wpis z launchera
                    };
                }
                catch { }
                if (item != null) yield return item;
            }
        }

        // ---------- Steam ----------

        private static IEnumerable<InstalledProgramItem> FindSteam()
        {
            string? steam = null;
            try { steam = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")?.GetValue("SteamPath")?.ToString()?.Replace('/', '\\'); } catch { }
            if (string.IsNullOrWhiteSpace(steam))
                steam = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam");
            if (!Directory.Exists(steam)) yield break;

            var libs = new List<string> { steam };
            try
            {
                string vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
                if (File.Exists(vdf))
                    foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                        libs.Add(m.Groups[1].Value.Replace("\\\\", "\\"));
            }
            catch { }

            foreach (string lib in libs.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string apps = Path.Combine(lib, "steamapps");
                if (!Directory.Exists(apps)) continue;
                foreach (string acf in Directory.EnumerateFiles(apps, "appmanifest_*.acf"))
                {
                    InstalledProgramItem? item = null;
                    try
                    {
                        string t = File.ReadAllText(acf);
                        string Val(string key) { var m = Regex.Match(t, "\"" + key + "\"\\s+\"([^\"]*)\"", RegexOptions.IgnoreCase); return m.Success ? m.Groups[1].Value : ""; }
                        string id = Val("appid"), name = Val("name"), dirName = Val("installdir");
                        if (id == "228980" || string.IsNullOrWhiteSpace(name)) continue; // Steamworks Common Redistributables
                        long.TryParse(Val("SizeOnDisk"), out long size);
                        string loc = Path.Combine(apps, "common", dirName);
                        item = new InstalledProgramItem
                        {
                            DisplayName = name.Trim(),
                            Publisher = "Steam",
                            DisplayVersion = "-",
                            InstallLocation = loc,
                            EstimatedSize = size > 0 ? FormatHelper.FormatBytes(size) : "-",
                            SizeBytes = size,
                            InstalledOn = Directory.Exists(loc) ? Directory.GetCreationTime(loc) : null,
                            Source = "Steam",
                            ExternalId = id,
                            ManifestPath = acf,
                            UninstallString = "steam://uninstall/" + id
                        };
                    }
                    catch { }
                    if (item != null) yield return item;
                }
            }
        }

        // ---------- aplikacje Sklepu Microsoft ----------

        public static List<InstalledProgramItem> FindStoreApps()
        {
            var list = new List<InstalledProgramItem>();
            const string ps = "Get-AppxPackage | Where-Object { -not $_.IsFramework -and -not $_.NonRemovable -and $_.SignatureKind -eq 'Store' } | Select-Object Name,PackageFullName,Version,Publisher,InstallLocation | ConvertTo-Json -Compress";
            string output = RunPowerShell(ps, 25000);
            if (string.IsNullOrWhiteSpace(output)) return list;

            using var doc = JsonDocument.Parse(output);
            var elements = doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement.EnumerateArray().ToList() : new List<JsonElement> { doc.RootElement };
            foreach (var e in elements)
            {
                string name = e.TryGetProperty("Name", out var n) ? n.GetString() ?? "" : "";
                string full = e.TryGetProperty("PackageFullName", out var f) ? f.GetString() ?? "" : "";
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(full)) continue;
                string pub = e.TryGetProperty("Publisher", out var p) ? p.GetString() ?? "" : "";
                var cn = Regex.Match(pub, "CN=([^,]+)");
                list.Add(new InstalledProgramItem
                {
                    DisplayName = name,
                    Publisher = cn.Success ? cn.Groups[1].Value : "Sklep Microsoft",
                    DisplayVersion = e.TryGetProperty("Version", out var v) ? v.GetString() ?? "-" : "-",
                    InstallLocation = e.TryGetProperty("InstallLocation", out var il) ? il.GetString() ?? "" : "",
                    EstimatedSize = "-",
                    Source = "Sklep Microsoft",
                    ExternalId = full,
                    UninstallString = "appx:" + full
                });
            }
            return list;
        }

        public static string RunPowerShell(string script, int timeoutMs)
        {
            try
            {
                var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command -")
                {
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    StandardOutputEncoding = System.Text.Encoding.UTF8
                };
                using var proc = Process.Start(psi);
                if (proc == null) return string.Empty;
                proc.StandardInput.WriteLine("[Console]::OutputEncoding = [System.Text.Encoding]::UTF8");
                proc.StandardInput.WriteLine(script);
                proc.StandardInput.Close();
                var outTask = proc.StandardOutput.ReadToEndAsync();
                proc.StandardError.ReadToEndAsync();
                if (!proc.WaitForExit(timeoutMs)) { try { proc.Kill(true); } catch { } return string.Empty; }
                return outTask.Result.Trim();
            }
            catch { return string.Empty; }
        }
    }
}
