using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;
using Sweeply.App.Services;

namespace Sweeply.App
{
    /// <summary>Raport zdrowia PC wyświetlany w aplikacji (Plus) oraz zarządzanie dyskami.</summary>
    public partial class MainWindow
    {
        private sealed class HealthSection
        {
            public string Title = string.Empty;
            public List<(string Label, string Value)> Rows = new();
            public List<(string Label, string Detail, double Percent)> Bars = new();
        }

        private bool _healthBusy;

        private void BtnHealthRefresh_Click(object sender, RoutedEventArgs e) => _ = LoadHealthAsync();
        private void BtnHealthSaveHtml_Click(object sender, RoutedEventArgs e) => BtnHealthReport_Click(sender, e);

        private async Task LoadHealthAsync()
        {
            if (_healthBusy) return;
            _healthBusy = true;
            BtnHealthRefresh.IsEnabled = false;
            TxtHealthStamp.Text = "Zbieram dane…";
            try
            {
                var disks = new List<DiskHealthItem>();
                try { disks = await _diskHealthService.ReadAsync(System.Threading.CancellationToken.None); } catch { }
                var (score, headline, sections) = await Task.Run(() => CollectHealth(disks));
                RenderHealth(score, headline, sections);
                TxtHealthStamp.Text = "Zaktualizowano " + DateTime.Now.ToString("HH:mm:ss");
                RecordActionLog("Raport zdrowia", "Odczyt", $"Ocena {score}/100");
            }
            catch (Exception ex)
            {
                TxtHealthStamp.Text = "Błąd: " + ex.Message;
            }
            finally
            {
                _healthBusy = false;
                BtnHealthRefresh.IsEnabled = true;
            }
        }

        private static (int Score, string Headline, List<HealthSection> Sections) CollectHealth(List<DiskHealthItem> disks)
        {
            int score = 100;
            var advice = new List<string>();
            var sections = new List<HealthSection>();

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

            var sys = new HealthSection { Title = "System" };
            sys.Rows.Add(("System operacyjny", System.Runtime.InteropServices.RuntimeInformation.OSDescription));
            sys.Rows.Add(("Procesor", $"{cpu} ({Environment.ProcessorCount} wątków)"));
            sys.Rows.Add(("Czas od uruchomienia", $"{(int)up.TotalDays} d {up.Hours} h {up.Minutes} min"));
            sys.Rows.Add(("Programy w autostarcie", startup.ToString()));
            sys.Rows.Add(("Pliki tymczasowe", $"{tempBytes / 1073741824.0:0.0} GB"));
            sections.Add(sys);
            if (up.TotalDays > 14) { score -= 5; advice.Add("Komputer działa od ponad 2 tygodni, zrestartuj go."); }
            if (startup > 12) { score -= 10; advice.Add($"Dużo programów w autostarcie ({startup}), wyłącz zbędne."); }
            if (tempBytes > 5L * 1073741824) { score -= 5; advice.Add("Dużo plików tymczasowych, uruchom czyszczenie."); }

            var ram = new HealthSection { Title = "Pamięć RAM" };
            double usedPct = totalRam > 0 ? (totalRam - freeRam) * 100.0 / totalRam : 0;
            ram.Bars.Add(("W użyciu", $"{(totalRam - freeRam) / 1073741824.0:0.0} z {totalRam / 1073741824.0:0.0} GB ({usedPct:0}%)", usedPct));
            sections.Add(ram);
            if (usedPct > 85) { score -= 10; advice.Add("Pamięć RAM jest prawie pełna, zamknij ciężkie programy."); }

            var dr = new HealthSection { Title = "Dyski (zajętość)" };
            foreach (var d in DriveInfo.GetDrives().Where(x => x.IsReady && (x.DriveType == DriveType.Fixed || x.DriveType == DriveType.Removable)))
            {
                try
                {
                    double pct = (d.TotalSize - d.AvailableFreeSpace) * 100.0 / d.TotalSize;
                    dr.Bars.Add(($"{d.Name} {d.VolumeLabel}".Trim(), $"wolne {d.AvailableFreeSpace / 1073741824.0:0.0} z {d.TotalSize / 1073741824.0:0.0} GB", pct));
                    if (pct > 90) { score -= 10; advice.Add($"Dysk {d.Name} jest prawie pełny."); }
                }
                catch { }
            }
            sections.Add(dr);

            if (disks.Count > 0)
            {
                var dh = new HealthSection { Title = "Zdrowie dysków (S.M.A.R.T.)" };
                foreach (var d in disks)
                    dh.Rows.Add((d.Name, $"{d.Health}, temp. {d.Temperature}, zużycie {d.Wear}. {d.Verdict}"));
                sections.Add(dh);
                int bad = disks.Count(d => !d.Good);
                if (bad > 0) { score -= 25; advice.Add($"Dyski wymagające uwagi: {bad}. Zrób kopię zapasową ważnych plików."); }
            }

            var procs = new HealthSection { Title = "Największe procesy (pamięć)" };
            try
            {
                foreach (var p in Process.GetProcesses().OrderByDescending(x => { try { return x.WorkingSet64; } catch { return 0L; } }).Take(8))
                {
                    long ws = 0; try { ws = p.WorkingSet64; } catch { }
                    procs.Rows.Add((p.ProcessName, $"{ws / 1048576} MB"));
                }
            }
            catch { }
            sections.Add(procs);

            score = Math.Max(0, score);
            var tips = new HealthSection { Title = "Co poprawić" };
            if (advice.Count == 0) tips.Rows.Add(("Wszystko w porządku", "Nic nie wymaga uwagi."));
            else for (int i = 0; i < advice.Count; i++) tips.Rows.Add(((i + 1) + ".", advice[i]));
            sections.Insert(0, tips);

            string headline = score >= 85 ? "Komputer w bardzo dobrej formie" : score >= 65 ? "Jest dobrze, kilka rzeczy do poprawy" : "Komputer wymaga uwagi";
            return (score, headline, sections);
        }

