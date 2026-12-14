using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Sweeply.App.Models;
using Sweeply.App.Services;

namespace Sweeply.App
{
    public partial class MainWindow
    {
        private readonly BatteryHubService _batteryService = new();
        private DispatcherTimer? _batteryTimer;
        private CancellationTokenSource? _batCts;
        private bool _batBusy;
        private bool _batInit;
        private string? _selectedBatId;
        private double _batRangeHours = 24;
        private BatteryRefreshResult? _lastBattery;
        private BatteryTrayManager? _batTray;

        // ---------- Start / stop monitorowania (tryb Plus) ----------

        private void StartBatteryMonitoring()
        {
            ApplyBatterySettingsToControls();

            _batteryTimer ??= new DispatcherTimer();
            _batteryTimer.Tick -= BatteryTimer_Tick;
            _batteryTimer.Tick += BatteryTimer_Tick;
            _batteryTimer.Interval = TimeSpan.FromSeconds(Math.Max(15, _batteryService.Settings.IntervalSeconds));
            _batteryTimer.Start();

            _ = RefreshBatteryAsync(false);
        }

        private void StopBatteryMonitoring()
        {
            _batteryTimer?.Stop();
            _batCts?.Cancel();
            _batTray?.Clear();
        }

        private async void BatteryTimer_Tick(object? sender, EventArgs e)
        {
            await RefreshBatteryAsync(false);
        }

        private void ApplyBatterySettingsToControls()
        {
            _batInit = true;
            try
            {
                var s = _batteryService.Settings;
                SelectComboByTag(CmbBatThreshold, s.LowThreshold);
                SelectComboByTag(CmbBatInterval, s.IntervalSeconds);
                ChkBatNotify.IsChecked = s.NotificationsEnabled;
                ChkBatTray.IsChecked = s.TrayEnabled;
            }
            finally
            {
                _batInit = false;
            }
        }

        private static void SelectComboByTag(System.Windows.Controls.ComboBox box, int value)
        {
            ComboBoxItem? best = null;
            int bestDiff = int.MaxValue;
            foreach (var item in box.Items.OfType<ComboBoxItem>())
            {
                if (!int.TryParse(item.Tag?.ToString(), out int tag)) continue;
                int diff = Math.Abs(tag - value);
                if (diff < bestDiff) { bestDiff = diff; best = item; }
            }
            if (best != null) box.SelectedItem = best;
        }

        // ---------- Odswiezanie ----------

        private async void BtnBatRefresh_Click(object sender, RoutedEventArgs e) => await RefreshBatteryAsync(true);

        private async Task RefreshBatteryAsync(bool userInitiated)
        {
            if (_accessMode != AccessMode.Pro) return;
            if (_batBusy)
            {
                if (userInitiated) TxtStatus.Text = "Odczyt baterii już trwa – za chwilę pojawią się wyniki.";
                return;
            }
            _batBusy = true;
            BarBatBusy.Visibility = Visibility.Visible;
            _batCts?.Dispose();
            _batCts = new CancellationTokenSource();
            var token = _batCts.Token;

            try
            {
                if (userInitiated)
                {
                    BtnBatRefresh.IsEnabled = false;
                    BtnBatRefresh.Content = "⟳  Odświeżam…";
                    TxtStatus.Text = "Odczyt baterii urządzeń…";
                }

                var result = await _batteryService.RefreshAsync(token);
                if (token.IsCancellationRequested || _accessMode != AccessMode.Pro) return;

                _lastBattery = result;
                ItemsBatteryCards.ItemsSource = result.Visible;
                TxtBatOverview.Text = result.Overview;
                TxtBatLastRead.Text = $"Ostatni odczyt: {DateTime.Now:HH:mm:ss}";

                TxtBatWarning.Text = result.Warning ?? string.Empty;
                TxtBatWarning.Visibility = string.IsNullOrWhiteSpace(result.Warning) ? Visibility.Collapsed : Visibility.Visible;

                CmbBatHidden.ItemsSource = result.Hidden;
                if (result.Hidden.Count > 0 && CmbBatHidden.SelectedIndex < 0) CmbBatHidden.SelectedIndex = 0;
                PanelBatHidden.Visibility = result.Hidden.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

                ItemsBatPicker.ItemsSource = result.All;
                PanelBatPicker.Visibility = result.All.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                UpdateBatteryTray(result);

                foreach (var alert in result.Alerts)
                    NotifyLowBattery(alert);

                if (_selectedBatId != null)
                {
                    if (result.Visible.Any(v => v.Id == _selectedBatId)) ShowBatteryDetail();
                    else CloseBatteryDetail();
                }

                if (userInitiated)
                    TxtStatus.Text = $"Baterie urządzeń: {result.Visible.Count} urządzeń.";
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                TxtBatWarning.Text = $"Błąd odczytu: {ex.Message}";
                TxtBatWarning.Visibility = Visibility.Visible;
                RecordActionLog("Baterie urządzeń", "Błąd", ex.Message);
            }
            finally
            {
                _batBusy = false;
                BarBatBusy.Visibility = Visibility.Collapsed;
                BtnBatRefresh.IsEnabled = true;
                BtnBatRefresh.Content = "⟳  Odśwież teraz";
            }
        }

