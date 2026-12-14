using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Sweeply.App.Helpers;
using Sweeply.App.Services;

namespace Sweeply.App
{
    /// <summary>Centrum sterownikow: lista + aktualizacja pojedynczo (Windows Update / winget / plik .inf / katalog).</summary>
    public partial class MainWindow
    {
        private readonly DriverCenterService _driverCenter = new();
        private List<DriverRow> _driverRows = new();
        private CancellationTokenSource? _driverCts;
        private bool _driverBusy;

        private void SetDriverBusy(bool busy, string? text = null)
        {
            _driverBusy = busy;
            BtnDrvScan.IsEnabled = !busy;
            if (BtnDrvUpdateAll != null) BtnDrvUpdateAll.IsEnabled = !busy;
            BtnDrvCancel.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            BarDriverUpdate.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            if (text != null) { TxtDriverUpdateStatus.Text = text; TxtStatus.Text = text; }
        }

        private async void BtnDrvScan_Click(object sender, RoutedEventArgs e)
        {
            if (_driverBusy) return;
            _driverCts?.Dispose();
            _driverCts = new CancellationTokenSource();
            SetDriverBusy(true, "Wyszukiwanie sterowników…");
            try
            {
                var progress = new Progress<string>(m => { TxtDriverUpdateStatus.Text = m; });
                var res = await _driverCenter.ScanAsync(progress, _driverCts.Token);
                _driverRows = res.Rows;
                ApplyDriverFilter();
                int upd = _driverRows.Count(r => r.HasUpdate);
                string msg = $"Znaleziono sterowników: {_driverRows.Count}. Dostępne aktualizacje: {upd}" +
                             (res.WuCount + res.WingetCount > 0 ? $" (Windows Update: {res.WuCount}, winget: {res.WingetCount})." : ".") +
                             (upd > 0 ? " Kliknij „Aktualizuj” przy wybranym sterowniku." : "") +
                             (res.Warning != null ? "  " + res.Warning : "");
                SetDriverBusy(false, msg);
                RecordActionLog("Sterowniki", "Skan", msg);
            }
            catch (OperationCanceledException) { SetDriverBusy(false, "Przerwano."); }
            catch (Exception ex)
            {
                SetDriverBusy(false, "Nie udało się przeskanować sterowników: " + ex.Message);
                RecordActionLog("Sterowniki", "Błąd", ex.Message);
            }
        }

        private void BtnDrvCancel_Click(object sender, RoutedEventArgs e)
        {
            _driverCts?.Cancel();
            TxtDriverUpdateStatus.Text = "Zatrzymywanie…";
        }

        private void DrvFilter_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => ApplyDriverFilter();
        private void DrvFilter_Changed(object sender, RoutedEventArgs e) => ApplyDriverFilter();

        private void ApplyDriverFilter()
        {
            if (LstDrivers == null || TxtDrvFilter == null || ChkDrvOnlyUpdates == null) return;
            string f = (TxtDrvFilter.Text ?? "").Trim().ToLowerInvariant();
            bool only = ChkDrvOnlyUpdates.IsChecked == true;
            LstDrivers.ItemsSource = _driverRows.Where(r =>
                (!only || r.HasUpdate) &&
                (f.Length == 0 || (r.Name + " " + r.Manufacturer + " " + r.ClassLabel).ToLowerInvariant().Contains(f))).ToList();
        }

        private static DriverRow? RowOf(object sender) => (sender as FrameworkElement)?.DataContext as DriverRow;

