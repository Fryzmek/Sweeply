using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;
using Sweeply.App.Helpers;

namespace Sweeply.App
{
    /// <summary>Ustawienia (kategorie), strona www i Raport zdrowia PC (Plus).</summary>
    public partial class MainWindow
    {
        private void SettingsCategory_Checked(object sender, RoutedEventArgs e)
        {
            if (PanelSetGeneral == null || PanelSetExclusions == null || PanelSetLogs == null || PanelSetAbout == null) return;
            PanelSetGeneral.Visibility = RbSetGeneral.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            PanelSetExclusions.Visibility = RbSetExclusions.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            PanelSetLogs.Visibility = RbSetLogs.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            PanelSetAbout.Visibility = RbSetAbout.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            if (TxtAboutVersion != null)
                TxtAboutVersion.Text = $"Sweeply {Sweeply.App.Services.OnlineService.CurrentVersionText}";
        }

        private void BtnOpenWebsite_Click(object sender, RoutedEventArgs e)
        {
            try { Process.Start(new ProcessStartInfo { FileName = AppInfo.WebsiteUrl, UseShellExecute = true }); } catch { }
        }

        // ---------- Raport zdrowia PC ----------

        private async void BtnHealthReport_Click(object sender, RoutedEventArgs e)
        {
            if (!_licenseService.IsLicenseActiveNow())
            {
                ShowUnlockModal("Raport zdrowia PC", "Raport zdrowia PC jest dostępny w Sweeply Plus. Aktywuj klucz w zakładce Licencja i aktywacja albo kup Plus na stronie Sweeply.");
                return;
            }

            try
            {
                SetBusy(true, "Tworzenie raportu zdrowia PC...");
                string html = await Task.Run(BuildHealthReportHtml);
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Sweeply");
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, $"Raport_zdrowia_{DateTime.Now:yyyyMMdd_HHmm}.html");
                File.WriteAllText(file, html, new UTF8Encoding(true));
                SetBusy(false, "Raport zapisany");
                RecordActionLog("Raport", "RaportZdrowia", file);
                Process.Start(new ProcessStartInfo { FileName = file, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                SetBusy(false, "Błąd raportu");
                SweeplyMsg.Show("Nie udało się utworzyć raportu: " + ex.Message, "Raport zdrowia PC", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private static string H(string? s) => WebUtility.HtmlEncode(s ?? "");
        private static string Gb(double bytes) => (bytes / 1073741824.0).ToString("0.0") + " GB";

        private static string BuildHealthReportHtml()
        {
            var sb = new StringBuilder();
            string cpu = "";
            try { cpu = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0")?.GetValue("ProcessorNameString")?.ToString()?.Trim() ?? ""; } catch { }

            double totalRam = 0, freeRam = 0;
            try
            {
                var ci = new Microsoft.VisualBasic.Devices.ComputerInfo();
                totalRam = ci.TotalPhysicalMemory; freeRam = ci.AvailablePhysicalMemory;
            }
            catch { }

            int startup = 0;
            try
            {
                foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
                    using (var k = hive.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")) startup += k?.ValueCount ?? 0;
            }
            catch { }

            long tempBytes = 0;
            try
            {
                var opts = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
                int guard = 0;
                foreach (var f in new DirectoryInfo(Path.GetTempPath()).EnumerateFiles("*", opts))
                {
                    try { tempBytes += f.Length; } catch { }
                    if (++guard > 200000) break;
                }
            }
            catch { }

            var up = TimeSpan.FromMilliseconds(Environment.TickCount64);

            sb.Append("<!DOCTYPE html><html lang=\"pl\"><head><meta charset=\"utf-8\"><title>Sweeply - raport zdrowia PC</title><style>");
            sb.Append("body{margin:0;background:#0F1620;color:#EEF3FA;font:15px/1.5 'Segoe UI',system-ui,sans-serif;padding:40px}");
            sb.Append(".w{max-width:900px;margin:0 auto}h1{margin:0 0 4px;font-size:30px}.sub{color:#71829E;margin-bottom:28px}");
            sb.Append(".card{background:#1B2433;border:1px solid #2A3750;border-radius:16px;padding:22px;margin-bottom:18px}h2{margin:0 0 14px;font-size:17px;color:#7FBBFF}");
            sb.Append("table{width:100%;border-collapse:collapse}td{padding:8px 0;border-bottom:1px solid #2A3750}td:first-child{color:#A9B8CF;width:38%}tr:last-child td{border:0}");
            sb.Append(".bar{height:10px;background:#243044;border-radius:6px;overflow:hidden;margin-top:6px}.bar i{display:block;height:100%;background:linear-gradient(90deg,#4C9AFF,#2DD4BF)}.bar i.hi{background:#F26D78}");
            sb.Append(".tag{display:inline-block;padding:2px 10px;border-radius:99px;background:#243044;color:#3DD6A0;font-size:12px;font-weight:600}</style></head><body><div class=\"w\">");
            sb.Append($"<h1>Raport zdrowia PC</h1><div class=\"sub\">{H(Environment.MachineName)} · {DateTime.Now:dd.MM.yyyy HH:mm} · Sweeply {H(Sweeply.App.Services.OnlineService.CurrentVersionText)}</div>");

            sb.Append("<div class=\"card\"><h2>System</h2><table>");
            sb.Append($"<tr><td>System operacyjny</td><td>{H(System.Runtime.InteropServices.RuntimeInformation.OSDescription)}</td></tr>");
            sb.Append($"<tr><td>Procesor</td><td>{H(cpu)} ({Environment.ProcessorCount} wątków)</td></tr>");
            sb.Append($"<tr><td>Czas od uruchomienia</td><td>{(int)up.TotalDays} d {up.Hours} h {up.Minutes} min</td></tr>");
            sb.Append($"<tr><td>Programy w autostarcie</td><td>{startup}</td></tr>");
            sb.Append($"<tr><td>Pliki tymczasowe</td><td>{Gb(tempBytes)} <span class=\"tag\">do wyczyszczenia</span></td></tr>");
            sb.Append("</table></div>");

            double usedPct = totalRam > 0 ? (totalRam - freeRam) * 100.0 / totalRam : 0;
            sb.Append($"<div class=\"card\"><h2>Pamięć RAM</h2>{Gb(totalRam - freeRam)} z {Gb(totalRam)} w użyciu ({usedPct:0}%)<div class=\"bar\"><i class=\"{(usedPct > 85 ? "hi" : "")}\" style=\"width:{usedPct:0}%\"></i></div></div>");

            sb.Append("<div class=\"card\"><h2>Dyski</h2>");
            foreach (var d in DriveInfo.GetDrives().Where(x => x.IsReady && (x.DriveType == DriveType.Fixed || x.DriveType == DriveType.Removable)))
            {
                try
                {
                    double pct = (d.TotalSize - d.AvailableFreeSpace) * 100.0 / d.TotalSize;
                    sb.Append($"<div style=\"margin-bottom:14px\"><b>{H(d.Name)}</b> {H(d.VolumeLabel)} <span style=\"color:#A9B8CF\">· wolne {Gb(d.AvailableFreeSpace)} z {Gb(d.TotalSize)}</span><div class=\"bar\"><i class=\"{(pct > 90 ? "hi" : "")}\" style=\"width:{pct:0}%\"></i></div></div>");
                }
                catch { }
            }
            sb.Append("</div>");

            sb.Append("<div class=\"card\"><h2>Największe procesy (pamięć)</h2><table>");
            try
            {
                foreach (var p in Process.GetProcesses().OrderByDescending(x => { try { return x.WorkingSet64; } catch { return 0L; } }).Take(8))
                {
                    long ws = 0; try { ws = p.WorkingSet64; } catch { }
                    sb.Append($"<tr><td>{H(p.ProcessName)}</td><td>{ws / 1048576} MB</td></tr>");
                }
            }
            catch { }
            sb.Append("</table></div></div></body></html>");
            return sb.ToString();
        }
    }
}
