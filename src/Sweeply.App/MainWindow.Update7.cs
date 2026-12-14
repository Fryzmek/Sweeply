using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using Sweeply.App.Helpers;
using Sweeply.App.Models;
using Sweeply.App.Services;

namespace Sweeply.App
{
    /// <summary>Update 7: szybkie czyszczenie, statystyka, aktualizacje, eksport/import ustawien, punkt przywracania, wyszukiwarka Ctrl+K.</summary>
    public partial class MainWindow
    {
        // ---------- statystyka zwolnionego miejsca ----------
        private void AddFreed(long bytes)
        {
            if (bytes <= 0) return;
            _settings.TotalFreedBytes += bytes;
            _settingsService.SaveSettings(_settings);
            UpdateHomeFreedText();
        }

        private void UpdateHomeFreedText()
        {
            if (TxtHomeFreed == null) return;
            TxtHomeFreed.Text = _settings.TotalFreedBytes > 0
                ? $"Dotąd zwolniono łącznie {FormatHelper.FormatBytes(_settings.TotalFreedBytes)}."
                : "Kliknij „Szybkie czyszczenie”, żeby zacząć.";
        }

        // ---------- szybkie czyszczenie ----------
        private bool _quickCleanBusy;

        private async void BtnQuickClean_Click(object sender, RoutedEventArgs e)
        {
            if (_quickCleanBusy) return;
            _quickCleanBusy = true;
            try
            {
                SetBusy(true, "Szukanie plików do wyczyszczenia…");
                var items = await _cleanerService.AnalyzeSystemAndBrowsersAsync(_settings.ExcludedPaths);
                long total = items.Sum(i => i.SizeBytes);
                if (items.Count == 0 || total <= 0)
                {
                    SetBusy(false, "Nie ma czego czyścić. Komputer jest już czysty.");
                    return;
                }
                SetBusy(false, $"Znaleziono {FormatHelper.FormatBytes(total)} do wyczyszczenia.");
                string groups = string.Join("\n - ", items
                    .GroupBy(i => i.Category)
                    .Select(g => new { g.Key, Size = g.Sum(x => x.SizeBytes) })
                    .OrderByDescending(g => g.Size).Take(8)
                    .Select(g => $"{g.Key}: {FormatHelper.FormatBytes(g.Size)}"));
                var ask = SweeplyMsg.Show(
                    $"Do wyczyszczenia: {FormatHelper.FormatBytes(total)} ({items.Count} pozycji).\n\n - {groups}\n\nUsunąć te pliki? Foldery z listy wykluczeń zostaną pominięte.",
                    "Szybkie czyszczenie", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (ask != MessageBoxResult.Yes) return;

                SetBusy(true, "Czyszczenie…");
                var (freed, count) = await _cleanerService.CleanSelectedAsync(items, _settings.ExcludedPaths);
                RecordActionLog("Czyszczenie plików", "Szybkie czyszczenie", $"Usunięto {count} plików, zwolniono {FormatHelper.FormatBytes(freed)}");
                AddFreed(freed);
                _settings.LastAutoCleanUtc = DateTime.UtcNow;
                _settingsService.SaveSettings(_settings);
                SetBusy(false, $"Gotowe: usunięto {count} plików i zwolniono {FormatHelper.FormatBytes(freed)}.");
                RefreshHomeDashboard();
            }
            catch (Exception ex) { SetBusy(false, "Nie udało się wyczyścić: " + ex.Message); }
            finally { _quickCleanBusy = false; }
        }

        // ---------- aktualizacje ----------
        private async void BtnCheckUpdate_Click(object sender, RoutedEventArgs e)
        {
            TxtAppToolsStatus.Text = "Sprawdzanie aktualizacji…";
            var upd = await _online.CheckUpdateAsync();
            if (upd == null)
            {
                TxtAppToolsStatus.Text = $"Masz najnowszą wersję ({OnlineService.CurrentVersionText}) albo nie można połączyć się ze źródłem aktualizacji.";
                return;
            }
            TxtAppToolsStatus.Text = $"Dostępna wersja {upd.Version} (masz {OnlineService.CurrentVersionText}).";
            string notes = string.IsNullOrWhiteSpace(upd.Notes) ? "" : "\n\n" + upd.Notes;
            var ask = SweeplyMsg.Show($"Dostępna jest nowa wersja Sweeply {upd.Version}.{notes}\n\nOtworzyć stronę pobierania?", "Aktualizacja", MessageBoxButton.YesNo, MessageBoxImage.Information);
            if (ask == MessageBoxResult.Yes)
                Process.Start(new ProcessStartInfo { FileName = upd.Url, UseShellExecute = true });
        }

        // ---------- eksport / import ustawien ----------
        private void BtnExportSettings_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog { Title = "Zapisz ustawienia", Filter = "Ustawienia Sweeply (*.json)|*.json", FileName = "Sweeply_ustawienia.json" };
            if (dlg.ShowDialog() != true) return;
            try
            {
                var copy = JsonSerializer.Deserialize<AppSettingsModel>(JsonSerializer.Serialize(_settings)) ?? new AppSettingsModel();
                copy.PersistedLogs = new List<ActionLogEntry>();
                File.WriteAllText(dlg.FileName, JsonSerializer.Serialize(copy, new JsonSerializerOptions { WriteIndented = true }));
                TxtAppToolsStatus.Text = "Ustawienia zapisane: " + dlg.FileName;
            }
            catch (Exception ex) { TxtAppToolsStatus.Text = "Nie udało się zapisać: " + ex.Message; }
        }

