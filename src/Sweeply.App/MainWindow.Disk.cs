using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.VisualBasic.FileIO;
using Sweeply.App.Helpers;
using Sweeply.App.Models;

namespace Sweeply.App
{
    /// <summary>Przegladarka wynikow analizy dysku: foldery i pliki, nawigacja, usuwanie do Kosza.</summary>
    public partial class MainWindow
    {
        private DiskIndex? _diskIndex;
        private string _diskCurrentPath = string.Empty;
        private List<DiskEntryItem> _diskEntries = new();
        private bool _diskNavBusy;
        private readonly Stack<string> _diskBack = new();
        private readonly Stack<string> _diskFwd = new();

        private void UpdateDiskNavButtons()
        {
            BtnDiskBack.IsEnabled = _diskBack.Count > 0;
            BtnDiskForward.IsEnabled = _diskFwd.Count > 0;
        }

        private void BtnDiskBack_Click(object sender, RoutedEventArgs e) => DiskGoBack();
        private void BtnDiskForward_Click(object sender, RoutedEventArgs e) => DiskGoForward();

        private bool DiskGoBack()
        {
            if (_diskIndex == null || _diskBack.Count == 0) return false;
            _diskFwd.Push(_diskCurrentPath);
            NavigateDisk(_diskBack.Pop(), record: false);
            UpdateDiskNavButtons();
            return true;
        }

        private bool DiskGoForward()
        {
            if (_diskIndex == null || _diskFwd.Count == 0) return false;
            _diskBack.Push(_diskCurrentPath);
            NavigateDisk(_diskFwd.Pop(), record: false);
            UpdateDiskNavButtons();
            return true;
        }

        private void NavigateDisk(string path, bool record = true)
        {
            if (_diskIndex == null || _diskNavBusy) return;
            _diskNavBusy = true;
            try
            {
                path = Services.DiskScannerService.NormalizePath(path);
                if (!Directory.Exists(path))
                {
                    TxtStatus.Text = "Folder nie istnieje (mógł zostać usunięty).";
                    return;
                }

                if (record && !string.IsNullOrEmpty(_diskCurrentPath) && !string.Equals(_diskCurrentPath, path, StringComparison.OrdinalIgnoreCase))
                {
                    _diskBack.Push(_diskCurrentPath);
                    _diskFwd.Clear();
                }
                else if (record && string.IsNullOrEmpty(_diskCurrentPath))
                {
                    _diskBack.Clear(); _diskFwd.Clear();
                }
                _diskCurrentPath = path;
                _diskEntries = _diskService.ListFolder(_diskIndex, path);
                foreach (var item in _diskEntries)
                    item.PropertyChanged += (_, ev) => { if (ev.PropertyName == nameof(DiskEntryItem.IsSelected)) UpdateDiskSelectionText(); };

                GridDiskEntries.ItemsSource = _diskEntries;
                TxtDiskPath.Text = path;
                TxtDiskPath.ToolTip = path;
                BtnDiskUp.IsEnabled = !string.Equals(path, _diskIndex.Root, StringComparison.OrdinalIgnoreCase);
                BtnDiskRefresh.IsEnabled = true;
                UpdateDiskSelectionText();
                UpdateDiskNavButtons();
            }
            finally
            {
                _diskNavBusy = false;
            }
        }

        private void UpdateDiskSelectionText()
        {
            var sel = _diskEntries.Where(x => x.IsSelected).ToList();
            TxtDiskSelection.Text = sel.Count == 0
                ? string.Empty
                : $"Zaznaczono: {sel.Count} ({FormatHelper.FormatBytes(sel.Sum(x => x.SizeBytes))})";
        }

        private void GridDiskEntries_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (GridDiskEntries.SelectedItem is DiskEntryItem item)
            {
                if (item.IsFolder) NavigateDisk(item.FullPath);
            }
        }