        /// <summary>Aktualizuje jeden wiersz i zapisuje wynik w jego statusie. Zwraca true, gdy sie udalo.</summary>
        private async Task<bool> UpdateRowAsync(DriverRow row, CancellationToken ct)
        {
            row.Busy = true;
            row.Status = "Aktualizowanie…";
            try
            {
                var progress = new Progress<string>(m => { row.Status = m; TxtDriverUpdateStatus.Text = m; });
                var r = await _driverCenter.InstallAsync(row, progress, ct);
                row.Busy = false;
                row.Done = r.Ok;
                row.Status = r.Ok ? "✓ " + r.Message : "✗ " + r.Message;
                RecordActionLog("Sterowniki", r.Ok ? "Aktualizacja" : "Błąd aktualizacji", $"{row.Name} – {r.Message}");
                return r.Ok;
            }
            catch (OperationCanceledException) { row.Busy = false; row.Status = "Przerwano."; throw; }
            catch (Exception ex)
            {
                row.Busy = false; row.Status = "✗ " + ex.Message;
                return false;
            }
        }

        private async void DrvUpdate_Click(object sender, RoutedEventArgs e)
        {
            var row = RowOf(sender);
            if (row == null || !row.CanUpdate || _driverBusy) return;
            if (_settings.ConfirmBeforeDelete)
            {
                var ask = SweeplyMsg.Show(
                    $"Zaktualizować sterownik:\n{row.Name}\n\nŹródło: {row.SourceLabel}. Przed instalacją Sweeply spróbuje utworzyć punkt przywracania. Może być potrzebny restart.",
                    "Aktualizacja sterownika", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (ask != MessageBoxResult.Yes) return;
            }
            _driverCts?.Dispose();
            _driverCts = new CancellationTokenSource();
            SetDriverBusy(true, $"Aktualizacja: {row.Name}…");
            try
            {
                bool ok = await UpdateRowAsync(row, _driverCts.Token);
                SetDriverBusy(false, $"{row.Name}: {row.Status.TrimStart('✓', '✗', ' ')}");
                if (ok) await OfferOldDriverCleanupAsync();
            }
            catch (OperationCanceledException) { SetDriverBusy(false, "Przerwano."); }
        }

        /// <summary>Aktualizuje po kolei wszystkie sterowniki z dostepna aktualizacja.</summary>
        private async void BtnDrvUpdateAll_Click(object sender, RoutedEventArgs e)
        {
            if (_driverBusy) return;
            var todo = _driverRows.Where(r => r.CanUpdate).ToList();
            if (todo.Count == 0)
            {
                TxtDriverUpdateStatus.Text = "Brak sterowników do aktualizacji. Kliknij „Wyszukaj sterowniki”.";
                return;
            }
            string names = string.Join("\n - ", todo.Take(12).Select(r => $"{r.Name} ({r.SourceLabel})"));
            if (todo.Count > 12) names += $"\n ... i {todo.Count - 12} więcej";
            var ask = SweeplyMsg.Show(
                $"Zaktualizować {todo.Count} sterowników po kolei?\n\n - {names}\n\nSweeply utworzy punkt przywracania przed instalacją. Po zakończeniu może być potrzebny restart.",
                "Aktualizuj wszystko", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (ask != MessageBoxResult.Yes) return;

            _driverCts?.Dispose();
            _driverCts = new CancellationTokenSource();
            int ok = 0, fail = 0, i = 0;
            try
            {
                foreach (var row in todo)
                {
                    i++;
                    SetDriverBusy(true, $"({i}/{todo.Count}) {row.Name}…");
                    if (await UpdateRowAsync(row, _driverCts.Token)) ok++; else fail++;
                }
                SetDriverBusy(false, $"Gotowe: zaktualizowano {ok}, błędy: {fail}. Jeśli któryś sterownik tego wymaga, uruchom ponownie komputer.");
                RecordActionLog("Sterowniki", "Aktualizuj wszystko", $"OK: {ok}, błędy: {fail}");
                if (ok > 0) await OfferOldDriverCleanupAsync();
            }
            catch (OperationCanceledException) { SetDriverBusy(false, $"Przerwano. Zaktualizowano {ok}, błędy: {fail}."); }
        }

        private async Task OfferOldDriverCleanupAsync()
        {
            var ask = SweeplyMsg.Show(
                "Sterownik zaktualizowany. Windows zostawia poprzednie wersje w magazynie sterowników.\n\nUsunąć teraz starsze wersje, żeby zostały tylko najnowsze?",
                "Usuń stare wersje", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (ask == MessageBoxResult.Yes) await CleanOldDriversAsync(askFirst: false);
        }

        private async void BtnDrvCleanOld_Click(object sender, RoutedEventArgs e)
        {
            if (_driverBusy) return;
            await CleanOldDriversAsync(askFirst: true);
        }

        private async Task CleanOldDriversAsync(bool askFirst)
        {
            if (_driverBusy) return;
            _driverCts?.Dispose();
            _driverCts = new CancellationTokenSource();
            SetDriverBusy(true, "Szukanie starszych wersji sterowników…");
            try
            {
                var progress = new Progress<string>(m => { TxtDriverUpdateStatus.Text = m; });
                var old = await _driverCenter.FindOldDriverPackagesAsync(progress, _driverCts.Token);
                if (old.Count == 0)
                {
                    SetDriverBusy(false, "Nie ma starszych wersji sterowników do usunięcia.");
                    return;
                }
                string list = string.Join("\n - ", old.Take(15).Select(o => $"{o.Provider} {o.Class} {o.Version} ({o.Date})"));
                if (old.Count > 15) list += $"\n ... i {old.Count - 15} więcej";
                SetDriverBusy(false, $"Znaleziono starszych wersji: {old.Count}.");
                if (askFirst)
                {
                    var ask = SweeplyMsg.Show(
                        $"Znaleziono {old.Count} starszych kopii sterowników (zostaje najnowsza z każdej grupy):\n\n - {list}\n\nUsunąć je? Sterowniki aktualnie używane przez urządzenia zostaną pominięte przez system.",
                        "Usuń stare wersje sterowników", MessageBoxButton.YesNo, MessageBoxImage.Warning);
                    if (ask != MessageBoxResult.Yes) return;
                }
                SetDriverBusy(true, "Usuwanie starych wersji…");
                var res = await _driverCenter.RemoveOldDriverPackagesAsync(old, progress, _driverCts.Token);
                SetDriverBusy(false, $"Usunięto starych wersji: {res.Removed}. Pominięto (w użyciu): {res.Skipped}.");
                RecordActionLog("Sterowniki", "Usuwanie starych wersji", $"Usunięto {res.Removed}, pominięto {res.Skipped}");
            }
            catch (OperationCanceledException) { SetDriverBusy(false, "Przerwano."); }
            catch (Exception ex) { SetDriverBusy(false, "Nie udało się: " + ex.Message); }
        }

        private async void BtnDrvBackup_Click(object sender, RoutedEventArgs e)
        {
            if (_driverBusy) return;
            var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Gdzie zapisać kopię sterowników?" };
            if (dlg.ShowDialog() != true) return;
            string target = System.IO.Path.Combine(dlg.FolderName, "Sweeply_sterowniki_" + DateTime.Now.ToString("yyyyMMdd_HHmm"));
            _driverCts?.Dispose();
            _driverCts = new CancellationTokenSource();
            SetDriverBusy(true, "Tworzenie kopii zapasowej sterowników…");
            try
            {
                bool ok = await _driverCenter.ExportDriversAsync(target, _driverCts.Token);
                SetDriverBusy(false, ok ? "Kopia sterowników zapisana w: " + target : "Nie udało się utworzyć pełnej kopii sterowników.");
                RecordActionLog("Sterowniki", "Kopia zapasowa", target);
            }
            catch (OperationCanceledException) { SetDriverBusy(false, "Przerwano."); }
            catch (Exception ex) { SetDriverBusy(false, "Błąd: " + ex.Message); }
        }

        private void DrvMore_Click(object sender, RoutedEventArgs e)
        {
            var row = RowOf(sender);
            if (row == null) return;
            var menu = new System.Windows.Controls.ContextMenu();
            System.Windows.Controls.MenuItem Add(string header, Action act)
            {
                var mi = new System.Windows.Controls.MenuItem { Header = header };
                mi.Click += (_, _) => { try { act(); } catch (Exception ex) { TxtStatus.Text = ex.Message; } };
                menu.Items.Add(mi);
                return mi;
            }
            string hwid = (row.HardwareId ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? "";
            string q = Uri.EscapeDataString(string.IsNullOrEmpty(hwid) ? row.Name : hwid);
            Add("Szukaj w Katalogu Microsoft Update", () => OpenUrl("https://www.catalog.update.microsoft.com/Search.aspx?q=" + q));
            Add("Strona producenta", () => OpenUrl(VendorUrl(row.Manufacturer + " " + row.Name)));
            Add("Szukaj w internecie", () => OpenUrl("https://www.google.com/search?q=" + Uri.EscapeDataString((string.IsNullOrEmpty(hwid) ? row.Name : row.Name + " " + hwid) + " driver download")));
            Add("Kopiuj ID sprzętu", () => { if (!string.IsNullOrEmpty(hwid)) System.Windows.Clipboard.SetText(hwid); TxtStatus.Text = "Skopiowano ID sprzętu."; });
            menu.PlacementTarget = sender as UIElement;
            menu.IsOpen = true;
        }

        private static void OpenUrl(string url) => Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });

        private static string VendorUrl(string text)
        {
            string u = text.ToUpperInvariant();
            if (u.Contains("NVIDIA") || u.Contains("GEFORCE")) return "https://www.nvidia.com/pl-pl/geforce/drivers/";
            if (u.Contains("RADEON") || u.Contains("AMD")) return "https://www.amd.com/en/support";
            if (u.Contains("INTEL")) return "https://www.intel.com/content/www/us/en/support/detect.html";
            if (u.Contains("REALTEK")) return "https://www.realtek.com/Download/Index";
            if (u.Contains("ASUS")) return "https://www.asus.com/support/";
            if (u.Contains("GIGABYTE")) return "https://www.gigabyte.com/Support";
            if (u.Contains("MSI")) return "https://www.msi.com/support";
            if (u.Contains("LOGITECH")) return "https://support.logi.com/";
            if (u.Contains("STEELSERIES")) return "https://steelseries.com/gg";
            if (u.Contains("RAZER")) return "https://www.razer.com/synapse-4";
            if (u.Contains("QUALCOMM")) return "https://www.qualcomm.com/support";
            return "https://www.google.com/search?q=" + Uri.EscapeDataString(text + " official driver");
        }

        private async void BtnDrvRescan_Click(object sender, RoutedEventArgs e)
        {
            if (_driverBusy) return;
            SetDriverBusy(true, "Skanowanie zmian sprzętu…");
            try
            {
                await _driverCenter.RescanHardwareAsync(CancellationToken.None);
                SetDriverBusy(false, "System ponownie wykrył urządzenia. Kliknij „Wyszukaj sterowniki”, aby odświeżyć listę.");
            }
            catch (Exception ex) { SetDriverBusy(false, "Nie udało się: " + ex.Message); }
        }

        private async void BtnDrvInf_Click(object sender, RoutedEventArgs e)
        {
            if (_driverBusy) return;
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Wskaż plik sterownika (.inf)", Filter = "Sterownik (*.inf)|*.inf" };
            if (dlg.ShowDialog() != true) return;
            if (SweeplyMsg.Show($"Zainstalować sterownik z pliku:\n{dlg.FileName}\n\nUżywaj tylko sterowników pobranych ze strony producenta.", "Instalacja z pliku", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            SetDriverBusy(true, "Instalowanie sterownika z pliku…");
            try
            {
                string o = await _driverCenter.InstallInfAsync(dlg.FileName, CancellationToken.None);
                SetDriverBusy(false, "Wynik pnputil: " + (o.Length > 300 ? o[..300] : o).Replace('\n', ' '));
                RecordActionLog("Sterowniki", "Instalacja z pliku", dlg.FileName);
            }
            catch (Exception ex) { SetDriverBusy(false, "Błąd: " + ex.Message); }
        }
    }
}