        private void BtnImportSettings_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Wczytaj ustawienia", Filter = "Ustawienia Sweeply (*.json)|*.json" };
            if (dlg.ShowDialog() != true) return;
            try
            {
                var loaded = JsonSerializer.Deserialize<AppSettingsModel>(File.ReadAllText(dlg.FileName));
                if (loaded == null) { TxtAppToolsStatus.Text = "Plik jest pusty lub uszkodzony."; return; }
                _settings.MinimizeToTray = loaded.MinimizeToTray;
                _settings.RunOnWindowsStartup = loaded.RunOnWindowsStartup;
                _settings.ThemeMode = loaded.ThemeMode;
                _settings.LanguageCode = loaded.LanguageCode;
                _settings.AutoCleanSchedule = loaded.AutoCleanSchedule;
                _settings.AutoRegistrySchedule = loaded.AutoRegistrySchedule;
                _settings.ConfirmBeforeDelete = loaded.ConfirmBeforeDelete;
                _settings.AutoRefreshStartup = loaded.AutoRefreshStartup;
                _settings.SimpleLook = loaded.SimpleLook;
                _settings.ExcludedPaths = loaded.ExcludedPaths ?? new List<string>();
                _settingsService.SaveSettings(_settings);
                _settingsService.ApplyTheme(_settings.ThemeMode);
                TxtAppToolsStatus.Text = "Ustawienia wczytane. Uruchom Sweeply ponownie, żeby zastosować wszystkie zmiany.";
            }
            catch (Exception ex) { TxtAppToolsStatus.Text = "Nie udało się wczytać: " + ex.Message; }
        }