        private void GridDiskEntries_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == Key.Enter && GridDiskEntries.SelectedItem is DiskEntryItem item && item.IsFolder)
            {
                NavigateDisk(item.FullPath);
                e.Handled = true;
            }
            else if (e.Key == Key.Back)
            {
                BtnDiskUp_Click(sender, e);
                e.Handled = true;
            }
            else if (e.Key == Key.Left && (Keyboard.Modifiers & ModifierKeys.Alt) != 0 || e.SystemKey == Key.Left && (Keyboard.Modifiers & ModifierKeys.Alt) != 0)
            {
                DiskGoBack();
                e.Handled = true;
            }
            else if (e.Key == Key.Right && (Keyboard.Modifiers & ModifierKeys.Alt) != 0 || e.SystemKey == Key.Right && (Keyboard.Modifiers & ModifierKeys.Alt) != 0)
            {
                DiskGoForward();
                e.Handled = true;
            }
            else if (e.Key == Key.Space && GridDiskEntries.SelectedItems.Count > 0)
            {
                bool target = !((GridDiskEntries.SelectedItems[0] as DiskEntryItem)?.IsSelected ?? false);
                foreach (var it in GridDiskEntries.SelectedItems.OfType<DiskEntryItem>()) it.IsSelected = target;
                e.Handled = true;
            }
        }

        private void BtnDiskUp_Click(object sender, RoutedEventArgs e)
        {
            if (_diskIndex == null || string.IsNullOrEmpty(_diskCurrentPath)) return;
            if (string.Equals(_diskCurrentPath, _diskIndex.Root, StringComparison.OrdinalIgnoreCase)) return;
            string? parent = Path.GetDirectoryName(_diskCurrentPath);
            if (!string.IsNullOrEmpty(parent)) NavigateDisk(parent);
        }

        private void BtnDiskRefresh_Click(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrEmpty(_diskCurrentPath)) NavigateDisk(_diskCurrentPath);
        }

        private void ListTopFolders_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ListTopFolders.SelectedItem is TopFolderStatItem top)
            {
                NavigateDisk(top.FullPath);
                ListTopFolders.SelectedItem = null;
            }
        }

        private const long LargeDeleteBytes = 5L * 1024 * 1024 * 1024;

        /// <summary>Dodatkowe, ostrzejsze potwierdzenie przy usuwaniu dużych danych (od 5 GB) lub folderów głównych dysku.</summary>
        private bool ConfirmLargeDelete(List<DiskEntryItem> items, bool permanent)
        {
            long total = items.Sum(i => i.SizeBytes);
            var topLevel = items.Where(i => i.IsFolder && Path.GetDirectoryName(i.FullPath.TrimEnd('\\')) is { } d && d.Length <= 3).ToList();
            if (total < LargeDeleteBytes && topLevel.Count == 0) return true;

            string reason = total >= LargeDeleteBytes
                ? $"Usuwasz razem {FormatHelper.FormatBytes(total)} danych."
                : "Usuwasz folder z głównego poziomu dysku.";
            string names = string.Join("\n - ", items.OrderByDescending(i => i.SizeBytes).Take(6).Select(i => $"{i.FullPath} ({i.FormattedSize})"));
            var ask = Sweeply.App.Helpers.SweeplyMsg.Show(
                $"UWAGA: {reason}\n\n - {names}\n\n" + (permanent ? "To usunięcie jest TRWAŁE i nie da się go cofnąć." : "Elementy trafią do Kosza, ale przy tak dużym rozmiarze Windows może je usunąć od razu.") + "\n\nNa pewno kontynuować?",
                "Duże usuwanie - potwierdź jeszcze raz", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            return ask == MessageBoxResult.Yes;
        }

        // ---------- menu prawego klawisza ----------

        private void GridDiskEntries_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            var row = FindVisualParent<DataGridRow>(e.OriginalSource as DependencyObject);
            if (row == null) { GridDiskEntries.ContextMenu = null; return; }
            if (!row.IsSelected)
            {
                GridDiskEntries.SelectedItems.Clear();
                row.IsSelected = true;
            }
            GridDiskEntries.ContextMenu = BuildDiskContextMenu();
        }

        private static T? FindVisualParent<T>(DependencyObject? child) where T : DependencyObject
        {
            while (child != null)
            {
                if (child is T t) return t;
                child = System.Windows.Media.VisualTreeHelper.GetParent(child);
            }
            return null;
        }

        private System.Windows.Controls.ContextMenu BuildDiskContextMenu()
        {
            var items = GridDiskEntries.SelectedItems.OfType<DiskEntryItem>().ToList();
            var menu = new System.Windows.Controls.ContextMenu();

            System.Windows.Controls.MenuItem Add(string header, Action action, bool enabled = true)
            {
                var mi = new System.Windows.Controls.MenuItem { Header = header, IsEnabled = enabled };
                mi.Click += (_, _) => action();
                menu.Items.Add(mi);
                return mi;
            }

            bool single = items.Count == 1;
            Add("Otwórz folder", () => NavigateDisk(items[0].FullPath), single && items[0].IsFolder);
            Add("Kopiuj ścieżkę", () => { try { System.Windows.Clipboard.SetText(string.Join(Environment.NewLine, items.Select(i => i.FullPath))); TxtStatus.Text = "Skopiowano ścieżkę do schowka."; } catch { } }, items.Count > 0);
            Add("Kopiuj nazwę", () => { try { System.Windows.Clipboard.SetText(string.Join(Environment.NewLine, items.Select(i => i.Name))); TxtStatus.Text = "Skopiowano nazwę do schowka."; } catch { } }, items.Count > 0);
            menu.Items.Add(new System.Windows.Controls.Separator());
            Add("Zaznacz / odznacz", () => { bool target = !items.All(i => i.IsSelected); foreach (var i in items) i.IsSelected = target; }, items.Count > 0);
            Add("Zaznacz wszystko", () => { foreach (var i in _diskEntries) i.IsSelected = true; });
            Add("Odznacz wszystko", () => { foreach (var i in _diskEntries) i.IsSelected = false; });
            menu.Items.Add(new System.Windows.Controls.Separator());
            Add("Przenieś do Kosza", () => { MarkSelected(items); BtnDiskDelete_Click(this, new RoutedEventArgs()); }, items.Count > 0);
            Add("Usuń trwale…", () => { _ = DeleteDiskItemsPermanentlyAsync(items); }, items.Count > 0);
            return menu;
        }

        private void MarkSelected(List<DiskEntryItem> items)
        {
            foreach (var i in _diskEntries) i.IsSelected = false;
            foreach (var i in items) i.IsSelected = true;
        }

        private async Task DeleteDiskItemsPermanentlyAsync(List<DiskEntryItem> items)
        {
            if (_diskIndex == null || items.Count == 0) return;
            var protectedItems = items.Where(s => Services.DiskScannerService.IsProtectedPath(s.FullPath)).ToList();
            if (protectedItems.Count > 0)
            {
                Sweeply.App.Helpers.SweeplyMsg.Show("Te elementy są chronione i nie zostaną usunięte:\n - " + string.Join("\n - ", protectedItems.Take(8).Select(p => p.FullPath)), "Chroniona lokalizacja", MessageBoxButton.OK, MessageBoxImage.Warning);
                items = items.Except(protectedItems).ToList();
                if (items.Count == 0) return;
            }
            long total = items.Sum(s => s.SizeBytes);
            var ask = Sweeply.App.Helpers.SweeplyMsg.Show(
                $"Usunąć TRWALE {items.Count} elementów ({FormatHelper.FormatBytes(total)})?\n\nNie będzie można ich odzyskać z Kosza.",
                "Usuwanie trwałe", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (ask != MessageBoxResult.Yes) return;
            if (!ConfirmLargeDelete(items, permanent: true)) return;

            SetBusy(true, "Usuwanie...");
            int ok = 0; long freed = 0; var failed = new List<string>(); var idx = _diskIndex;
            await Task.Run(() =>
            {
                foreach (var item in items)
                {
                    try
                    {
                        if (item.IsFolder) Directory.Delete(item.FullPath, true); else File.Delete(item.FullPath);
                        ok++; freed += item.SizeBytes;
                        _diskService.ApplyRemoval(idx, item.FullPath, item.SizeBytes, item.FileCount);
                    }
                    catch (Exception ex) { failed.Add($"{item.Name}: {ex.Message}"); }
                }
            });
            ListTopFolders.ItemsSource = _diskService.GetTopFolders(idx, 10);
            NavigateDisk(_diskCurrentPath);
            string msg = $"Usunięto trwale: {ok} elementów, zwolniono około {FormatHelper.FormatBytes(freed)}.";
            if (failed.Count > 0) msg += $" Błędy: {failed.Count}.";
            SetBusy(false, msg);
            RecordActionLog("Analiza dysku", "Usunięcie trwałe", msg);
            if (failed.Count > 0)
                Sweeply.App.Helpers.SweeplyMsg.Show(string.Join("\n", failed.Take(10)), "Nie wszystko udało się usunąć", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private async void BtnDiskDelete_Click(object sender, RoutedEventArgs e)
        {
            var selected = _diskEntries.Where(x => x.IsSelected).ToList();
            if (selected.Count == 0)
            {
                // fallback: zaznaczone wiersze w siatce
                selected = GridDiskEntries.SelectedItems.OfType<DiskEntryItem>().ToList();
            }
            if (selected.Count == 0 || _diskIndex == null)
            {
                TxtStatus.Text = "Zaznacz pliki lub foldery (pole wyboru z lewej) do przeniesienia do Kosza.";
                return;
            }

            var protectedItems = selected.Where(s => Services.DiskScannerService.IsProtectedPath(s.FullPath)).ToList();
            if (protectedItems.Count > 0)
            {
                Sweeply.App.Helpers.SweeplyMsg.Show(
                    "Te elementy sa chronione i nie zostaną usunięte:\n - " + string.Join("\n - ", protectedItems.Take(8).Select(p => p.FullPath)),
                    "Chroniona lokalizacja", MessageBoxButton.OK, MessageBoxImage.Warning);
                selected = selected.Except(protectedItems).ToList();
                if (selected.Count == 0) return;
            }

            long total = selected.Sum(s => s.SizeBytes);
            string list = string.Join("\n - ", selected.Take(10).Select(s => $"{s.Name} ({s.FormattedSize})"));
            if (selected.Count > 10) list += $"\n ... i {selected.Count - 10} więcej";

            var ask = Sweeply.App.Helpers.SweeplyMsg.Show(
                $"Przenieść do Kosza {selected.Count} elementów ({FormatHelper.FormatBytes(total)})?\n\n - {list}\n\nMozesz je odzyskać z Kosza Windows.",
                "Czyszczenie dysku", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (ask != MessageBoxResult.Yes) return;
            if (!ConfirmLargeDelete(selected, permanent: false)) return;

            BtnDiskDelete.IsEnabled = false;
            SetBusy(true, "Przenoszenie do Kosza...");
            int ok = 0;
            long freed = 0;
            var failed = new List<string>();
            var idx = _diskIndex;

            await Task.Run(() =>
            {
                foreach (var item in selected)
                {
                    try
                    {
                        if (item.IsFolder)
                            FileSystem.DeleteDirectory(item.FullPath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin, UICancelOption.DoNothing);
                        else
                            FileSystem.DeleteFile(item.FullPath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin, UICancelOption.DoNothing);

                        ok++;
                        freed += item.SizeBytes;
                        _diskService.ApplyRemoval(idx, item.FullPath, item.SizeBytes, item.FileCount);
                    }
                    catch (Exception ex)
                    {
                        failed.Add($"{item.Name}: {ex.Message}");
                    }
                }
            });

            BtnDiskDelete.IsEnabled = true;
            ListTopFolders.ItemsSource = _diskService.GetTopFolders(idx, 10);
            NavigateDisk(_diskCurrentPath);

            string msg = $"Przeniesiono do Kosza: {ok} elementów, zwolniono około {FormatHelper.FormatBytes(freed)}.";
            if (failed.Count > 0) msg += $" Błędy: {failed.Count}.";
            SetBusy(false, msg);
            RecordActionLog("Analiza dysku", "Kosz", msg);
            if (failed.Count > 0)
                Sweeply.App.Helpers.SweeplyMsg.Show(string.Join("\n", failed.Take(10)), "Nie wszystko udało się usunąć", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
