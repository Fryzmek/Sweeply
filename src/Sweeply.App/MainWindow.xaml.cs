using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;
using Sweeply.App.Helpers;
using Sweeply.App.Models;
using Sweeply.App.Services;

namespace Sweeply.App
{
    public partial class MainWindow : Window
    {
        private readonly LicenseService _licenseService = new();
        private readonly DiskScannerService _diskService = new();
        private readonly SystemCleanerService _cleanerService = new();
        private readonly StartupAndAppsService _startupAppsService = new();
        private readonly DuplicateFinderService _duplicateService = new();
        private readonly RegistryCleanerService _registryService = new();
        private readonly SettingsAndThemeService _settingsService = new();

        private AppSettingsModel _settings = new();
        private readonly List<ActionLogEntry> _actionLogs = new();
        private readonly System.Collections.ObjectModel.ObservableCollection<string> _excludedObservable = new();
        private CancellationTokenSource? _diskCts;
        private List<InstalledProgramItem> _allPrograms = new();
        private List<StartupEntryItem> _startupItems = new();

        private readonly List<string> _navHistory = new() { "Home" };
        private int _historyIndex = 0;
        private string _currentViewTag = "Home";

        private NotifyIcon? _trayIcon;
        private DispatcherTimer? _autoSyncTimer;
        private bool _isSyncing;
        private bool _suppressScheduleSave;

        public MainWindow()
        {
            _settings = _settingsService.LoadSettings();
            _settingsService.ApplySimpleLook(_settings.SimpleLook);
            InitializeComponent();
            _settingsService.ApplyTheme(_settings.ThemeMode);
            Loaded += MainWindow_Loaded;
            Closing += MainWindow_Closing;
            PreviewKeyDown += MainWindow_PreviewKeyDown7;
        }

        private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                SetupTrayIcon();
                LoadSettingsToUi();
                if (_settings.SimpleLook) ApplySimpleLookToWindow();
                LoadDrives();
                RefreshRegistryBackupsList();
                LoadPersistedLogs();
                SelectLanguageInUi(_settings.LanguageCode);
                ApplyLanguage(_settings.LanguageCode);
                TxtDupesFolder.Text = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

                RefreshLicenseUi();
                UpdateNavHighlight(_currentViewTag);
                RefreshHomeDashboard();
                StartLicenseWatch();
                DecideStartupAccess();
                await SyncLicenseAndCheckAutoCleanAsync();
                _ = RunStartupExtrasAsync();
            }
            catch (Exception ex)
            {
                Sweeply.App.Helpers.SweeplyMsg.Show(
                    ex.ToString(),
                    "Sweeply - błąd inicjalizacji",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }

            _autoSyncTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
            _autoSyncTimer.Tick += async (_, _) =>
            {
                if (_isSyncing) return;
                _isSyncing = true;
                try
                {
                    _licenseService.TouchClock();
                    HandleLicenseRefreshResult(await _licenseService.RefreshInBackgroundAsync());
                    if (_currentViewTag == "Startup")
                        await RefreshStartupListInternalAsync();
                    if (_currentViewTag == "Home")
                        RefreshHomeDashboard();
                }
                finally
                {
                    _isSyncing = false;
                }
            };
            _autoSyncTimer.Start();
        }

        private static System.Drawing.Icon LoadAppTrayIcon()
        {
            try
            {
                var streamInfo = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/app.ico"));
                if (streamInfo != null)
                {
                    using var stream = streamInfo.Stream;
                    return new System.Drawing.Icon(stream);
                }
            }
            catch { }
            return System.Drawing.SystemIcons.Application;
        }

        private void SetupTrayIcon()
        {
            _trayIcon = new NotifyIcon
            {
                Icon = LoadAppTrayIcon(),
                Text = "Sweeply",
                Visible = true
            };
            _trayIcon.DoubleClick += (_, _) => RestoreFromTray();

            var menu = Sweeply.App.Helpers.SweeplyMenuRenderer.Create();
            var openItem = new ToolStripMenuItem("Otwórz Sweeply", null, (_, _) => RestoreFromTray())
            {
                ForeColor = System.Drawing.Color.FromArgb(0xEE, 0xF3, 0xFA),
                Padding = new System.Windows.Forms.Padding(6, 6, 6, 6)
            };
            var closeItem = new ToolStripMenuItem("Zamknij całkowicie", null, (_, _) =>
            {
                _settings.MinimizeToTray = false;
                Close();
            })
            {
                ForeColor = System.Drawing.Color.FromArgb(0xF2, 0x6D, 0x78),
                Padding = new System.Windows.Forms.Padding(6, 6, 6, 6)
            };
            menu.Items.Add(openItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(closeItem);
            _trayIcon.ContextMenuStrip = menu;
        }

        private void RestoreFromTray()
        {
            Show();
            WindowState = WindowState.Normal;
            Activate();
        }

        private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_settings.MinimizeToTray)
            {
                e.Cancel = true;
                Hide();
                TxtStatus.Text = "Zminimalizowano do zasobnika systemowego (tray).";
                return;
            }