        // ---------- punkt przywracania ----------
        private async void BtnRestorePoint_Click(object sender, RoutedEventArgs e)
        {
            TxtAppToolsStatus.Text = "Tworzenie punktu przywracania…";
            bool ok = await Task.Run(() =>
            {
                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = "powershell.exe",
                        Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"Enable-ComputerRestore -Drive $env:SystemDrive; Checkpoint-Computer -Description 'Sweeply - reczny punkt' -RestorePointType MODIFY_SETTINGS -ErrorAction Stop\"",
                        UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true
                    };
                    using var p = Process.Start(psi);
                    if (p == null) return false;
                    p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd();
                    p.WaitForExit(120000);
                    return p.HasExited && p.ExitCode == 0;
                }
                catch { return false; }
            });
            TxtAppToolsStatus.Text = ok
                ? "Punkt przywracania utworzony."
                : "Nie udało się utworzyć punktu przywracania. Windows pozwala na jeden na 24 godziny, a ochrona systemu musi być włączona.";
            RecordActionLog("System", "Punkt przywracania", ok ? "Utworzono" : "Nie udało się");
        }

        // ---------- Ctrl+K: szybka wyszukiwarka funkcji ----------
        private void MainWindow_PreviewKeyDown7(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == Key.K && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
            {
                e.Handled = true;
                ShowCommandPalette();
            }
        }

        private void ShowCommandPalette()
        {
            var entries = new List<(string Title, Action Run)>();
            foreach (var b in NavButtons)
            {
                if (b == null || b.Visibility != Visibility.Visible || !b.IsEnabled) continue;
                string title = b.Content?.ToString() ?? "";
                string tag = b.Tag?.ToString() ?? "";
                if (title.Length == 0 || tag.Length == 0) continue;
                entries.Add((title, () => SwitchToView(tag, recordHistory: true)));
            }
            entries.Add(("Szybkie czyszczenie", () => BtnQuickClean_Click(this, new RoutedEventArgs())));
            entries.Add(("Sprawdź aktualizacje", () => { SwitchToView("Settings", recordHistory: true); BtnCheckUpdate_Click(this, new RoutedEventArgs()); }));
            entries.Add(("Utwórz punkt przywracania", () => { SwitchToView("Settings", recordHistory: true); BtnRestorePoint_Click(this, new RoutedEventArgs()); }));

            var win = new Window
            {
                Width = 460, Height = 340, Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
                BorderThickness = new Thickness(1)
            };
            win.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "BgCard");
            win.SetResourceReference(System.Windows.Controls.Control.BorderBrushProperty, "AccentBrush");

            var panel = new System.Windows.Controls.DockPanel { Margin = new Thickness(12) };
            var box = new System.Windows.Controls.TextBox { Height = 36, FontSize = 14, Padding = new Thickness(10, 0, 10, 0), VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 10) };
            System.Windows.Controls.DockPanel.SetDock(box, System.Windows.Controls.Dock.Top);
            var list = new System.Windows.Controls.ListBox { Background = System.Windows.Media.Brushes.Transparent, BorderThickness = new Thickness(0) };
            list.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "TextPrimary");
            panel.Children.Add(box);
            panel.Children.Add(list);
            win.Content = panel;

            void Fill()
            {
                string f = (box.Text ?? "").Trim().ToLowerInvariant();
                list.ItemsSource = entries.Where(x => f.Length == 0 || x.Title.ToLowerInvariant().Contains(f)).Select(x => x.Title).ToList();
                if (list.Items.Count > 0) list.SelectedIndex = 0;
            }
            void Run()
            {
                if (list.SelectedItem is not string title) return;
                var hit = entries.FirstOrDefault(x => x.Title == title);
                win.Close();
                hit.Run?.Invoke();
            }
            box.TextChanged += (_, _) => Fill();
            box.PreviewKeyDown += (_, ev) =>
            {
                if (ev.Key == Key.Down && list.Items.Count > 0) { list.SelectedIndex = Math.Min(list.Items.Count - 1, list.SelectedIndex + 1); ev.Handled = true; }
                else if (ev.Key == Key.Up && list.Items.Count > 0) { list.SelectedIndex = Math.Max(0, list.SelectedIndex - 1); ev.Handled = true; }
                else if (ev.Key == Key.Enter) { Run(); ev.Handled = true; }
                else if (ev.Key == Key.Escape) { win.Close(); ev.Handled = true; }
            };
            list.MouseDoubleClick += (_, _) => Run();
            win.Deactivated += (_, _) => { try { win.Close(); } catch { } };
            win.Loaded += (_, _) => box.Focus();
            Fill();
            win.Show();
        }
    }
}