        private void UpdateBatteryTray(BatteryRefreshResult result)
        {
            try
            {
                if (_batTray == null && _trayIcon != null) _batTray = new BatteryTrayManager(_trayIcon, LoadAppTrayIcon());
                if (_batTray == null) return;
                if (_batteryService.Settings.TrayEnabled) _batTray.Update(result.All);
                else _batTray.Clear();
            }
            catch { }
        }

        private async void ChkBatTray_Click(object sender, RoutedEventArgs e)
        {
            if (_batInit) return;
            _batteryService.Settings.TrayEnabled = ChkBatTray.IsChecked == true;
            _batteryService.Save();
            if (_lastBattery != null) UpdateBatteryTray(_lastBattery);
            else await RefreshBatteryAsync(false);
            if (_batteryService.Settings.TrayEnabled && _lastBattery != null && !_lastBattery.All.Any(a => a.ShowInTray))
                TxtStatus.Text = "Zaznacz poniżej urządzenia, które maja mieć ikonę w zasobniku.";
        }

        private async void BatPickApp_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not System.Windows.Controls.CheckBox cb || cb.Tag is not string id) return;
            _batteryService.SetHidden(id, cb.IsChecked != true);
            await RefreshBatteryAsync(false);
        }

        private async void BatPickTray_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not System.Windows.Controls.CheckBox cb || cb.Tag is not string id) return;
            _batteryService.SetTray(id, cb.IsChecked == true);
            if (cb.IsChecked == true && !_batteryService.Settings.TrayEnabled)
            {
                _batteryService.Settings.TrayEnabled = true;
                _batteryService.Save();
                _batInit = true; ChkBatTray.IsChecked = true; _batInit = false;
            }
            await RefreshBatteryAsync(false);
        }

        private void NotifyLowBattery(BatteryAlert alert)
        {
            string text = $"{alert.DeviceName}: {alert.Percent}% - podłącz ładowanie.";
            TxtStatus.Text = $"Niski poziom baterii: {text}";
            RecordActionLog("Baterie urządzeń", "Niski poziom baterii", $"{alert.DeviceName} ({alert.Percent}%)");
            try
            {
                _trayIcon?.ShowBalloonTip(7000, "Sweeply - niski poziom baterii", text, System.Windows.Forms.ToolTipIcon.Warning);
            }
            catch { }
        }

        // ---------- Karty i szczegoly ----------

        private void BatCard_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not System.Windows.Controls.Button btn || btn.Tag is not string id) return;
            _selectedBatId = id;
            ShowBatteryDetail();
            PanelBatDetail.BringIntoView();
        }

        private BatteryDeviceItem? SelectedBatteryItem =>
            _lastBattery?.Visible.FirstOrDefault(v => v.Id == _selectedBatId);

        private void ShowBatteryDetail()
        {
            var item = SelectedBatteryItem;
            if (item == null) return;

            _batInit = true;
            try
            {
                TxtBatDetailTitle.Text = $"{item.GlyphText}  {item.Name}  ·  {item.PercentText}";
                TxtBatDetailDrain.Text = item.IsOff
                    ? "Urządzenie jest wyłączone lub uspione - widać ostatni odczyt."
                    : item.DrainPerHour is > 0.05
                        ? $"Zużycie: około {item.DrainPerHour.Value.ToString("0.0", CultureInfo.CurrentCulture)}% na godzinę."
                        : item.IsCharging ? "Urządzenie jest ładowane." : "Zużycie: za mało danych, historia zbiera się na bieżąco.";
                TxtBatDetailCharged.Text = item.LastChargedUtc.HasValue
                    ? $"Ostatnie ładowanie: {item.LastChargedUtc.Value.ToLocalTime():yyyy-MM-dd HH:mm}"
                    : "Ostatnie ładowanie: brak danych";
                TxtBatDetailSource.Text = $"Źródło odczytu: {item.SourceText}";
                TxtBatRename.Text = item.Name;
                SelectComboByTag(CmbBatDeviceThreshold, item.DeviceThreshold ?? 0);
                PanelBatDetail.Visibility = Visibility.Visible;
            }
            finally
            {
                _batInit = false;
            }

            StyleRangeButtons();
            DrawBatteryChart();
        }

        private void CloseBatteryDetail()
        {
            _selectedBatId = null;
            PanelBatDetail.Visibility = Visibility.Collapsed;
        }

        private void BtnBatCloseDetail_Click(object sender, RoutedEventArgs e) => CloseBatteryDetail();

        private void BatRange_Click(object sender, RoutedEventArgs e)
        {
            if (sender is System.Windows.Controls.Button btn && double.TryParse(btn.Tag?.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out double hours))
            {
                _batRangeHours = hours;
                StyleRangeButtons();
                DrawBatteryChart();
            }
        }

        private void StyleRangeButtons()
        {
            void Apply(System.Windows.Controls.Button b, bool active)
            {
                if (active) b.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "AccentGradient");
                else b.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "BgElevated");
            }
            Apply(BtnBatRange24, Math.Abs(_batRangeHours - 24) < 0.1);
            Apply(BtnBatRange168, Math.Abs(_batRangeHours - 168) < 0.1);
        }

        private void BatChartCanvas_SizeChanged(object sender, SizeChangedEventArgs e) => DrawBatteryChart();

        private void DrawBatteryChart()
        {
            BatChartCanvas.Children.Clear();
            var item = SelectedBatteryItem;
            double w = BatChartCanvas.ActualWidth, h = BatChartCanvas.ActualHeight;
            if (item == null || w < 80 || h < 60) return;

            const double left = 36, right = 10, top = 10, bottom = 22;
            double plotW = w - left - right, plotH = h - top - bottom;

            var muted = (System.Windows.Media.Brush)FindResource("TextMuted");
            var border = (System.Windows.Media.Brush)FindResource("BorderSubtle");
            var accent = (System.Windows.Media.Brush)FindResource("AccentGlow");

            foreach (int pct in new[] { 0, 25, 50, 75, 100 })
            {
                double y = top + plotH - pct / 100.0 * plotH;
                BatChartCanvas.Children.Add(new Line { X1 = left, X2 = left + plotW, Y1 = y, Y2 = y, Stroke = border, StrokeThickness = 1 });
                var label = new TextBlock { Text = $"{pct}%", FontSize = 10, Foreground = muted };
                Canvas.SetLeft(label, 2);
                Canvas.SetTop(label, y - 7);
                BatChartCanvas.Children.Add(label);
            }

            var range = TimeSpan.FromHours(_batRangeHours);
            DateTime to = DateTime.UtcNow, from = to - range;
            var history = _batteryService.GetHistory(item.Id, range);

            var startLabel = new TextBlock { Text = from.ToLocalTime().ToString(_batRangeHours > 30 ? "dd.MM HH:mm" : "HH:mm"), FontSize = 10, Foreground = muted };
            Canvas.SetLeft(startLabel, left);
            Canvas.SetTop(startLabel, h - 17);
            BatChartCanvas.Children.Add(startLabel);

            var endLabel = new TextBlock { Text = "teraz", FontSize = 10, Foreground = muted };
            Canvas.SetLeft(endLabel, left + plotW - 26);
            Canvas.SetTop(endLabel, h - 17);
            BatChartCanvas.Children.Add(endLabel);

            if (history.Count < 2)
            {
                var info = new TextBlock { Text = "Za mało danych - historia zbiera się na bieżąco.", FontSize = 12, Foreground = muted };
                Canvas.SetLeft(info, left + 12);
                Canvas.SetTop(info, top + plotH / 2 - 8);
                BatChartCanvas.Children.Add(info);
                return;
            }

            var line = new PointCollection();
            foreach (var p in history)
            {
                double x = left + (p.T - from).TotalSeconds / range.TotalSeconds * plotW;
                double y = top + plotH - Math.Clamp(p.P, 0, 100) / 100.0 * plotH;
                line.Add(new System.Windows.Point(Math.Clamp(x, left, left + plotW), y));
            }

            var area = new PointCollection(line)
            {
                new System.Windows.Point(line[^1].X, top + plotH),
                new System.Windows.Point(line[0].X, top + plotH)
            };
            BatChartCanvas.Children.Add(new Polygon
            {
                Points = area,
                Fill = new LinearGradientBrush(System.Windows.Media.Color.FromArgb(90, 124, 92, 255), System.Windows.Media.Color.FromArgb(0, 124, 92, 255), 90)
            });
            BatChartCanvas.Children.Add(new Polyline
            {
                Points = line,
                Stroke = accent,
                StrokeThickness = 2,
                StrokeLineJoin = PenLineJoin.Round
            });

            var chargeBrush = (System.Windows.Media.Brush)FindResource("SuccessBrush");
            foreach (var p in history.Where(x => x.C))
            {
                double x = left + (p.T - from).TotalSeconds / range.TotalSeconds * plotW;
                double y = top + plotH - Math.Clamp(p.P, 0, 100) / 100.0 * plotH;
                var dot = new Ellipse { Width = 5, Height = 5, Fill = chargeBrush };
                Canvas.SetLeft(dot, x - 2.5);
                Canvas.SetTop(dot, y - 2.5);
                BatChartCanvas.Children.Add(dot);
            }
        }

        // ---------- Edycja urzadzenia i ustawienia ----------

        private async void BtnBatRename_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedBatId == null) return;
            var item = SelectedBatteryItem;
            string text = TxtBatRename.Text.Trim();
            _batteryService.SetCustomName(_selectedBatId, string.Equals(text, item?.OriginalName, StringComparison.Ordinal) ? null : text);
            TxtStatus.Text = "Zapisano nazwę urządzenia.";
            await RefreshBatteryAsync(false);
        }

        private async void BtnBatHide_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedBatId == null) return;
            _batteryService.SetHidden(_selectedBatId, true);
            CloseBatteryDetail();
            TxtStatus.Text = "Urządzenie ukryte - możesz je przywrócić na dole listy.";
            await RefreshBatteryAsync(false);
        }

        private async void BtnBatRestore_Click(object sender, RoutedEventArgs e)
        {
            if (CmbBatHidden.SelectedItem is not BatteryDeviceItem item) return;
            _batteryService.SetHidden(item.Id, false);
            TxtStatus.Text = $"Przywrócono: {item.Name}.";
            await RefreshBatteryAsync(false);
        }

        private void CmbBatDeviceThreshold_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_batInit || _selectedBatId == null) return;
            if (CmbBatDeviceThreshold.SelectedItem is ComboBoxItem ci && int.TryParse(ci.Tag?.ToString(), out int v))
                _batteryService.SetDeviceThreshold(_selectedBatId, v == 0 ? null : v);
        }

        private void CmbBatThreshold_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_batInit) return;
            if (CmbBatThreshold.SelectedItem is ComboBoxItem ci && int.TryParse(ci.Tag?.ToString(), out int v))
            {
                _batteryService.Settings.LowThreshold = v;
                _batteryService.Save();
            }
        }

        private void CmbBatInterval_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_batInit) return;
            if (CmbBatInterval.SelectedItem is ComboBoxItem ci && int.TryParse(ci.Tag?.ToString(), out int v))
            {
                _batteryService.Settings.IntervalSeconds = v;
                _batteryService.Save();
                if (_batteryTimer != null)
                    _batteryTimer.Interval = TimeSpan.FromSeconds(Math.Max(15, v));
            }
        }

        private void ChkBatNotify_Click(object sender, RoutedEventArgs e)
        {
            if (_batInit) return;
            _batteryService.Settings.NotificationsEnabled = ChkBatNotify.IsChecked == true;
            _batteryService.Save();
        }
    }
}