        private System.Windows.Controls.Border MakeHealthCard(string title, out System.Windows.Controls.StackPanel body)
        {
            var border = new System.Windows.Controls.Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 14, 16, 14), Margin = new Thickness(0, 0, 0, 12), BorderThickness = new Thickness(1) };
            border.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "BgCard");
            border.SetResourceReference(System.Windows.Controls.Border.BorderBrushProperty, "BorderSubtle");
            body = new System.Windows.Controls.StackPanel();
            var head = new System.Windows.Controls.TextBlock { Text = title, FontWeight = FontWeights.Bold, FontSize = 14, Margin = new Thickness(0, 0, 0, 8) };
            head.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "AccentGlow");
            body.Children.Add(head);
            border.Child = body;
            return border;
        }

        private void RenderHealth(int score, string headline, List<HealthSection> sections)
        {
            HealthHost.Children.Clear();

            var hero = new System.Windows.Controls.Border { CornerRadius = new CornerRadius(16), Padding = new Thickness(22, 18, 22, 18), Margin = new Thickness(0, 0, 0, 12) };
            hero.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "HeroBrush");
            var heroRow = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            heroRow.Children.Add(new System.Windows.Controls.TextBlock { Text = score.ToString(), FontSize = 54, FontWeight = FontWeights.ExtraBold, Foreground = System.Windows.Media.Brushes.White, VerticalAlignment = VerticalAlignment.Center });
            var heroText = new System.Windows.Controls.StackPanel { Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            heroText.Children.Add(new System.Windows.Controls.TextBlock { Text = "z 100 punktów", Foreground = System.Windows.Media.Brushes.White, Opacity = 0.8 });
            heroText.Children.Add(new System.Windows.Controls.TextBlock { Text = headline, FontSize = 18, FontWeight = FontWeights.Bold, Foreground = System.Windows.Media.Brushes.White });
            heroRow.Children.Add(heroText);
            hero.Child = heroRow;
            HealthHost.Children.Add(hero);

            foreach (var sec in sections)
            {
                var card = MakeHealthCard(sec.Title, out var body);
                foreach (var (label, value) in sec.Rows)
                {
                    var g = new System.Windows.Controls.Grid { Margin = new Thickness(0, 3, 0, 3) };
                    g.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new GridLength(0.34, GridUnitType.Star) });
                    g.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new GridLength(0.66, GridUnitType.Star) });
                    var l = new System.Windows.Controls.TextBlock { Text = label, TextTrimming = TextTrimming.CharacterEllipsis };
                    l.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextSecondary");
                    var v = new System.Windows.Controls.TextBlock { Text = value, TextWrapping = TextWrapping.Wrap };
                    v.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextPrimary");
                    System.Windows.Controls.Grid.SetColumn(v, 1);
                    g.Children.Add(l); g.Children.Add(v);
                    body.Children.Add(g);
                }
                foreach (var (label, detail, pct) in sec.Bars)
                {
                    var t = new System.Windows.Controls.TextBlock { Text = $"{label}  ·  {detail}", Margin = new Thickness(0, 6, 0, 3) };
                    t.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextPrimary");
                    var bar = new System.Windows.Controls.ProgressBar { Maximum = 100, Value = Math.Min(100, pct), Height = 8 };
                    body.Children.Add(t); body.Children.Add(bar);
                }
                HealthHost.Children.Add(card);
            }
        }

        // ---------- zarządzanie dyskami (Plus) ----------

        private void EnsureManageDrives()
        {
            if (CmbManageDrive.Items.Count > 0) return;
            foreach (var d in DriveInfo.GetDrives().Where(x => x.IsReady && x.DriveType == DriveType.Fixed))
                CmbManageDrive.Items.Add(d.Name.TrimEnd('\\'));
            if (CmbManageDrive.Items.Count > 0) CmbManageDrive.SelectedIndex = 0;
        }

        private async Task RunDiskManageAsync(string title, string script, int timeoutMs)
        {
            if (_toolBusy) { TxtDiskManage.Text = "Poczekaj na zakończenie poprzedniej operacji."; return; }
            _toolBusy = true;
            BtnDiskOptimize.IsEnabled = BtnDiskChkdsk.IsEnabled = BtnDiskTrimAll.IsEnabled = false;
            TxtDiskManage.Text = title + "… to może potrwać kilka minut.";
            try
            {
                string output = await Task.Run(() => GameLibraryService.RunPowerShell(script, timeoutMs));
                var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
                TxtDiskManage.Text = title + ": gotowe." + (lines.Count > 0 ? " " + string.Join(" ", lines.TakeLast(4)) : string.Empty);
                RecordActionLog("Dyski", title, TxtDiskManage.Text);
            }
            catch (Exception ex) { TxtDiskManage.Text = title + ": błąd " + ex.Message; }
            finally
            {
                _toolBusy = false;
                BtnDiskOptimize.IsEnabled = BtnDiskChkdsk.IsEnabled = BtnDiskTrimAll.IsEnabled = true;
            }
        }

        private static string? DriveLetterOf(object? item)
        {
            string s = item?.ToString() ?? string.Empty;
            return s.Length >= 1 && char.IsLetter(s[0]) ? s.Substring(0, 1) : null;
        }

        private async void BtnDiskOptimize_Click(object sender, RoutedEventArgs e)
        {
            string? l = DriveLetterOf(CmbManageDrive.SelectedItem);
            if (l == null) { TxtDiskManage.Text = "Wybierz dysk."; return; }
            await RunDiskManageAsync($"Optymalizacja {l}:", $"Optimize-Volume -DriveLetter {l} -Verbose 4>&1 | Out-String", 30 * 60 * 1000);
        }

        private async void BtnDiskChkdsk_Click(object sender, RoutedEventArgs e)
        {
            string? l = DriveLetterOf(CmbManageDrive.SelectedItem);
            if (l == null) { TxtDiskManage.Text = "Wybierz dysk."; return; }
            await RunDiskManageAsync($"Skanowanie błędów {l}:", $"chkdsk {l}: /scan | Out-String", 30 * 60 * 1000);
        }

        private async void BtnDiskTrimAll_Click(object sender, RoutedEventArgs e)
        {
            const string script = "Get-Volume | Where-Object { $_.DriveLetter -and $_.DriveType -eq 'Fixed' } | ForEach-Object { $l = $_.DriveLetter; $t = (Get-Partition -DriveLetter $l | Get-Disk | Get-PhysicalDisk).MediaType; if ($t -eq 'SSD') { Optimize-Volume -DriveLetter $l -ReTrim -Verbose 4>&1 | Out-String } }";
            await RunDiskManageAsync("TRIM dysków SSD", script, 20 * 60 * 1000);
        }
    }
}
