using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Sweeply.App.Helpers;
using Sweeply.App.Models;
using Sweeply.App.Services;

namespace Sweeply.App
{
    public partial class MainWindow
    {
        private readonly ProcessMonitorService _processService = new();
        private readonly DiskInsightService _insightService = new();
        private readonly BrowserCacheService _browserCacheService = new();
        private readonly GamingProfileService _gamingService = new();
        private readonly ShellCacheService _shellCacheService = new();
        private readonly ShortcutScannerService _shortcutService = new();

        private CancellationTokenSource? _toolsCts;
        private bool _toolBusy;
        private string _activeTool = string.Empty;
        private bool _toolsTargetLoaded;
        private bool _suppressUserFolderSelection;

        private static readonly Dictionary<string, (string Title, string Subtitle, bool NeedsTarget)> ToolInfo = new()
        {
            ["Processes"] = ("Podgląd RAM i procesów", "Programy najbardziej obciążające pamięć RAM i system.", false),
            ["EmptyFolders"] = ("Puste foldery", "Szybkie wyszukiwanie zupełnie pustych folderów.", true),
            ["LargeFiles"] = ("Duże pliki", "Lista największych plików na wskazanym dysku lub w folderze.", true),
            ["BrowserCache"] = ("Cache przeglądarek", "Czyszczenie plików tymczasowych przeglądarek bez utraty haseł i logowania.", false),
            ["Gaming"] = ("Tryb gry", "Jednym kliknięciem: zamyka zbędne programy, włącza wysoką wydajność i wycisza powiadomienia.", false),
            ["FileTypes"] = ("Diagnostyka typów plików", "Podsumowanie miejsca zajmowanego według typów plików.", true),
            ["Shortcuts"] = ("Uszkodzone skróty", "Skróty prowadzace do usuniętych programów i gier.", false),
            ["UserFolders"] = ("Miejsce w folderach użytkownika", "Co zajmuje najwięcej miejsca w Pobranych, Dokumentach, AppData i innych.", false),
            ["Health"] = ("Raport zdrowia PC", "Ocena komputera, dyski, pamięć i autostart – bez wychodzenia z aplikacji.", false),
            ["DiskHealth"] = ("Zdrowie dysków", "Stan SSD i HDD: zdrowie, temperatura, zużycie oraz godziny pracy.", false),
            ["IconCache"] = ("Cache ikon i miniatur", "Bezpieczne czyszczenie buforu ikon i miniatur systemowych.", false)
        };

        // ---------- Infrastruktura ----------

        private Dictionary<string, FrameworkElement> ToolPanels => new()
        {
            ["Processes"] = PanelToolProcesses,
            ["EmptyFolders"] = PanelToolEmpty,
            ["LargeFiles"] = PanelToolLarge,
            ["BrowserCache"] = PanelToolBrowsers,
            ["Gaming"] = PanelToolGaming,
            ["FileTypes"] = PanelToolTypes,
            ["Shortcuts"] = PanelToolShortcuts,
            ["UserFolders"] = PanelToolUserFolders,
            ["IconCache"] = PanelToolIcons,
            ["Health"] = PanelToolHealth,
            ["DiskHealth"] = PanelToolDiskHealth
        };