            _autoSyncTimer?.Stop();
            _batTray?.Dispose();
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
            }
        }

        private void LoadPersistedLogs()
        {
            _actionLogs.Clear();
            if (_settings.PersistedLogs != null && _settings.PersistedLogs.Count > 0)
            {
                _actionLogs.AddRange(_settings.PersistedLogs.Take(200));
            }
            RefreshActionLogsListBox();
        }

        private void RefreshActionLogsListBox()
        {
            if (LstActionLogs != null)
            {
                LstActionLogs.ItemsSource = null;
                LstActionLogs.ItemsSource = _actionLogs
                    .OrderByDescending(x => x.TimestampUtc)
                    .Select(Sweeply.App.Models.LogRow.From)
                    .ToList();
            }
        }

        private void RecordActionLog(string module, string action, string details)
        {
            var entry = new ActionLogEntry
            {
                TimestampUtc = DateTime.UtcNow,
                Module = module,
                Action = action,
                Details = details
            };
            _actionLogs.Insert(0, entry);
            if (_actionLogs.Count > 200)
                _actionLogs.RemoveRange(200, _actionLogs.Count - 200);

            _settings.PersistedLogs = _actionLogs.Take(200).ToList();
            _settingsService.SaveSettings(_settings);
            RefreshActionLogsListBox();
        }

        private void ClearPersistedLogsAfterExport()
        {
            _actionLogs.Clear();
            _settings.PersistedLogs = new List<ActionLogEntry>();
            _settingsService.SaveSettings(_settings);
            RefreshActionLogsListBox();
        }

        private void LoadSettingsToUi()
        {
            _suppressScheduleSave = true;
            ChkMinimizeToTray.IsChecked = _settings.MinimizeToTray;
            ChkRunOnStartup.IsChecked = _settings.RunOnWindowsStartup;
            ChkConfirmDelete.IsChecked = _settings.ConfirmBeforeDelete;
            ChkSimpleLook.IsChecked = _settings.SimpleLook;

            foreach (ComboBoxItem item in CmbThemeMode.Items)
            {
                if (item.Tag?.ToString() == _settings.ThemeMode)
                {
                    CmbThemeMode.SelectedItem = item;
                    break;
                }
            }
            if (CmbThemeMode.SelectedItem == null && CmbThemeMode.Items.Count > 0)
                CmbThemeMode.SelectedIndex = 1;

            foreach (ComboBoxItem item in CmbAutoCleanSchedule.Items)
            {
                if (item.Tag?.ToString() == _settings.AutoCleanSchedule)
                {
                    CmbAutoCleanSchedule.SelectedItem = item;
                    break;
                }
            }
            if (CmbAutoCleanSchedule.SelectedItem == null && CmbAutoCleanSchedule.Items.Count > 0)
                CmbAutoCleanSchedule.SelectedIndex = 0;

            _loadingAutoRegistry = true;
            foreach (ComboBoxItem item in CmbAutoRegistry.Items)
                if (item.Tag?.ToString() == _settings.AutoRegistrySchedule) CmbAutoRegistry.SelectedItem = item;
            if (CmbAutoRegistry.SelectedItem == null) CmbAutoRegistry.SelectedIndex = 0;
            _loadingAutoRegistry = false;

            _excludedObservable.Clear();
            foreach (var ex in _settings.ExcludedPaths ?? new List<string>())
                _excludedObservable.Add(ex);
            LstExcludedPaths.ItemsSource = _excludedObservable;
            UpdateExclusionsSummary();

            _suppressScheduleSave = false;
        }

        private void UpdateExclusionsSummary()
        {
            int cnt = _excludedObservable.Count;
            if (TxtJunkExcludedInfo != null)
                TxtJunkExcludedInfo.Text = $"Wykluczenia: {cnt} {(cnt == 1 ? "ścieżka" : "ścieżek")}";
        }

        private bool _loadingAutoRegistry;

        private void CmbAutoRegistry_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loadingAutoRegistry || CmbAutoRegistry.SelectedItem is not ComboBoxItem item) return;
            _settings.AutoRegistrySchedule = item.Tag?.ToString() ?? "Off";
            _settingsService.SaveSettings(_settings);
        }

        /// <summary>Cicha, okresowa optymalizacja rejestru z kopią .reg (tylko gdy użytkownik ją włączył).</summary>
        private async System.Threading.Tasks.Task RunAutoRegistryIfDueAsync()
        {
            try
            {
                string schedule = _settings.AutoRegistrySchedule;
                if (schedule == "Off" || !_licenseService.HasFeature("REGISTRY")) return;
                double days = schedule == "Monthly" ? 30 : 7;
                if (_settings.LastAutoRegistryUtc != DateTime.MinValue && (DateTime.UtcNow - _settings.LastAutoRegistryUtc).TotalDays < days) return;

                var issues = await _registryService.ScanRegistryIssuesAsync();
                int fixedCount = 0;
                if (issues.Count > 0)
                {
                    var (count, _) = await _registryService.FixSelectedWithBackupAsync(issues);
                    fixedCount = count;
                    RefreshRegistryBackupsList();
                }
                _settings.LastAutoRegistryUtc = DateTime.UtcNow;
                _settingsService.SaveSettings(_settings);
                RecordActionLog("Rejestr", "Auto-optymalizacja", $"Naprawiono {fixedCount} wpisów (kopia .reg zapisana).");
            }
            catch { }
        }

        private async System.Threading.Tasks.Task SyncLicenseAndCheckAutoCleanAsync()
        {
            HandleLicenseRefreshResult(await _licenseService.RefreshInBackgroundAsync());
            _ = RunAutoRegistryIfDueAsync();

            if (_cleanerService.IsAutoCleanDue(_settings.AutoCleanSchedule, _settings.LastAutoCleanUtc))
            {
                SetBusy(true, "Automatyczne czyszczenie plików tymczasowych...");
                var items = await _cleanerService.AnalyzeSystemAndBrowsersAsync(_settings.ExcludedPaths);
                if (items.Count > 0)
                {
                    var (freed, count) = await _cleanerService.CleanSelectedAsync(items, _settings.ExcludedPaths);
                RecordActionLog("Czyszczenie plików", "Usunięcie", $"Usunięto {count} plików, zwolniono {FormatHelper.FormatBytes(freed)}");
                AddFreed(freed);
                    _settings.LastAutoCleanUtc = DateTime.UtcNow;
                    _settingsService.SaveSettings(_settings);
                    SetBusy(false, $"Auto-czyszczenie zakończone: usunięto {count} plików ({FormatHelper.FormatBytes(freed)}).");
                }
                else
                {
                    _settings.LastAutoCleanUtc = DateTime.UtcNow;
                    _settingsService.SaveSettings(_settings);
                    SetBusy(false, "Auto-czyszczenie: brak plików do usunięcia.");
                }
            }
        }

        private void RefreshLicenseUi()
        {
            if (BtnNavAdminPanel != null)
                BtnNavAdminPanel.Visibility = _licenseService.IsAdminKeyActive() ? Visibility.Visible : Visibility.Collapsed;

            var lic = _licenseService.CurrentLicense;
            bool active = _licenseService.IsLicenseActiveNow();
            string masked = LicenseService.MaskKey(lic?.LicenseKey);

            if (!_licenseChangeMode && TxtLicenseKey != null && !string.IsNullOrWhiteSpace(masked) && string.IsNullOrWhiteSpace(TxtLicenseKey.Text))
            {
                TxtLicenseKey.Text = masked;
            }

            if (active && lic != null)
            {
                string validUntil = lic.IsPermanent
                    ? "Bezterminowo (Permanentna)"
                    : $"Ważna do: {lic.ExpiresAtUtc.ToLocalTime():yyyy-MM-dd HH:mm}";

                PlanBadgeText.Text = $"PLUS · {lic.PlanName}";
                PlanBadgeText.Foreground = (System.Windows.Media.Brush)FindResource("SuccessBrush");

                TxtLicensePlanTitle.Text = $"SWEEPLY PLUS · {lic.PlanName} · AKTYWNA";
                TxtLicenseExpiryDate.Text = validUntil;

                // gdy licencja działa, nie pokazujemy pola z kluczem - tylko edycję i przycisk zmiany
                PanelLicenseEntry.Visibility = _licenseChangeMode ? Visibility.Visible : Visibility.Collapsed;
                BtnLicenseChangeActive.Visibility = _licenseChangeMode ? Visibility.Collapsed : Visibility.Visible;
                BtnChangeLicense.Visibility = Visibility.Collapsed;
                TxtLicenseDetails.Text = "Licencja jest aktywna i przypisana do tego komputera. " + _licenseService.GetStatus().Message;
            }
            else
            {
                PlanBadgeText.Text = "EDYCJA PODSTAWOWA";
                PlanBadgeText.Foreground = (System.Windows.Media.Brush)FindResource("AccentGold");

                TxtLicensePlanTitle.Text = "EDYCJA PODSTAWOWA";
                TxtLicenseExpiryDate.Text = "Brak aktywnej licencji";

                PanelLicenseEntry.Visibility = Visibility.Visible;
                BtnLicenseChangeActive.Visibility = Visibility.Collapsed;
                bool hasSavedKey = !string.IsNullOrWhiteSpace(masked);
                // bez klucza jest tylko „Aktywuj klucz”; „Zmień klucz” pojawia się dopiero, gdy jakiś klucz jest zapisany
                BtnChangeLicense.Visibility = hasSavedKey && !_licenseChangeMode ? Visibility.Visible : Visibility.Collapsed;
                TxtLicenseDetails.Text = hasSavedKey ? _licenseService.GetStatus().Message : string.Empty;
            }

            BtnCancelLicenseChange.Visibility = _licenseChangeMode ? Visibility.Visible : Visibility.Collapsed;
            // ustawienia serwera licencji widzi tylko administrator
            PanelServerSettings.Visibility = _licenseService.IsAdminKeyActive() ? Visibility.Visible : Visibility.Collapsed;
            LoadServerUrlUi();
            UpdateAccessUi();
        }

        private void LoadDrives()
        {
            var drives = _diskService.GetReadyDrives();
            CmbDrives.ItemsSource = drives;
            if (drives.Count > 0)
                CmbDrives.SelectedIndex = 0;
        }

        private void CmbDrives_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (CmbDrives.SelectedItem is DiskDriveInfoItem drv)
            {
                TxtDriveParams.Text = $"System plików: {drv.DriveFormat} | Pojemność: {drv.TotalFormatted} | Zajęte: {drv.UsedFormatted} | Wolne: {drv.FreeFormatted}";
                double used = Math.Clamp(drv.UsedPercent, 0, 100);
                TxtDriveUsagePercent.Text = $"{used:0.0}% zajęte";
                ColDriveUsedWidth.Width = new GridLength(used, GridUnitType.Star);
                ColDriveFreeWidth.Width = new GridLength(Math.Max(0, 100.0 - used), GridUnitType.Star);
            }
            else if (CmbDrives.SelectedItem is string folder)
            {
                TxtDriveParams.Text = $"Wybrano folder: {folder}";
                TxtDriveUsagePercent.Text = "-";
                ColDriveUsedWidth.Width = new GridLength(0, GridUnitType.Star);
                ColDriveFreeWidth.Width = new GridLength(1, GridUnitType.Star);
            }
        }

        private void SetBusy(bool busy, string message)
        {
            TxtStatus.Text = message;
            if (busy)
            {
                PulseBarTrack.Visibility = Visibility.Visible;
                var anim = new DoubleAnimation
                {
                    From = -80,
                    To = 220,
                    Duration = TimeSpan.FromMilliseconds(950),
                    RepeatBehavior = RepeatBehavior.Forever,
                    AutoReverse = false
                };
                PulseBarTranslate.BeginAnimation(TranslateTransform.XProperty, anim);
            }
            else
            {
                PulseBarTranslate.BeginAnimation(TranslateTransform.XProperty, null);
                PulseBarTrack.Visibility = Visibility.Collapsed;
            }
        }

        private void Window_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.XButton1 == MouseButtonState.Pressed)
            {
                if (!(_currentViewTag == "Disk" && DiskGoBack())) NavigateHistory(-1);
                e.Handled = true;
            }
            else if (e.XButton2 == MouseButtonState.Pressed)
            {
                if (!(_currentViewTag == "Disk" && DiskGoForward())) NavigateHistory(1);
                e.Handled = true;
            }
        }

        private void TopBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                ToggleMaximize();
                return;
            }
            if (e.LeftButton == MouseButtonState.Pressed)
                DragMove();
        }

        private void BtnMinimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

        private void BtnMaximize_Click(object sender, RoutedEventArgs e) => ToggleMaximize();

        private void ToggleMaximize()
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();

        private void BtnHistoryBack_Click(object sender, RoutedEventArgs e) => NavigateHistory(-1);

        private void BtnHistoryForward_Click(object sender, RoutedEventArgs e) => NavigateHistory(1);

        private void NavigateHistory(int delta)
        {
            int nextIdx = _historyIndex + delta;
            if (nextIdx < 0 || nextIdx >= _navHistory.Count) return;
            _historyIndex = nextIdx;
            SwitchToView(_navHistory[_historyIndex], recordHistory: false);
        }

        private void NavButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not System.Windows.Controls.Button btn || btn.Tag is not string target) return;
            SwitchToView(target, recordHistory: true);
        }

        private void SwitchToView(string target, bool recordHistory)
        {
            // ponowne kliknięcie „Narzędzia systemowe”, gdy jest otwarte jakieś narzędzie, wraca do listy narzędzi
            if (target == "Tools" && _currentViewTag == "Tools" && !string.IsNullOrEmpty(_activeTool) && !_toolBusy)
            {
                ShowToolsHome();
                return;
            }

            if (IsProModule(target) && _accessMode != AccessMode.Pro)
            {
                ShowUnlockModal(GetModuleTitle(target), $"{GetModuleTitle(target)} jest dostępny w Sweeply Plus. Aktywuj klucz w zakładce Licencja i aktywacja albo kup Plus na stronie Sweeply.");
                return;
            }

            if (target == "Battery" && !_licenseService.IsLicenseActiveNow())
            {
                ShowUnlockModal("Baterie urządzeń", "Baterie urządzeń wymaga aktywnej licencji Sweeply Plus.");
                return;
            }

            if (target == "AdminPanel" && !_licenseService.IsAdminKeyActive())
            {
                ShowUnlockModal("Panel admina", "Panel zarządzania licencjami wymaga aktywnego klucza administratora.");
                return;
            }

            if (target == "Dupes" && !_licenseService.HasFeature("DUPES"))
            {
                ShowUnlockModal("Wyszukiwarka duplikatów", "Wyszukiwanie identycznych plików po sumie SHA-256 wymaga aktywnego klucza.");
                return;
            }
            if (target == "Registry" && !_licenseService.HasFeature("REGISTRY"))
            {
                ShowUnlockModal("Optymalizacja rejestru", "Skanowanie i czyszczenie wpisów rejestru z kopia zapasowa wymaga aktywnego klucza.");
                return;
            }
            if (target == "Drivers" && !_licenseService.HasFeature("DRIVERS"))
            {
                ShowUnlockModal("Sprzęt i sterowniki", "Szczegółowa diagnostyka podzespołów i sterowników wymaga aktywnego klucza.");
                return;
            }

            if (recordHistory && _currentViewTag != target)
            {
                if (_historyIndex < _navHistory.Count - 1)
                    _navHistory.RemoveRange(_historyIndex + 1, _navHistory.Count - _historyIndex - 1);
                _navHistory.Add(target);
                _historyIndex = _navHistory.Count - 1;
            }

            _currentViewTag = target;
            UpdateNavHighlight(target);
            TxtActiveModuleTitle.Text = GetModuleTitle(target);

            var map = new Dictionary<string, Grid>
            {
                ["Home"] = ViewHome,
                ["Disk"] = ViewDisk,
                ["Clean"] = ViewClean,
                ["Startup"] = ViewStartup,
                ["Apps"] = ViewApps,
                ["Dupes"] = ViewDupes,
                ["Registry"] = ViewRegistry,
                ["Drivers"] = ViewDrivers,
                ["Tools"] = ViewTools,
                ["Battery"] = ViewBattery,
                ["Settings"] = ViewSettings,
                ["License"] = ViewLicense,
                ["AdminPanel"] = ViewAdminPanel
            };

            foreach (var kv in map)
            {
                if (kv.Key == target)
                {
                    kv.Value.Visibility = Visibility.Visible;
                    AnimateGridIn(kv.Value);
                }
                else
                {
                    kv.Value.Visibility = Visibility.Collapsed;
                    kv.Value.Opacity = 0;
                }
            }

            if (target == "Home")
                RefreshHomeDashboard();
            if (target == "Battery")
                _ = RefreshBatteryAsync(false);
            if (target == "Startup")
                _ = RefreshStartupListInternalAsync();
            if (target == "Apps" && GridApps.ItemsSource == null)
                _ = RefreshAppsListInternalAsync();
        }

        private static string GetModuleTitle(string tag) => tag switch
        {
            "Home" => "Start",
            "Disk" => "Analiza dysku",
            "Clean" => "Czyszczenie plików",
            "Startup" => "Autostart",
            "Apps" => "Programy i gry",
            "Dupes" => "Duplikaty plików",
            "Registry" => "Optymalizacja rejestru",
            "Drivers" => "Sprzęt i sterowniki",
            "Tools" => "Narzędzia systemowe",
            "Battery" => "Baterie urządzeń",
            "Settings" => "Ustawienia",
            "License" => "Licencja i aktywacja",
            _ => "Sweeply"
        };

        private static void AnimateGridIn(Grid grid)
        {
            if ((System.Windows.Application.Current.MainWindow as MainWindow)?._settings.SimpleLook == true)
            {
                grid.Opacity = 1;
                return;
            }
            grid.Opacity = 0;
            if (grid.RenderTransform is not TranslateTransform tt)
            {
                tt = new TranslateTransform(0, 12);
                grid.RenderTransform = tt;
            }
            tt.Y = 12;

            var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(210))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            var slide = new DoubleAnimation(12, 0, TimeSpan.FromMilliseconds(210))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };

            grid.BeginAnimation(UIElement.OpacityProperty, fade);
            tt.BeginAnimation(TranslateTransform.YProperty, slide);
        }

        private void ShowUnlockModal(string title, string description)
        {
            TxtModalTitle.Text = title;
            TxtModalDesc.Text = description;
            UnlockModalOverlay.Visibility = Visibility.Visible;
            if (_settings.SimpleLook) { UnlockModalOverlay.Opacity = 1; return; }

            UnlockModalOverlay.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(170)));
            if (UnlockModalCard.RenderTransform is ScaleTransform st)
            {
                st.ScaleX = 0.92;
                st.ScaleY = 0.92;
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.92, 1.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
                st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.92, 1.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
            }
        }

        private void HideUnlockModal()
        {
            if (_settings.SimpleLook) { UnlockModalOverlay.Visibility = Visibility.Collapsed; return; }
            var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(140));
            fade.Completed += (_, _) => UnlockModalOverlay.Visibility = Visibility.Collapsed;
            UnlockModalOverlay.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        private void UnlockModalOverlay_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.Source == UnlockModalOverlay)
                HideUnlockModal();
        }

        private void BtnCloseModal_Click(object sender, RoutedEventArgs e) => HideUnlockModal();

        private void BtnGoToLicenseFromModal_Click(object sender, RoutedEventArgs e)
        {
            HideUnlockModal();
            SwitchToView("License", recordHistory: true);
        }

        private void BtnBrowseDiskFolder_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFolderDialog { Title = "Wybierz folder do analizy" };
            if (dialog.ShowDialog() == true)
            {
                var current = CmbDrives.ItemsSource as List<DiskDriveInfoItem> ?? new List<DiskDriveInfoItem>();
                current.Add(new DiskDriveInfoItem
                {
                    DriveName = dialog.FolderName,
                    VolumeLabel = "Folder",
                    DriveFormat = "DIR",
                    TotalFormatted = "-",
                    FreeFormatted = "-",
                    UsedFormatted = "-",
                    UsedPercent = 0,
                    DisplayText = $"Folder: {dialog.FolderName}"
                });
                CmbDrives.ItemsSource = null;
                CmbDrives.ItemsSource = current;
                CmbDrives.SelectedIndex = current.Count - 1;
            }
        }

        private async void BtnScanDisk_Click(object sender, RoutedEventArgs e)
        {
            string? path = CmbDrives.SelectedItem is DiskDriveInfoItem drv ? drv.DriveName : CmbDrives.SelectedItem?.ToString();
            if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return;

            _diskCts?.Dispose();
            _diskCts = new CancellationTokenSource();
            BtnScanDisk.IsEnabled = false;
            BtnCancelDisk.IsEnabled = true;
            SetBusy(true, $"Skanowanie: {path}...");
            var watch = Stopwatch.StartNew();

            try
            {
                var progress = new Progress<string>(msg => TxtStatus.Text = msg);
                var index = await _diskService.BuildIndexAsync(path, progress, _diskCts.Token);
                _diskIndex = index;
                _diskBack.Clear(); _diskFwd.Clear(); _diskCurrentPath = string.Empty;
                ListTopFolders.ItemsSource = _diskService.GetTopFolders(index, 10);
                NavigateDisk(index.Root);
                watch.Stop();
                SetBusy(false, $"Zakończono skanowanie {path} w {watch.Elapsed.TotalSeconds:0.0} s. Rozmiar: {FormatHelper.FormatBytes(index.TotalSize)} | Foldery: {index.TotalFolders} | Pliki: {index.TotalFiles}");
                RecordActionLog("Analiza dysku", "Skanowanie", $"{path} ({FormatHelper.FormatBytes(index.TotalSize)}, {index.TotalFiles} plików, {watch.Elapsed.TotalSeconds:0.0} s)");
            }
            catch (OperationCanceledException)
            {
                SetBusy(false, "Skanowanie zatrzymane.");
            }
            catch (Exception ex)
            {
                SetBusy(false, $"Błąd skanowania: {ex.Message}");
            }
            finally
            {
                BtnScanDisk.IsEnabled = true;
                BtnCancelDisk.IsEnabled = false;
            }
        }

        private void BtnCancelDisk_Click(object sender, RoutedEventArgs e) => _diskCts?.Cancel();

        private void CmbAutoCleanSchedule_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressScheduleSave || CmbAutoCleanSchedule.SelectedItem is not ComboBoxItem item) return;
            string tag = item.Tag?.ToString() ?? "Off";
            _settings.AutoCleanSchedule = tag;
            _settingsService.SaveSettings(_settings);
            TxtStatus.Text = $"Ustawiono harmonogram auto-czyszczenia: {item.Content}";
        }

        private async void BtnAnalyzeJunk_Click(object sender, RoutedEventArgs e)
        {
            BtnAnalyzeJunk.IsEnabled = false;
            SetBusy(true, "Analizowanie plików tymczasowych...");
            try
            {
                var items = await _cleanerService.AnalyzeSystemAndBrowsersAsync(_settings.ExcludedPaths);
                GridJunk.ItemsSource = items;
                long total = items.Sum(i => i.SizeBytes);
                TxtJunkSummary.Text = $"Do zwolnienia: {FormatHelper.FormatBytes(total)}";
                BtnRunClean.IsEnabled = items.Count > 0;
                SetBusy(false, "Analiza zakończona.");
            }
            finally
            {
                BtnAnalyzeJunk.IsEnabled = true;
            }
        }

        private async void BtnRunClean_Click(object sender, RoutedEventArgs e)
        {
            if (GridJunk.ItemsSource is not List<JunkCleanItem> items) return;

            if (_settings.ConfirmBeforeDelete)
            {
                var confirm = Sweeply.App.Helpers.SweeplyMsg.Show("Czy na pewno chcesz trwale usunąć zaznaczone pliki?", "Potwierdzenie", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (confirm != MessageBoxResult.Yes) return;
            }

            BtnRunClean.IsEnabled = false;
            SetBusy(true, "Czyszczenie wybranych lokalizacji...");
            try
            {
                var (freed, count) = await _cleanerService.CleanSelectedAsync(items, _settings.ExcludedPaths);
                RecordActionLog("Czyszczenie plików", "Usunięcie", $"Usunięto {count} plików, zwolniono {FormatHelper.FormatBytes(freed)}");
                AddFreed(freed);
                _settings.LastAutoCleanUtc = DateTime.UtcNow;
                _settingsService.SaveSettings(_settings);
                SetBusy(false, $"Usunięto {count} plików i zwolniono {FormatHelper.FormatBytes(freed)}.");
                BtnAnalyzeJunk_Click(sender, e);
            }
            finally
            {
                BtnRunClean.IsEnabled = true;
            }
        }

        private async System.Threading.Tasks.Task RefreshStartupListInternalAsync()
        {
            var list = await _startupAppsService.GetStartupEntriesAsync();
            _startupItems = list;
            _startupSignature = StartupSignature(list);
            foreach (var item in list)
            {
                item.PropertyChanged += (sender, ev) =>
                {
                    if (_startupApplying || ev.PropertyName != nameof(StartupEntryItem.IsEnabled) || sender is not StartupEntryItem it) return;
                    _startupApplying = true;
                    try
                    {
                        bool wanted = it.IsEnabled;
                        if (!_startupAppsService.SetStartupState(it, wanted))
                        {
                            it.IsEnabled = !wanted;
                            TxtStatus.Text = $"Nie udało się zmienić autostartu: {it.Name} (potrzebne uprawnienia administratora?).";
                        }
                        else
                        {
                            TxtStatus.Text = wanted ? $"Autostart włączony: {it.Name}" : $"Autostart wyłączony: {it.Name}";
                        }
                        ApplyStartupFilterAndStats();
                    }
                    finally { _startupApplying = false; }
                };
            }
            ApplyStartupFilterAndStats();
            EnsureStartupWatcher();
        }

        private bool _startupApplying;
        private string _startupSignature = string.Empty;
        private System.Windows.Threading.DispatcherTimer? _startupWatcher;

        private static string StartupSignature(IEnumerable<StartupEntryItem> items)
            => string.Join("|", items.OrderBy(i => i.Location).ThenBy(i => i.Name).Select(i => $"{i.Location}:{i.Name}:{i.Command}:{i.IsEnabled}"));

        /// <summary>Odświeża listę autostartu na żywo, gdy ktoś zmieni wpisy poza aplikacją (tylko gdy widok jest otwarty).</summary>
        private void EnsureStartupWatcher()
        {
            if (_startupWatcher != null) return;
            _startupWatcher = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _startupWatcher.Tick += async (_, _) =>
            {
                if (_currentViewTag != "Startup" || _startupApplying) return;
                try
                {
                    var fresh = await _startupAppsService.GetStartupEntriesAsync();
                    if (StartupSignature(fresh) != _startupSignature)
                        await RefreshStartupListInternalAsync();
                }
                catch { }
            };
            _startupWatcher.Start();
        }

        private void ApplyStartupFilterAndStats()
        {
            GridStartup.ItemsSource = _startupItems;
            int activeCnt = _startupItems.Count(x => x.IsEnabled);
            if (TxtStartupStats != null)
                TxtStartupStats.Text = $"Razem: {_startupItems.Count} | Aktywne: {activeCnt} | Wyłączone: {_startupItems.Count - activeCnt}";
        }

        private List<StartupEntryItem> GetTargetStartupItems()
        {
            if (GridStartup.SelectedItem is StartupEntryItem single)
                return new List<StartupEntryItem> { single };
            return new List<StartupEntryItem>();
        }

        private void GridStartup_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (GridStartup.ContextMenu != null)
            {
                GridStartup.ContextMenu.PlacementTarget = GridStartup;
                GridStartup.ContextMenu.IsOpen = true;
            }
        }

        private async void MenuStartupEnableSelected_Click(object sender, RoutedEventArgs e)
        {
            var targets = GetTargetStartupItems();
            int ok = 0;
            foreach (var item in targets)
                if (_startupAppsService.SetStartupState(item, true)) ok++;
            TxtStatus.Text = $"Włączono {ok} wpisów autostartu.";
            await RefreshStartupListInternalAsync();
        }

        private async void MenuStartupDisableSelected_Click(object sender, RoutedEventArgs e)
        {
            var targets = GetTargetStartupItems();
            int ok = 0;
            foreach (var item in targets)
                if (_startupAppsService.SetStartupState(item, false)) ok++;
            TxtStatus.Text = $"Wyłączono {ok} wpisów autostartu.";
            await RefreshStartupListInternalAsync();
        }


        private async void MenuStartupDeleteSelected_Click(object sender, RoutedEventArgs e)
        {
            var targets = GetTargetStartupItems();
            if (targets.Count == 0) return;

            if (_settings.ConfirmBeforeDelete)
            {
                if (Sweeply.App.Helpers.SweeplyMsg.Show($"Usunąć {targets.Count} zaznaczonych wpisów z autostartu?", "Potwierdzenie", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                    return;
            }

            foreach (var item in targets)
                _startupAppsService.DeleteStartupEntry(item);

            await RefreshStartupListInternalAsync();
            TxtStatus.Text = $"Usunięto {targets.Count} wpisów autostartu.";
        }

        private async void MenuStartupRefresh_Click(object sender, RoutedEventArgs e)
        {
            await RefreshStartupListInternalAsync();
            TxtStatus.Text = "Odświeżono listę autostartu.";
        }

        private async System.Threading.Tasks.Task RefreshAppsListInternalAsync()
        {
            SetBusy(true, "Pobieranie listy programów...");
            _allPrograms = await _startupAppsService.GetInstalledProgramsAsync();
            ApplyAppsFilter();
            SetBusy(false, $"Znaleziono {_allPrograms.Count} aplikacji.");
        }

        private void TxtAppSearch_TextChanged(object sender, TextChangedEventArgs e) => ApplyAppsFilter();
        private void AppsFilter_Changed(object sender, RoutedEventArgs e) => ApplyAppsFilter();

        private void ApplyAppsFilter()
        {
            if (GridApps == null || TxtAppSearch == null || CmbAppSort == null || _allPrograms == null) return;
            string q = TxtAppSearch.Text.Trim();
            IEnumerable<InstalledProgramItem> list = _allPrograms;
            if (!string.IsNullOrEmpty(q))
                list = list.Where(p => p.DisplayName.Contains(q, StringComparison.OrdinalIgnoreCase) || p.Publisher.Contains(q, StringComparison.OrdinalIgnoreCase));
            if (ChkAppsLarge?.IsChecked == true)
                list = list.Where(p => p.SizeBytes >= 500L * 1024 * 1024);
            list = CmbAppSort.SelectedIndex switch
            {
                1 => list.OrderByDescending(p => p.SizeBytes),
                2 => list.OrderByDescending(p => p.InstalledOn ?? DateTime.MinValue),
                3 => list.OrderBy(p => p.InstalledOn ?? DateTime.MaxValue),
                _ => list.OrderBy(p => p.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            };
            var result = list.ToList();
            GridApps.ItemsSource = result;
            long total = result.Sum(p => p.SizeBytes);
            if (TxtAppsSummary != null)
                TxtAppsSummary.Text = $"Programów: {result.Count}" + (total > 0 ? $"  ·  łącznie ok. {FormatHelper.FormatBytes(total)}" : "");
        }

        private readonly ProgramRemovalService _removalService = new();
        private bool _uninstallBusy;

        private async void AppRowUninstall_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not InstalledProgramItem app) return;
            if (_settings.ConfirmBeforeDelete &&
                Sweeply.App.Helpers.SweeplyMsg.Show($"Odinstalować program:\n{app.DisplayName}?", "Odinstalowanie", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;
            await UninstallProgramsAsync(new List<InstalledProgramItem> { app });
        }

        /// <summary>Dla każdego programu: najpierw jego dezinstalator, a jeśli się nie da - usunięcie folderu i wpisów z systemu.</summary>
        private async System.Threading.Tasks.Task UninstallProgramsAsync(List<InstalledProgramItem> apps)
        {
            if (_uninstallBusy) { TxtStatus.Text = "Odinstalowanie już trwa."; return; }
            _uninstallBusy = true;
            int removed = 0;
            try
            {
                foreach (var app in apps)
                {
                    TxtStatus.Text = $"Odinstalowuję: {app.DisplayName}...";
                    var result = await _removalService.TryUninstallAsync(app);
                    if (result == RemovalResult.Removed) { removed++; RecordActionLog("Programy", "Dezinstalacja", app.DisplayName); continue; }

                    string why = result == RemovalResult.FailedToStart
                        ? "Nie udało się uruchomić dezinstalatora tego programu."
                        : "Dezinstalator zakończył pracę, ale program nadal jest w systemie.";
                    var ask = Sweeply.App.Helpers.SweeplyMsg.Show(
                        $"{app.DisplayName}\n\n{why}\n\nUsunąć go z systemu na siłę (folder programu, wpisy w rejestrze i skróty)?",
                        "Wymuszone usunięcie", MessageBoxButton.YesNo, MessageBoxImage.Warning);
                    if (ask != MessageBoxResult.Yes) continue;

                    var (ok, msg) = await _removalService.ForceRemoveAsync(app);
                    TxtStatus.Text = $"{app.DisplayName}: {msg}";
                    if (ok) { removed++; RecordActionLog("Programy", "Usunięcie wymuszone", app.DisplayName); }
                }
            }
            catch (Exception ex) { TxtStatus.Text = "Błąd odinstalowania: " + ex.Message; }
            finally { _uninstallBusy = false; }

            TxtStatus.Text = $"Odinstalowano: {removed} z {apps.Count}.";
            await RefreshAppsListInternalAsync();
        }

        private void AppRowFolder_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not InstalledProgramItem app) return;
            string loc = (app.InstallLocation ?? "").Trim('"');
            if (string.IsNullOrWhiteSpace(loc) || !System.IO.Directory.Exists(loc))
            {
                TxtStatus.Text = "Ten program nie podaje folderu instalacji.";
                return;
            }
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{loc}\"") { UseShellExecute = true });
        }

        private void GridApps_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (GridApps.ContextMenu != null)
            {
                GridApps.ContextMenu.PlacementTarget = GridApps;
                GridApps.ContextMenu.IsOpen = true;
            }
        }

        private async void MenuAppsUninstallSelected_Click(object sender, RoutedEventArgs e)
        {
            var checkedApps = _allPrograms.Where(a => a.IsSelectedForUninstall).ToList();
            if (checkedApps.Count == 0 && GridApps.SelectedItem is InstalledProgramItem sel)
                checkedApps.Add(sel);

            if (checkedApps.Count == 0) return;

            if (_settings.ConfirmBeforeDelete)
            {
                var res = Sweeply.App.Helpers.SweeplyMsg.Show($"Odinstalować {checkedApps.Count} zaznaczonych programów, jeden po drugim?", "Potwierdzenie", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (res != MessageBoxResult.Yes) return;
            }

            await UninstallProgramsAsync(checkedApps);
        }

        private void MenuAppsUncheckAll_Click(object sender, RoutedEventArgs e)
        {
            foreach (var app in _allPrograms)
                app.IsSelectedForUninstall = false;
            TxtStatus.Text = "Odznaczono wszystkie programy.";
        }

        private async void MenuAppsRefresh_Click(object sender, RoutedEventArgs e)
        {
            await RefreshAppsListInternalAsync();
        }

        private void BtnBrowseDupesFolder_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFolderDialog { Title = "Wybierz folder do szukania duplikatów" };
            if (dialog.ShowDialog() == true)
                TxtDupesFolder.Text = dialog.FolderName;
        }

        private async void BtnScanDupes_Click(object sender, RoutedEventArgs e)
        {
            string folder = TxtDupesFolder.Text.Trim();
            if (!Directory.Exists(folder)) return;

            BtnScanDupes.IsEnabled = false;
            SetBusy(true, "Szukanie duplikatów...");
            try
            {
                var progress = new Progress<string>(msg => TxtStatus.Text = msg);
                var dupes = await _duplicateService.FindDuplicatesAsync(folder, 1024 * 100, progress, CancellationToken.None, _settings.ExcludedPaths);
                GridDupes.ItemsSource = dupes;
                SetBusy(false, $"Znaleziono {dupes.Count} plików w grupach duplikatów.");
            }
            finally
            {
                BtnScanDupes.IsEnabled = true;
            }
        }

        private void BtnDeleteDupes_Click(object sender, RoutedEventArgs e)
        {
            if (GridDupes.ItemsSource is not List<DuplicateFileItem> items) return;
            var toDelete = items.Where(i => i.IsSelected).ToList();
            if (toDelete.Count == 0) return;

            if (_settings.ConfirmBeforeDelete)
            {
                if (Sweeply.App.Helpers.SweeplyMsg.Show($"Czy usunąć {toDelete.Count} zaznaczonych duplikatów?", "Potwierdzenie", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                    return;
            }

            long freed = 0;
            foreach (var f in toDelete)
            {
                try
                {
                    if (File.Exists(f.FullPath))
                    {
                        File.Delete(f.FullPath);
                        freed += f.SizeBytes;
                    }
                }
                catch { }
            }

            TxtStatus.Text = $"Usunięto kopie i odzyskano {FormatHelper.FormatBytes(freed)}.";
            RecordActionLog("Duplikaty plików", "Usunięcie kopii", $"Usunięto {toDelete.Count} plików ({FormatHelper.FormatBytes(freed)})");
            BtnScanDupes_Click(sender, e);
        }

        private async void BtnScanRegistry_Click(object sender, RoutedEventArgs e)
        {
            BtnScanRegistry.IsEnabled = false;
            SetBusy(true, "Skanowanie rejestru...");
            try
            {
                var issues = await _registryService.ScanRegistryIssuesAsync();
                GridRegistry.ItemsSource = issues;
                SetBusy(false, $"Znaleziono {issues.Count} wpisów.");
            }
            finally
            {
                BtnScanRegistry.IsEnabled = true;
            }
        }

        private void RefreshRegistryBackupsList()
        {
            if (CmbRegistryBackups == null) return;
            var backups = _registryService.GetAvailableBackups();
            CmbRegistryBackups.DisplayMemberPath = nameof(RegistryBackupItem.FileName);
            CmbRegistryBackups.SelectedValuePath = nameof(RegistryBackupItem.FullPath);
            CmbRegistryBackups.ItemsSource = backups;
            if (backups.Count > 0 && CmbRegistryBackups.SelectedIndex < 0)
                CmbRegistryBackups.SelectedIndex = 0;
        }

        private async void BtnFixRegistry_Click(object sender, RoutedEventArgs e)
        {
            if (GridRegistry.ItemsSource is not List<RegistryIssueItem> issues) return;
            SetBusy(true, "Tworzenie kopii (.reg) i naprawa...");
            var (fixedCount, backupPath) = await _registryService.FixSelectedWithBackupAsync(issues);
            RefreshRegistryBackupsList();
            string backupName = string.IsNullOrWhiteSpace(backupPath) ? "-" : Path.GetFileName(backupPath);
            SetBusy(false, $"Naprawiono {fixedCount} wpisów. Kopia: {backupName}");
            BtnScanRegistry_Click(sender, e);
        }

        private async void BtnRestoreRegistryBackup_Click(object sender, RoutedEventArgs e)
        {
            RefreshRegistryBackupsList();
            string? selectedPath = (CmbRegistryBackups.SelectedItem as RegistryBackupItem)?.FullPath;
            if (string.IsNullOrWhiteSpace(selectedPath))
            {
                var dlg = new Microsoft.Win32.OpenFileDialog
                {
                    Title = "Wybierz kopie zapasowa rejestru (.reg)",
                    Filter = "Pliki rejestru (*.reg)|*.reg"
                };
                if (dlg.ShowDialog() != true) return;
                selectedPath = dlg.FileName;
            }

            SetBusy(true, "Przywracanie rejestru z kopii...");
            var (ok, msg) = await _registryService.RestoreBackupAsync(selectedPath);
            SetBusy(false, msg);
            Sweeply.App.Helpers.SweeplyMsg.Show(msg, ok ? "Przywracanie rejestru" : "Błąd przywracania", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }


        private void SelectLanguageInUi(string? langCode)
        {
            if (CmbLanguage == null) return;
            string code = (langCode ?? "pl").ToLowerInvariant();
            foreach (ComboBoxItem item in CmbLanguage.Items)
            {
                if (string.Equals(item.Tag?.ToString(), code, StringComparison.OrdinalIgnoreCase))
                {
                    CmbLanguage.SelectedItem = item;
                    return;
                }
            }
            CmbLanguage.SelectedIndex = 0;
        }

        private void CmbLanguage_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressScheduleSave || CmbLanguage?.SelectedItem is not ComboBoxItem item) return;
            string code = item.Tag?.ToString() ?? "pl";
            _settings.LanguageCode = code;
            _settingsService.SaveSettings(_settings);
            ApplyLanguage(code);
        }

        private void ApplyLanguage(string? langCode)
        {
            string code = (langCode ?? "pl").ToLowerInvariant();
            if (code == "en")
            {
                BtnNavHome.Content = "Home";
                BtnNavDisk.Content = "Disk Analysis";
                BtnNavClean.Content = "Junk Cleaner";
                BtnNavStartup.Content = "Startup";
                BtnNavApps.Content = "Apps & Games";
                BtnNavDupes.Content = "Duplicate Files";
                BtnNavReg.Content = "Registry Cleaner";
                BtnNavDrivers.Content = "Hardware & Drivers";
                BtnNavTools.Content = "System Tools";
                BtnNavSettings.Content = "Settings";
                BtnNavLicense.Content = "Licenses & Activation";
                TxtNavHint.Text = "Mouse: back / forward";
                TxtSettingsHeader.Text = "Program Settings";
                TxtSettingsSubheader.Text = "Changes are saved and applied automatically.";
                TxtCatGeneral.Text = "Behavior & Appearance";
                ChkMinimizeToTray.Content = "Minimize to system tray instead of closing";
                ChkRunOnStartup.Content = "Start automatically with Windows";
                ChkConfirmDelete.Content = "Ask for confirmation before deleting files or entries";
                TxtLabelTheme.Text = "Interface theme:";
                TxtCatExclusions.Text = "Scan & Clean Exclusions";
                BtnAddExcludeFolder.Content = "Add folder";
                BtnRemoveExcludePath.Content = "Remove selected";
                TxtCatLogs.Text = "Reports & Action Log (saved across sessions)";
                BtnExportTxt.Content = "Export .TXT";
                BtnExportJson.Content = "Export .JSON";
                TxtStatus.Text = "Ready.";
            }
            else if (code == "de")
            {
                BtnNavHome.Content = "Start";
                BtnNavDisk.Content = "Laufwerksanalyse";
                BtnNavClean.Content = "Dateibereinigung";
                BtnNavStartup.Content = "Autostart";
                BtnNavApps.Content = "Programme & Spiele";
                BtnNavDupes.Content = "Doppelte Dateien";
                BtnNavReg.Content = "Registry-Bereinigung";
                BtnNavDrivers.Content = "Hardware & Treiber";
                BtnNavTools.Content = "Systemwerkzeuge";
                BtnNavSettings.Content = "Einstellungen";
                BtnNavLicense.Content = "Lizenzen & Aktivierung";
                TxtNavHint.Text = "Maus: zurueck / vor";
                TxtSettingsHeader.Text = "Programmeinstellungen";
                TxtSettingsSubheader.Text = "Aenderungen werden sofort gespeichert und angewendet.";
                TxtCatGeneral.Text = "Verhalten & Darstellung";
                ChkMinimizeToTray.Content = "In den Infobereich minimieren statt schliessen";
                ChkRunOnStartup.Content = "Automatisch mit Windows starten";
                ChkConfirmDelete.Content = "Vor dem Loeschen von Dateien oder Eintraegen bestaetigen";
                TxtLabelTheme.Text = "Design-Modus:";
                TxtCatExclusions.Text = "Ausnahmen beim Scannen & Bereinigen";
                BtnAddExcludeFolder.Content = "Ordner hinzufuegen";
                BtnRemoveExcludePath.Content = "Auswahl entfernen";
                TxtCatLogs.Text = "Berichte & Aktionsprotokoll (sitzungsuebergreifend)";
                BtnExportTxt.Content = "Export .TXT";
                BtnExportJson.Content = "Export .JSON";
                TxtStatus.Text = "Bereit.";
            }
            else
            {
                BtnNavHome.Content = "Start";
                BtnNavDisk.Content = "Analiza dysku";
                BtnNavClean.Content = "Czyszczenie plików";
                BtnNavStartup.Content = "Autostart";
                BtnNavApps.Content = "Programy i gry";
                BtnNavDupes.Content = "Duplikaty plików";
                BtnNavReg.Content = "Optymalizacja rejestru";
                BtnNavDrivers.Content = "Sprzęt i sterowniki";
                BtnNavTools.Content = "Narzędzia systemowe";
                BtnNavSettings.Content = "Ustawienia";
                BtnNavLicense.Content = "Licencja i aktywacja";
                TxtNavHint.Text = "Mysz: wstecz / dalej";
                TxtSettingsHeader.Text = "Ustawienia programu";
                TxtSettingsSubheader.Text = "Zmiany zapisuja się i wchodza w życie automatycznie.";
                TxtCatGeneral.Text = "Zachowanie i wygląd";
                ChkMinimizeToTray.Content = "Minimalizuj do zasobnika systemowego (tray) zamiast zamykać";
                ChkRunOnStartup.Content = "Uruchamiaj automatycznie wraz ze startem systemu Windows";
                ChkConfirmDelete.Content = "Pytaj o potwierdzenie przed usuwaniem plików i wpisów";
                TxtLabelTheme.Text = "Motyw interfejsu:";
                TxtCatExclusions.Text = "Wykluczenia skanowania i czyszczenia";
                BtnAddExcludeFolder.Content = "Dodaj folder";
                BtnRemoveExcludePath.Content = "Usuń wybrany";
                TxtCatLogs.Text = "Raporty i dziennik akcji (zapis między sesjami)";
                BtnExportTxt.Content = "Eksportuj .TXT";
                BtnExportJson.Content = "Eksportuj .JSON";
                TxtStatus.Text = "Gotowy.";
            }
        }

        private void MainWindowFrame_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (CursorSpotlightTransform == null || _settings.SimpleLook) return;
            var pos = e.GetPosition(InteractiveEffectsCanvas);
            CursorSpotlightTransform.X = pos.X - 110;
            CursorSpotlightTransform.Y = pos.Y - 110;
        }

        private void MainWindowFrame_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (InteractiveEffectsCanvas == null || _settings.SimpleLook) return;
            var pos = e.GetPosition(InteractiveEffectsCanvas);
            var ripple = new System.Windows.Shapes.Ellipse
            {
                Width = 14,
                Height = 14,
                Stroke = new SolidColorBrush(System.Windows.Media.Color.FromRgb(45, 212, 191)),
                StrokeThickness = 2,
                Fill = new SolidColorBrush(System.Windows.Media.Color.FromArgb(45, 45, 212, 191)),
                IsHitTestVisible = false,
                RenderTransformOrigin = new System.Windows.Point(0.5, 0.5),
                RenderTransform = new ScaleTransform(1, 1)
            };
            System.Windows.Controls.Canvas.SetLeft(ripple, pos.X - 7);
            System.Windows.Controls.Canvas.SetTop(ripple, pos.Y - 7);
            InteractiveEffectsCanvas.Children.Add(ripple);

            var scaleAnim = new DoubleAnimation(1.0, 5.2, TimeSpan.FromMilliseconds(360))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            var fadeAnim = new DoubleAnimation(0.9, 0.0, TimeSpan.FromMilliseconds(360))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            fadeAnim.Completed += (_, _) => InteractiveEffectsCanvas.Children.Remove(ripple);

            ripple.RenderTransform.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
            ripple.RenderTransform.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);
            ripple.BeginAnimation(UIElement.OpacityProperty, fadeAnim);
        }

        private void BtnOpenAdminPanelBrowser_Click(object sender, RoutedEventArgs e)
        {
            string url = _licenseService.ServerUrl.TrimEnd('/') + "/admin/";
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
            RecordActionLog("PanelAdmina", "Otwarcie", url);
            TxtStatus.Text = $"Otworzono panel licencji: {url}";
        }

        private void BtnLaunchAdminPanelExe_Click(object sender, RoutedEventArgs e)
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string[] candidates =
            {
                Path.Combine(baseDir, "SweeplyLicenseServer.exe"),
                Path.GetFullPath(Path.Combine(baseDir, "..", "Folder_Admina", "SweeplyLicenseServer.exe")),
                Path.GetFullPath(Path.Combine(baseDir, "..", "..", "Folder_Admina", "SweeplyLicenseServer.exe"))
            };

            string? exePath = candidates.FirstOrDefault(File.Exists);
            if (exePath != null)
            {
                Process.Start(new ProcessStartInfo { FileName = exePath, WorkingDirectory = Path.GetDirectoryName(exePath)!, UseShellExecute = true });
                RecordActionLog("PanelAdmina", "StartEXE", exePath);
                TxtStatus.Text = $"Uruchomiono panel licencji: {Path.GetFileName(exePath)}";
            }
            else
            {
                string url = _licenseService.ServerUrl;
                Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
                TxtStatus.Text = $"Nie znaleziono lokalnego EXE obok programu — otworzono {url}";
            }
        }

        private void BtnOpenDeviceManager_Click(object sender, RoutedEventArgs e)
        {
            Process.Start(new ProcessStartInfo { FileName = "devmgmt.msc", UseShellExecute = true });
        }

        private void ApplySettingsImmediately(string? reason = null)
        {
            if (_suppressScheduleSave || ChkMinimizeToTray == null || ChkRunOnStartup == null || ChkConfirmDelete == null || CmbThemeMode == null)
                return;

            _settings.MinimizeToTray = ChkMinimizeToTray.IsChecked == true;
            _settings.RunOnWindowsStartup = ChkRunOnStartup.IsChecked == true;
            _settings.ConfirmBeforeDelete = ChkConfirmDelete.IsChecked == true;
            bool simpleChanged = ChkSimpleLook != null && _settings.SimpleLook != (ChkSimpleLook.IsChecked == true);
            if (ChkSimpleLook != null) _settings.SimpleLook = ChkSimpleLook.IsChecked == true;
            _settings.ThemeMode = (CmbThemeMode.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Dark";
            _settings.ExcludedPaths = _excludedObservable.ToList();
            UpdateExclusionsSummary();

            _settingsService.SaveSettings(_settings);
            _settingsService.ApplyTheme(_settings.ThemeMode);
            TxtStatus.Text = reason ?? "Zastosowano ustawienia.";

            if (simpleChanged)
            {
                if (_settings.SimpleLook) ApplySimpleLookToWindow();
                var ask = Sweeply.App.Helpers.SweeplyMsg.Show(
                    "Zmiana wyglądu w pełni wejdzie po ponownym uruchomieniu. Uruchomić Sweeply ponownie teraz?",
                    "Sweeply", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (ask == MessageBoxResult.Yes) RestartApp();
            }
        }

        private void RestartApp()
        {
            try
            {
                string? exe = Environment.ProcessPath;
                if (!string.IsNullOrWhiteSpace(exe))
                    Process.Start(new ProcessStartInfo { FileName = exe, UseShellExecute = true });
            }
            catch { }
            System.Windows.Application.Current.Shutdown();
        }

        /// <summary>Wylacza ozdobniki: cienie, poswiaty tla, spotlight kursora.</summary>
        private void ApplySimpleLookToWindow()
        {
            try
            {
                DecorCanvas.Visibility = Visibility.Collapsed;
                InteractiveEffectsCanvas.Visibility = Visibility.Collapsed;
                StripEffects(this);
                Dispatcher.BeginInvoke(new Action(() => StripEffects(this)), DispatcherPriority.ContextIdle);
            }
            catch { }
        }

        private static void StripEffects(DependencyObject root)
        {
            if (root is UIElement ui && ui.Effect != null) ui.Effect = null;
            int n = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++)
                StripEffects(System.Windows.Media.VisualTreeHelper.GetChild(root, i));
        }

        private void InstantSettingChanged(object sender, RoutedEventArgs e)
        {
            ApplySettingsImmediately("Zastosowano zmianę ustawień.");
        }

        private void CmbThemeMode_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ApplySettingsImmediately("Zmieniono motyw interfejsu.");
        }

        private void BtnAddExcludeFolder_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFolderDialog { Title = "Wybierz folder do wykluczenia" };
            if (dialog.ShowDialog() == true)
            {
                TxtExcludePath.Text = dialog.FolderName;
            }
            string p = TxtExcludePath.Text.Trim();
            if (!string.IsNullOrWhiteSpace(p) && !_excludedObservable.Contains(p))
            {
                _excludedObservable.Add(p);
                TxtExcludePath.Clear();
                ApplySettingsImmediately("Dodano wykluczona ścieżkę.");
            }
        }

        private void BtnRemoveExcludePath_Click(object sender, RoutedEventArgs e)
        {
            if (LstExcludedPaths.SelectedItem is string sel)
            {
                _excludedObservable.Remove(sel);
                ApplySettingsImmediately("Usunięto wykluczona ścieżkę.");
            }
        }

        private void BtnExportLogsTxt_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                FileName = $"Sweeply_Raport_{DateTime.Now:yyyyMMdd_HHmmss}.txt",
                Filter = "Plik tekstowy (*.txt)|*.txt"
            };
            if (dlg.ShowDialog() == true)
            {
                var lines = _actionLogs.Select(x => $"[{x.TimestampUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}] [{x.Module}] {x.Action} - {x.Details}");
                File.WriteAllLines(dlg.FileName, lines);
                ClearPersistedLogsAfterExport();
                TxtStatus.Text = $"Wyeksportowano raport TXT i wyczyszczono dziennik: {dlg.FileName}";
            }
        }

        private void BtnExportLogsJson_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                FileName = $"Sweeply_Logi_{DateTime.Now:yyyyMMdd_HHmmss}.json",
                Filter = "Plik JSON (*.json)|*.json"
            };
            if (dlg.ShowDialog() == true)
            {
                string json = System.Text.Json.JsonSerializer.Serialize(_actionLogs, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(dlg.FileName, json);
                ClearPersistedLogsAfterExport();
                TxtStatus.Text = $"Wyeksportowano logi JSON i wyczyszczono dziennik: {dlg.FileName}";
            }
        }

        private bool _licenseChangeMode;
        private LocalLicenseRecord? _licenseBackup;

        /// <summary>„Zmień klucz” nie kasuje obecnego klucza - dopiero udana aktywacja nowego go zastępuje.</summary>
        private void BtnChangeLicense_Click(object sender, RoutedEventArgs e)
        {
            _licenseBackup = _licenseService.SnapshotLicense();
            _licenseChangeMode = true;
            TxtLicenseKey.Text = string.Empty;
            RefreshLicenseUi();
            TxtLicenseKey.Focus();
            TxtStatus.Text = "Wpisz nowy klucz i kliknij Aktywuj klucz albo Anuluj, aby zostać przy obecnym.";
        }

        private void BtnCancelLicenseChange_Click(object sender, RoutedEventArgs e)
        {
            if (_licenseBackup != null) _licenseService.RestoreLicense(_licenseBackup);
            _licenseChangeMode = false;
            _licenseBackup = null;
            TxtLicenseKey.Text = string.Empty;
            RefreshLicenseUi();
            TxtStatus.Text = "Zostajesz przy dotychczasowym kluczu.";
        }

        private async void BtnActivateLicense_Click(object sender, RoutedEventArgs e)
        {
            string typed = TxtLicenseKey.Text?.Trim() ?? string.Empty;
            if (_licenseChangeMode && (string.IsNullOrWhiteSpace(typed) || typed.Contains('*')))
            {
                TxtStatus.Text = "Wpisz nowy klucz albo kliknij Anuluj.";
                return;
            }
            string effectiveKey = (string.IsNullOrWhiteSpace(typed) || typed.Contains('*'))
                ? (_licenseService.CurrentLicense?.LicenseKey ?? typed)
                : typed;

            _licenseService.SaveDraftOrEnteredKey(effectiveKey);
            BtnActivateLicense.IsEnabled = false;
            SetBusy(true, "Weryfikacja klucza...");
            try
            {
                var (success, message) = await _licenseService.ActivateOnlineAsync(effectiveKey, LicenseService.DefaultServerUrl);
                if (success)
                {
                    _licenseChangeMode = false;
                    _licenseBackup = null;
                    TxtLicenseKey.Text = string.Empty;
                }
                else if (_licenseChangeMode && _licenseBackup != null)
                {
                    // nowy klucz nie przeszedł - wracamy do dotychczasowego
                    _licenseService.RestoreLicense(_licenseBackup);
                    TxtLicenseKey.Text = string.Empty;
                    message += " Zostajesz przy dotychczasowym kluczu.";
                }
                else if (TxtLicenseKey != null && !string.IsNullOrWhiteSpace(effectiveKey))
                {
                    TxtLicenseKey.Text = LicenseService.MaskKey(effectiveKey);
                }
                RefreshLicenseUi();
                SetBusy(false, message);
                Sweeply.App.Helpers.SweeplyMsg.Show(message, success ? "Aktywacja udana" : "Błąd aktywacji", MessageBoxButton.OK, success ? MessageBoxImage.Information : MessageBoxImage.Warning);
            }
            finally
            {
                BtnActivateLicense.IsEnabled = true;
            }
        }
    }
}