        private void ToolTile_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not System.Windows.Controls.Button btn || btn.Tag is not string tag) return;
            OpenTool(tag);
        }

        private void BtnToolsBack_Click(object sender, RoutedEventArgs e)
        {
            if (_toolBusy)
            {
                TxtStatus.Text = "Poczekaj na zakończenie operacji lub kliknij 'Zatrzymaj'.";
                return;
            }
            ShowToolsHome();
        }

        private void BtnToolsCancel_Click(object sender, RoutedEventArgs e)
        {
            _toolsCts?.Cancel();
            TxtStatus.Text = "Zatrzymywanie operacji...";
        }

        private void ShowToolsHome()
        {
            _activeTool = string.Empty;
            foreach (var p in ToolPanels.Values) p.Visibility = Visibility.Collapsed;
            ToolsTilesHost.Visibility = Visibility.Visible;
            ToolsToolbar.Visibility = Visibility.Collapsed;
            ToolsTargetBar.Visibility = Visibility.Collapsed;
            TxtToolsTitle.Text = "Narzędzia systemowe";
            TxtToolsSubtitle.Text = "Szybkie narzędzia do diagnostyki i porządkowania komputera. Wybierz narzędzie.";
        }

        private void OpenTool(string tag)
        {
            if (!ToolInfo.TryGetValue(tag, out var info)) return;
            if (tag == "DiskHealth" && !_licenseService.IsLicenseActiveNow())
            {
                ShowUnlockModal("Zdrowie dysków", "Odczyt stanu dysków (temperatura, zużycie, S.M.A.R.T.) jest dostępny w Sweeply Plus.");
                return;
            }

            if (tag == "Health" && !_licenseService.IsLicenseActiveNow())
            {
                ShowUnlockModal("Raport zdrowia PC", "Raport zdrowia PC jest dostępny w Sweeply Plus.");
                return;
            }

            _activeTool = tag;
            ToolsTilesHost.Visibility = Visibility.Collapsed;
            foreach (var kv in ToolPanels)
                kv.Value.Visibility = kv.Key == tag ? Visibility.Visible : Visibility.Collapsed;

            ToolsToolbar.Visibility = Visibility.Visible;
            ToolsTargetBar.Visibility = info.NeedsTarget ? Visibility.Visible : Visibility.Collapsed;
            TxtToolsTitle.Text = info.Title;
            TxtToolsSubtitle.Text = info.Subtitle;

            if (info.NeedsTarget)
                EnsureToolsTargetLoaded();

            switch (tag)
            {
                case "Processes":
                    _ = RefreshProcessesAsync();
                    break;
                case "Gaming":
                    UpdateGamingStateText();
                    if (GridGaming.ItemsSource == null)
                        _ = ScanGamingAsync();
                    break;
                case "IconCache":
                    RefreshIconCacheList();
                    break;
                case "Health":
                    _ = LoadHealthAsync();
                    break;
                case "DiskHealth":
                    EnsureManageDrives();
                    break;
            }
        }

        private void EnsureToolsTargetLoaded()
        {
            if (_toolsTargetLoaded) return;
            var drives = _diskService.GetReadyDrives().Select(d => d.DriveName).ToList();
            CmbToolsTarget.ItemsSource = drives;
            if (drives.Count > 0)
                CmbToolsTarget.SelectedIndex = 0;
            _toolsTargetLoaded = true;
        }

        private void BtnToolsBrowseTarget_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFolderDialog { Title = "Wybierz dysk lub folder" };
            if (dialog.ShowDialog() == true)
                CmbToolsTarget.Text = dialog.FolderName;
        }

        private bool TryGetToolsTarget(out string path)
        {
            path = (CmbToolsTarget.Text ?? string.Empty).Trim().Trim('"');
            if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
            {
                TxtStatus.Text = "Wskaż istniejący dysk lub folder w polu 'Cel'.";
                Sweeply.App.Helpers.SweeplyMsg.Show("Wskaż istniejący dysk lub folder w polu 'Cel'.", "Narzędzia systemowe", MessageBoxButton.OK, MessageBoxImage.Information);
                return false;
            }
            return true;
        }

        private bool TryBeginToolRun(string message, out CancellationToken token)
        {
            token = CancellationToken.None;
            if (_toolBusy)
            {
                TxtStatus.Text = "Inna operacja jest w toku. Poczekaj lub kliknij 'Zatrzymaj'.";
                return false;
            }

            _toolBusy = true;
            _toolsCts?.Dispose();
            _toolsCts = new CancellationTokenSource();
            token = _toolsCts.Token;
            ToolsContent.IsEnabled = false;
            BtnToolsCancel.IsEnabled = true;
            SetBusy(true, message);
            return true;
        }

        private void EndToolRun(string message)
        {
            _toolBusy = false;
            ToolsContent.IsEnabled = true;
            BtnToolsCancel.IsEnabled = false;
            SetBusy(false, message);
        }

        private IProgress<string> ToolProgress() => new Progress<string>(msg => TxtStatus.Text = msg);

        private void ToolFailed(string module, Exception ex)
        {
            EndToolRun($"Błąd: {ex.Message}");
            RecordActionLog(module, "Błąd", ex.Message);
            Sweeply.App.Helpers.SweeplyMsg.Show(ex.Message, $"{module} - błąd", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        private bool ConfirmDestructive(string text, string title = "Potwierdzenie", bool force = false)
        {
            if (!force && !_settings.ConfirmBeforeDelete) return true;
            return Sweeply.App.Helpers.SweeplyMsg.Show(text, title, MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
        }

        // ---------- 1. Podglad RAM i procesow ----------

        private async Task RefreshProcessesAsync()
        {
            if (!TryBeginToolRun("Odczyt procesów i zużycia pamięci...", out var token)) return;
            try
            {
                var mem = _processService.GetMemoryInfo();
                TxtProcMemSummary.Text = mem.TotalBytes > 0
                    ? $"RAM: {FormatHelper.FormatBytes(mem.UsedBytes)} / {FormatHelper.FormatBytes(mem.TotalBytes)} ({mem.UsedPercent:0}%)"
                    : "RAM: brak danych";
                ProcMemBar.Value = Math.Clamp(mem.UsedPercent, 0, 100);

                var list = await _processService.GetTopProcessesAsync(40, token);
                GridProcesses.ItemsSource = list;
                EndToolRun($"Pokazano {list.Count} procesów o największym zużyciu RAM.");
            }
            catch (OperationCanceledException)
            {
                EndToolRun("Przerwano odczyt procesów.");
            }
            catch (Exception ex)
            {
                ToolFailed("Podgląd procesów", ex);
            }
        }

        private async void BtnProcRefresh_Click(object sender, RoutedEventArgs e) => await RefreshProcessesAsync();

        private async void BtnProcClose_Click(object sender, RoutedEventArgs e)
        {
            if (GridProcesses.SelectedItem is not ProcessInfoItem item)
            {
                Sweeply.App.Helpers.SweeplyMsg.Show("Zaznacz proces na liście.", "Zamykanie procesu", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (item.IsProtected)
            {
                Sweeply.App.Helpers.SweeplyMsg.Show($"Proces '{item.Name}' jest chroniony ({item.StatusText}). Zamknięcie go mogło by zawiesić system, dlatego jest zablokowane.", "Zamykanie procesu", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            string title = string.IsNullOrWhiteSpace(item.WindowTitle) ? string.Empty : $"\nOkno: {item.WindowTitle}";
            if (!ConfirmDestructive($"Zamknąć proces '{item.Name}' (PID {item.Pid}, {item.FormattedMemory})?{title}\n\nNiezapisane dane w tym programie mogą zostać utracone.", "Zamykanie procesu", force: true))
                return;

            if (!TryBeginToolRun($"Zamykanie procesu {item.Name}...", out _)) return;
            try
            {
                var (ok, msg) = await _processService.CloseProcessAsync(item);
                RecordActionLog("Podgląd procesów", ok ? "Zamknięcie procesu" : "Nieudane zamknięcie", $"{item.Name} (PID {item.Pid}): {msg}");
                EndToolRun(msg);
                if (!ok)
                    Sweeply.App.Helpers.SweeplyMsg.Show(msg, "Zamykanie procesu", MessageBoxButton.OK, MessageBoxImage.Warning);
                await RefreshProcessesAsync();
            }
            catch (Exception ex)
            {
                ToolFailed("Podgląd procesów", ex);
            }
        }

        // ---------- 2. Puste foldery ----------

        private async void BtnEmptyScan_Click(object sender, RoutedEventArgs e)
        {
            if (!TryGetToolsTarget(out string root)) return;
            if (!TryBeginToolRun($"Szukanie pustych folderów: {root}...", out var token)) return;
            try
            {
                var items = await _insightService.FindEmptyFoldersAsync(root, _settings.ExcludedPaths, ToolProgress(), token);
                GridEmpty.ItemsSource = items;
                TxtEmptySummary.Text = items.Count == 0
                    ? "Nie znaleziono pustych folderów."
                    : $"Znaleziono {items.Count} pustych folderów. Odznacz te, których nie chcesz usuwać.";
                EndToolRun($"Zakończono: {items.Count} pustych folderów w {root}.");
                RecordActionLog("Puste foldery", "Skanowanie", $"{root}: {items.Count} pustych folderów");
            }
            catch (OperationCanceledException)
            {
                EndToolRun("Skanowanie zatrzymane.");
            }
            catch (Exception ex)
            {
                ToolFailed("Puste foldery", ex);
            }
        }

        private void BtnEmptyDelete_Click(object sender, RoutedEventArgs e)
        {
            if (GridEmpty.ItemsSource is not List<EmptyFolderItem> items) return;
            var selected = items.Where(i => i.IsSelected).ToList();
            if (selected.Count == 0)
            {
                TxtStatus.Text = "Nie zaznaczono żadnych folderów.";
                return;
            }

            if (!ConfirmDestructive($"Usunąć {selected.Count} pustych folderów?"))
                return;

            try
            {
                var (deleted, skipped, errors) = _insightService.DeleteEmptyFolders(selected, _settings.ExcludedPaths);
                RecordActionLog("Puste foldery", "Usunięcie", $"Usunięto {deleted}, pominięto {skipped}");
                var remaining = items.Where(i => Directory.Exists(i.FullPath)).ToList();
                GridEmpty.ItemsSource = remaining;
                TxtEmptySummary.Text = $"Usunięto {deleted} folderów, pominięto {skipped}. Uruchom skanowanie ponownie, aby znaleźć foldery, które opustoszały.";
                TxtStatus.Text = $"Usunięto {deleted} pustych folderów (pominięto: {skipped}).";
                if (errors.Count > 0)
                    Sweeply.App.Helpers.SweeplyMsg.Show(string.Join("\n", errors.Take(8)) + (errors.Count > 8 ? $"\n... i {errors.Count - 8} więcej" : string.Empty), "Nie wszystkie foldery usunięto", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                TxtStatus.Text = $"Błąd usuwania: {ex.Message}";
                RecordActionLog("Puste foldery", "Błąd", ex.Message);
            }
        }

        // ---------- 3. Duze pliki ----------

        private async void BtnLargeScan_Click(object sender, RoutedEventArgs e)
        {
            if (!TryGetToolsTarget(out string root)) return;
            int top = int.TryParse((CmbLargeTop.SelectedItem as ComboBoxItem)?.Tag?.ToString(), out int t) ? t : 50;

            if (!TryBeginToolRun($"Szukanie największych plików: {root}...", out var token)) return;
            try
            {
                var items = await _insightService.FindLargestFilesAsync(root, top, 1024 * 1024, _settings.ExcludedPaths, ToolProgress(), token);
                GridLarge.ItemsSource = items;
                long total = items.Sum(i => i.SizeBytes);
                TxtLargeSummary.Text = items.Count == 0
                    ? "Nie znaleziono plików większych niż 1 MB."
                    : $"Pokazano {items.Count} największych plików, razem {FormatHelper.FormatBytes(total)}.";
                EndToolRun($"Zakończono: {items.Count} największych plików w {root}.");
                RecordActionLog("Duże pliki", "Skanowanie", $"{root}: top {items.Count} ({FormatHelper.FormatBytes(total)})");
            }
            catch (OperationCanceledException)
            {
                EndToolRun("Skanowanie zatrzymane.");
            }
            catch (Exception ex)
            {
                ToolFailed("Duże pliki", ex);
            }
        }

        private void BtnLargeShow_Click(object sender, RoutedEventArgs e)
        {
            if (GridLarge.SelectedItem is not LargeFileItem item)
            {
                TxtStatus.Text = "Zaznacz plik na liście.";
                return;
            }
            ShowInExplorer(item.FullPath);
        }

        private void ShowInExplorer(string path)
        {
            try
            {
                if (File.Exists(path))
                    Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = $"/select,\"{path}\"", UseShellExecute = true });
                else if (Directory.Exists(path))
                    Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = $"\"{path}\"", UseShellExecute = true });
                else
                    TxtStatus.Text = "Element nie istnieje juz na dysku.";
            }
            catch (Exception ex)
            {
                TxtStatus.Text = $"Nie udało się otworzyć Eksploratora: {ex.Message}";
            }
        }

        // ---------- 4. Cache przegladarek ----------

        private async void BtnBrowserAnalyze_Click(object sender, RoutedEventArgs e)
        {
            if (!TryBeginToolRun("Analiza pamięci podręcznej przeglądarek...", out var token)) return;
            try
            {
                var items = await _browserCacheService.AnalyzeAsync(_settings.ExcludedPaths, ToolProgress(), token);
                GridBrowsers.ItemsSource = items;
                long total = items.Where(i => i.IsSelected).Sum(i => i.SizeBytes);
                int running = items.Count(i => i.IsRunning);
                TxtBrowserSummary.Text = items.Count == 0
                    ? "Nie znaleziono pamięci podręcznej żadnej obsługiwanej przeglądarki."
                    : $"Do zwolnienia: {FormatHelper.FormatBytes(total)}." + (running > 0 ? $" Działające przeglądarki ({running}) sa odznaczone - zamknij je i przeanalizuj ponownie." : string.Empty) +
                      " Hasła, ciasteczka i logowania zostają nietknięte.";
                EndToolRun($"Analiza zakończona: {items.Count} przeglądarek.");
            }
            catch (OperationCanceledException)
            {
                EndToolRun("Analiza zatrzymana.");
            }
            catch (Exception ex)
            {
                ToolFailed("Cache przeglądarek", ex);
            }
        }

        private async void BtnBrowserClean_Click(object sender, RoutedEventArgs e)
        {
            if (GridBrowsers.ItemsSource is not List<BrowserCacheItem> items || items.Count == 0)
            {
                TxtStatus.Text = "Najpierw kliknij 'Analizuj przeglądarki'.";
                return;
            }

            var selected = items.Where(i => i.IsSelected).ToList();
            if (selected.Count == 0)
            {
                TxtStatus.Text = "Nie zaznaczono żadnej przeglądarki.";
                return;
            }

            string names = string.Join(", ", selected.Select(s => s.Browser));
            if (!ConfirmDestructive($"Usunąć pliki tymczasowe i cache z: {names}?\n\nHasla, ciasteczka i zalogowane sesje zostaną zachowane."))
                return;

            if (!TryBeginToolRun("Czyszczenie pamięci podręcznej przeglądarek...", out var token)) return;
            try
            {
                var (freed, deleted, skippedFiles, skippedBrowsers) = await _browserCacheService.CleanAsync(items, _settings.ExcludedPaths, ToolProgress(), token);
                RecordActionLog("Cache przeglądarek", "Czyszczenie", $"{names}: usunięto {deleted} plików, zwolniono {FormatHelper.FormatBytes(freed)}");

                string msg = $"Usunięto {deleted} plików, zwolniono {FormatHelper.FormatBytes(freed)}.";
                if (skippedFiles > 0) msg += $" Pominięto {skippedFiles} używanych plików.";
                if (skippedBrowsers.Count > 0) msg += $" Pominięto działające: {string.Join(", ", skippedBrowsers)}.";
                EndToolRun(msg);

                var again = await _browserCacheService.AnalyzeAsync(_settings.ExcludedPaths, null, CancellationToken.None);
                GridBrowsers.ItemsSource = again;
                TxtBrowserSummary.Text = msg;
            }
            catch (OperationCanceledException)
            {
                EndToolRun("Czyszczenie zatrzymane (część plików mogła zostać usunięta).");
            }
            catch (Exception ex)
            {
                ToolFailed("Cache przeglądarek", ex);
            }
        }

        // ---------- Zdrowie dyskow (Plus) ----------

        private readonly DiskHealthService _diskHealthService = new();

        private async void BtnDiskHealthScan_Click(object sender, RoutedEventArgs e)
        {
            if (!TryBeginToolRun("Odczyt stanu dysków…", out var token)) return;
            try
            {
                var list = await _diskHealthService.ReadAsync(token);
                GridDiskHealth.ItemsSource = list;
                int bad = list.Count(d => !d.Good);
                TxtDiskHealthSummary.Text = list.Count == 0
                    ? "Nie udało się odczytać dysków (system nie zwrócił danych)."
                    : bad == 0 ? $"Sprawdzono dyski: {list.Count}. Wszystkie wyglądają dobrze."
                    : $"Sprawdzono dyski: {list.Count}. Wymagają uwagi: {bad}.";
                EndToolRun(TxtDiskHealthSummary.Text);
                RecordActionLog("Zdrowie dysków", "Odczyt", TxtDiskHealthSummary.Text);
            }
            catch (OperationCanceledException) { EndToolRun("Zatrzymano."); }
            catch (Exception ex) { ToolFailed("Zdrowie dysków", ex); }
        }

        // ---------- 5. Profil Granie ----------

        private void UpdateGamingStateText()
        {
            var state = _gamingService.LoadState();
            if (state == null)
            {
                TxtGamingState.Text = "Tryb gry: wyłączony.";
                TxtGamingState.Foreground = (System.Windows.Media.Brush)FindResource("AccentGold");
                BtnGamingRestore.IsEnabled = false;
            }
            else
            {
                string apps = state.StoppedApps.Count == 0 ? "brak" : string.Join(", ", state.StoppedApps.Select(a => a.DisplayName));
                string power = string.IsNullOrWhiteSpace(state.PreviousPowerPlan) ? string.Empty : " Plan zasilania: wysoka wydajność.";
                string extra = (state.NotificationsMuted ? " Powiadomienia wyciszone." : "") + (state.GameModeSet ? " Tryb gry Windows włączony." : "");
                TxtGamingState.Text = $"Tryb gry: WŁĄCZONY od {state.ActivatedAtUtc.ToLocalTime():HH:mm}. Zamknięte programy: {apps}.{power}{extra}";
                TxtGamingState.Foreground = (System.Windows.Media.Brush)FindResource("SuccessBrush");
                BtnGamingRestore.IsEnabled = true;
            }
        }

        private List<string> GetGamingExtraNames()
        {
            return (TxtGamingExtra.Text ?? string.Empty)
                .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList();
        }

        private async Task ScanGamingAsync()
        {
            if (!TryBeginToolRun("Wyszukiwanie zbędnych programów działających w tle...", out _)) return;
            try
            {
                var list = await _gamingService.ScanBackgroundAppsAsync(GetGamingExtraNames());
                GridGaming.ItemsSource = list;
                long total = list.Sum(l => l.MemoryBytes);
                EndToolRun(list.Count == 0
                    ? "Nie znaleziono zbędnych programów w tle - tryb Granie nadal może przełączyć plan zasilania."
                    : $"Znaleziono {list.Count} programów w tle zajmujących łącznie {FormatHelper.FormatBytes(total)} RAM.");
            }
            catch (OperationCanceledException)
            {
                EndToolRun("Skanowanie zatrzymane.");
            }
            catch (Exception ex)
            {
                ToolFailed("Profil Granie", ex);
            }
        }

        private async void BtnGamingScan_Click(object sender, RoutedEventArgs e) => await ScanGamingAsync();

        private async void BtnGamingActivate_Click(object sender, RoutedEventArgs e)
        {
            if (_toolBusy)
            {
                TxtStatus.Text = "Inna operacja jest w toku. Poczekaj chwilę i kliknij ponownie.";
                return;
            }

            if (_gamingService.LoadState() != null)
            {
                TxtStatus.Text = "Tryb Granie jest juz włączony. Aby go zakończyć kliknij 'Przywróć normalny tryb'.";
                UpdateGamingStateText();
                return;
            }

            if (GridGaming.ItemsSource is not List<GamingCandidateItem> list)
            {
                await ScanGamingAsync();
                list = GridGaming.ItemsSource as List<GamingCandidateItem> ?? new List<GamingCandidateItem>();
            }

            var selected = list.Where(l => l.IsSelected).ToList();
            bool boost = ChkGamingPower.IsChecked == true;

            if (selected.Count == 0 && !boost && ChkGamingMute.IsChecked != true && ChkGamingGameMode.IsChecked != true)
            {
                TxtStatus.Text = "Nic do zrobienia: zaznacz programy do zamknięcia albo włącz opcje planu zasilania.";
                return;
            }

            if (!TryBeginToolRun("Włączanie trybu Granie...", out var token)) return;
            try
            {
                var (stopped, freed, failed, powerBoosted) = await _gamingService.ActivateAsync(selected, boost, token, ChkGamingMute.IsChecked == true, ChkGamingGameMode.IsChecked == true);
                RecordActionLog("Profil Granie", "Włączenie", $"Zamknięto {stopped} programów (~{FormatHelper.FormatBytes(freed)} RAM), plan zasilania: {(powerBoosted ? "wysoka wydajność" : "bez zmian")}");
                string msg = $"Tryb Granie włączony: zamknięto {stopped} programów, zwolniono około {FormatHelper.FormatBytes(freed)} RAM" + (powerBoosted ? ", włączono plan wysokiej wydajności." : ".");
                if (failed.Count > 0) msg += $" Nie udało się zamknąć: {string.Join(", ", failed)}.";
                EndToolRun(msg);
                UpdateGamingStateText();
                TxtGamingReport.Text = "✓ " + msg;
                if (_gamingService.LoadState() == null)
                    TxtStatus.Text = "Tryb Granie: nic nie zmieniono (brak programów do zamknięcia, plan zasilania juz jest wydajny).";
                await ScanGamingAsync();
            }
            catch (OperationCanceledException)
            {
                EndToolRun("Przerwano. Część programów mogła zostać zamknięta - użyj 'Przywróć normalny tryb'.");
                UpdateGamingStateText();
            }
            catch (Exception ex)
            {
                ToolFailed("Profil Granie", ex);
                UpdateGamingStateText();
            }
        }

        private async void BtnGamingRestore_Click(object sender, RoutedEventArgs e)
        {
            if (_gamingService.LoadState() == null)
            {
                TxtStatus.Text = "Tryb Granie nie jest aktywny - nie ma czego przywracać.";
                UpdateGamingStateText();
                return;
            }

            if (!TryBeginToolRun("Przywracanie normalnego trybu pracy...", out _)) return;
            try
            {
                var (restored, failed) = await _gamingService.RestoreAsync();
                RecordActionLog("Profil Granie", "Przywrócenie", $"Uruchomiono ponownie {restored} programów");
                string msg = $"Przywrócono normalny tryb: uruchomiono {restored} programów.";
                if (failed.Count > 0) msg += $" Nie udało się uruchomić: {string.Join("; ", failed)}.";
                EndToolRun(msg);
                UpdateGamingStateText();
                TxtGamingReport.Text = "✓ " + msg;
                if (failed.Count > 0)
                    Sweeply.App.Helpers.SweeplyMsg.Show(string.Join("\n", failed) + "\n\nUruchom te programy ręcznie.", "Przywracanie trybu", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                ToolFailed("Profil Granie", ex);
            }
        }

        // ---------- 6. Typy plikow ----------

        private async void BtnTypesScan_Click(object sender, RoutedEventArgs e)
        {
            if (!TryGetToolsTarget(out string root)) return;
            if (!TryBeginToolRun($"Analiza typów plików: {root}...", out var token)) return;
            try
            {
                var stats = await _insightService.AnalyzeFileTypesAsync(root, _settings.ExcludedPaths, ToolProgress(), token);
                GridTypes.ItemsSource = stats;
                long total = stats.Sum(s => s.SizeBytes);
                int files = stats.Sum(s => s.FileCount);
                TxtTypesSummary.Text = $"Razem: {FormatHelper.FormatBytes(total)} w {files:n0} plikach ({root}).";
                EndToolRun($"Analiza zakończona: {stats.Count} kategorii, {FormatHelper.FormatBytes(total)}.");
                RecordActionLog("Typy plików", "Analiza", $"{root}: {FormatHelper.FormatBytes(total)}, {files} plików");
            }
            catch (OperationCanceledException)
            {
                EndToolRun("Analiza zatrzymana.");
            }
            catch (Exception ex)
            {
                ToolFailed("Typy plików", ex);
            }
        }

        // ---------- 7. Uszkodzone skroty ----------

        private async void BtnShortcutScan_Click(object sender, RoutedEventArgs e)
        {
            if (!TryBeginToolRun("Szukanie uszkodzonych skrótów...", out var token)) return;
            try
            {
                var items = await _shortcutService.ScanAsync(_settings.ExcludedPaths, ToolProgress(), token);
                GridShortcuts.ItemsSource = items;
                TxtShortcutSummary.Text = items.Count == 0
                    ? "Nie znaleziono uszkodzonych skrótów."
                    : $"Znaleziono {items.Count} uszkodzonych skrótów. Odznacz te, które chcesz zachować - usunięte trafia do Kosza.";
                EndToolRun($"Zakończono: {items.Count} uszkodzonych skrótów.");
                RecordActionLog("Uszkodzone skróty", "Skanowanie", $"Znaleziono {items.Count}");
            }
            catch (OperationCanceledException)
            {
                EndToolRun("Skanowanie zatrzymane.");
            }
            catch (Exception ex)
            {
                ToolFailed("Uszkodzone skróty", ex);
            }
        }

        private void BtnShortcutDelete_Click(object sender, RoutedEventArgs e)
        {
            if (GridShortcuts.ItemsSource is not List<BrokenShortcutItem> items) return;
            var selected = items.Where(i => i.IsSelected).ToList();
            if (selected.Count == 0)
            {
                TxtStatus.Text = "Nie zaznaczono żadnych skrótów.";
                return;
            }

            if (!ConfirmDestructive($"Przenieść {selected.Count} uszkodzonych skrótów do Kosza?"))
                return;

            try
            {
                var (deleted, failed, errors) = _shortcutService.DeleteShortcuts(selected);
                RecordActionLog("Uszkodzone skróty", "Usunięcie", $"Przeniesiono do Kosza {deleted}, błędy {failed}");
                GridShortcuts.ItemsSource = items.Where(i => File.Exists(i.ShortcutPath)).ToList();
                TxtShortcutSummary.Text = $"Przeniesiono do Kosza: {deleted}. Błędy: {failed}.";
                TxtStatus.Text = $"Usunięto {deleted} uszkodzonych skrótów (błędy: {failed}).";
                if (errors.Count > 0)
                    Sweeply.App.Helpers.SweeplyMsg.Show(string.Join("\n", errors.Take(8)), "Nie wszystkie skróty usunięto", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                TxtStatus.Text = $"Błąd usuwania skrótów: {ex.Message}";
                RecordActionLog("Uszkodzone skróty", "Błąd", ex.Message);
            }
        }

        // ---------- 8. Miejsce w folderach uzytkownika ----------

        private async void BtnUserFoldersScan_Click(object sender, RoutedEventArgs e)
        {
            if (!TryBeginToolRun("Liczenie zajętości folderów użytkownika...", out var token)) return;
            List<UserFolderStatItem>? stats = null;
            try
            {
                stats = await _insightService.AnalyzeUserFoldersAsync(ToolProgress(), token);
                _suppressUserFolderSelection = true;
                GridUserFolders.ItemsSource = stats;
                GridUserSubfolders.ItemsSource = null;
                _suppressUserFolderSelection = false;
                long total = stats.Sum(s => s.SizeBytes);
                TxtUserFoldersSummary.Text = $"Razem w tych folderach: {FormatHelper.FormatBytes(total)}. Wybierz folder z lewej, aby zobaczyć jego największe podfoldery.";
                EndToolRun($"Gotowe: {stats.Count} folderów, razem {FormatHelper.FormatBytes(total)}.");
                RecordActionLog("Foldery użytkownika", "Analiza", $"Razem {FormatHelper.FormatBytes(total)}");
            }
            catch (OperationCanceledException)
            {
                _suppressUserFolderSelection = false;
                EndToolRun("Liczenie zatrzymane.");
            }
            catch (Exception ex)
            {
                _suppressUserFolderSelection = false;
                ToolFailed("Foldery użytkownika", ex);
            }
        }

        private async void GridUserFolders_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressUserFolderSelection || GridUserFolders.SelectedItem is not UserFolderStatItem folder) return;
            if (!TryBeginToolRun($"Liczenie podfolderów: {folder.Name}...", out var token)) return;
            try
            {
                var subs = await _insightService.GetTopSubfoldersAsync(folder.FullPath, 15, ToolProgress(), token);
                GridUserSubfolders.ItemsSource = subs;
                EndToolRun($"Największe podfoldery w '{folder.Name}': {subs.Count}.");
            }
            catch (OperationCanceledException)
            {
                EndToolRun("Liczenie zatrzymane.");
            }
            catch (Exception ex)
            {
                ToolFailed("Foldery użytkownika", ex);
            }
        }

        private void BtnUserFolderOpen_Click(object sender, RoutedEventArgs e)
        {
            if (GridUserSubfolders.SelectedItem is TopFolderStatItem sub)
                ShowInExplorer(sub.FullPath);
            else if (GridUserFolders.SelectedItem is UserFolderStatItem folder)
                ShowInExplorer(folder.FullPath);
            else
                TxtStatus.Text = "Zaznacz folder na liście.";
        }

        // ---------- 9. Cache ikon i miniatur ----------

        private void RefreshIconCacheList()
        {
            try
            {
                var files = _shellCacheService.GetCacheFiles();
                GridIconCache.ItemsSource = files;
                long total = files.Sum(f => f.SizeBytes);
                TxtStatus.Text = files.Count == 0
                    ? "Bufor ikon i miniatur jest pusty."
                    : $"Bufor ikon i miniatur: {files.Count} plików, {FormatHelper.FormatBytes(total)}.";
            }
            catch (Exception ex)
            {
                TxtStatus.Text = $"Błąd odczytu buforu: {ex.Message}";
            }
        }

        private void BtnIconAnalyze_Click(object sender, RoutedEventArgs e) => RefreshIconCacheList();

        private async void BtnIconClear_Click(object sender, RoutedEventArgs e)
        {
            if (!ConfirmDestructive("Wyczyścić bufor ikon i miniatur?\n\nEksplorator Windows zostanie na chwilę zatrzymany (zniknie pasek zadań, zamkna się otwarte okna folderów) i uruchomiony ponownie. Zapisz otwarte prace.", "Cache ikon i miniatur", force: true))
                return;

            if (!TryBeginToolRun("Czyszczenie buforu ikon i miniatur...", out _)) return;
            try
            {
                var (success, freed, deleted, failed, message) = await _shellCacheService.ClearAsync(ToolProgress());
                RecordActionLog("Cache ikon i miniatur", success ? "Czyszczenie" : "Częściowe czyszczenie", message);
                EndToolRun(message);
                RefreshIconCacheList();
                TxtStatus.Text = message;
                if (!success)
                    Sweeply.App.Helpers.SweeplyMsg.Show(message, "Cache ikon i miniatur", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (Exception ex)
            {
                ToolFailed("Cache ikon i miniatur", ex);
            }
        }
    }
}
