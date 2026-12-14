using System;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Sweeply.App.Helpers;
using Sweeply.App.Models;

namespace Sweeply.App
{
    public partial class MainWindow
    {
        private LicenseState _lastLicenseState = LicenseState.Free;
        private bool _licenseServerReachable = true;
        private CancellationTokenSource? _netDebounceCts;
        private bool _licenseWatchStarted;

        private void StartLicenseWatch()
        {
            if (_licenseWatchStarted) return;
            _licenseWatchStarted = true;

            _lastLicenseState = _licenseService.GetStatus().State;
            NetworkChange.NetworkAvailabilityChanged += OnNetworkAvailabilityChanged;
            NetworkChange.NetworkAddressChanged += OnNetworkAddressChanged;
            Closed += (_, _) => StopLicenseWatch();
        }

        private void StopLicenseWatch()
        {
            NetworkChange.NetworkAvailabilityChanged -= OnNetworkAvailabilityChanged;
            NetworkChange.NetworkAddressChanged -= OnNetworkAddressChanged;
            _netDebounceCts?.Cancel();
        }

        private void OnNetworkAvailabilityChanged(object? sender, NetworkAvailabilityEventArgs e)
        {
            if (e.IsAvailable)
                ScheduleImmediateLicenseCheck();
        }

        private void OnNetworkAddressChanged(object? sender, EventArgs e) => ScheduleImmediateLicenseCheck();

        private async void ScheduleImmediateLicenseCheck()
        {
            _netDebounceCts?.Cancel();
            var cts = new CancellationTokenSource();
            _netDebounceCts = cts;

            try
            {
                await Task.Delay(1500, cts.Token);
                for (int attempt = 0; attempt < 4; attempt++)
                {
                    var pending = await Dispatcher.InvokeAsync(() => RunLicenseCheckAsync());
                    var result = await pending;
                    if (result == null || result.Outcome != LicenseCheckOutcome.Unreachable)
                        break;
                    await Task.Delay(TimeSpan.FromSeconds(4), cts.Token);
                }
            }
            catch (OperationCanceledException) { }
            catch { }
        }

        private async Task<LicenseRefreshResult?> RunLicenseCheckAsync()
        {
            if (_isSyncing) return null;
            _isSyncing = true;
            try
            {
                var result = await _licenseService.RefreshInBackgroundAsync();
                HandleLicenseRefreshResult(result);
                return result;
            }
            finally
            {
                _isSyncing = false;
            }
        }

        private void HandleLicenseRefreshResult(LicenseRefreshResult result)
        {
            RefreshLicenseUi();
            if (_currentViewTag == "Home")
                RefreshHomeDashboard();
            var status = _licenseService.GetStatus();

            if (result.Outcome != LicenseCheckOutcome.NoKey)
            {
                bool reachable = result.Outcome != LicenseCheckOutcome.Unreachable;
                if (!reachable && _licenseServerReachable)
                {
                    TxtStatus.Text = status.State == LicenseState.Active
                        ? $"Brak połączenia z serwerem licencji - tryb offline. {status.Message}"
                        : "Brak połączenia z serwerem licencji.";
                    RecordActionLog("Licencja", "Offline", "Utracono połączenie z serwerem licencji.");
                }
                else if (reachable && !_licenseServerReachable)
                {
                    TxtStatus.Text = "Połączenie z serwerem licencji przywrócone - status klucza sprawdzony.";
                    RecordActionLog("Licencja", "Online", "Przywrócono połączenie, klucz sprawdzony natychmiast.");
                }
                _licenseServerReachable = reachable;
            }

            if (status.State != _lastLicenseState)
            {
                var previous = _lastLicenseState;
                _lastLicenseState = status.State;
                OnLicenseStateChanged(previous, status);
            }
        }

        private void OnLicenseStateChanged(LicenseState previous, LicenseStatus status)
        {
            RecordActionLog("Licencja", "Zmiana stanu", $"{previous} -> {status.State}: {status.Message}");
            bool keyExpired = status.State == LicenseState.Expired;

            bool wasActive = previous == LicenseState.Active;
            bool isActive = status.State == LicenseState.Active;

            if (wasActive && !isActive)
            {
                string title = status.State switch
                {
                    LicenseState.Blocked => "Klucz zablokowany",
                    LicenseState.Expired => "Licencja wygasła",
                    LicenseState.OfflineLimitExceeded => "Limit pracy offline",
                    LicenseState.ClockTampered => "Wykryto zmianę zegara",
                    LicenseState.HardwareMismatch => "Inny komputer",
                    _ => "Licencja nieaktywna"
                };

                if (_accessMode == AccessMode.Pro)
                {
                    _accessMode = AccessMode.Standard;
                    StopBatteryMonitoring();
                    UpdateAccessUi();
                }
                if (_settings.HadLicense)
                {
                    _settings.HadLicense = false;
                    _settingsService.SaveSettings(_settings);
                }

                if (_currentViewTag is "Dupes" or "Registry" or "Drivers" or "AdminPanel" or "Battery")
                    SwitchToView("Disk", recordHistory: true);

                TxtStatus.Text = $"{title}: funkcje Plus zostały wyłączone.";
                ShowUnlockModal(title, status.Message);
            }
            else if (!wasActive && isActive)
            {
                TxtStatus.Text = "Licencja Plus potwierdzona przez serwer.";
                _settings.HadLicense = true;
                _settingsService.SaveSettings(_settings);
                if (AccessGate.Visibility == Visibility.Visible) HideAccessGate();
                EnterAccessMode(AccessMode.Pro);
            }

            if (keyExpired) ClearExpiredKey();
        }

        /// <summary>Wygasly klucz znika z aplikacji - pole klucza zostaje puste i mozna wpisac nowy.</summary>
        private void ClearExpiredKey()
        {
            try
            {
                _licenseService.PrepareLicenseChange();
                if (TxtLicenseKey != null) TxtLicenseKey.Text = string.Empty;
                RecordActionLog("Licencja", "Klucz usunięty", "Klucz wygasł - usunięto go z aplikacji.");
                RefreshLicenseUi();
            }
            catch { }
        }

        // ---------- adres serwera licencji ----------

        private static string ServerUrlFilePath()
            => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sweeply", "server.url");

        private void LoadServerUrlUi()
        {
            try
            {
                if (TxtServerUrl == null || TxtServerUrl.IsKeyboardFocusWithin) return;
                TxtServerUrl.Text = AppInfo.ServerUrl;
                TxtServerInfo.Text = System.IO.File.Exists(ServerUrlFilePath()) ? "Używany jest własny adres serwera." : "Używany jest domyślny serwer Sweeply.";
            }
            catch { }
        }

        private async void BtnServerSave_Click(object sender, RoutedEventArgs e)
        {
            string url = TxtServerUrl.Text.Trim().TrimEnd('/');
            if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                TxtServerInfo.Text = "Adres musi zaczynać się od http:// lub https://";
                return;
            }
            try
            {
                string path = ServerUrlFilePath();
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
                System.IO.File.WriteAllText(path, url);
                _licenseService.ServerUrl = url;
                TxtServerInfo.Text = "Zapisano. Sprawdzam połączenie…";
                var r = await _licenseService.RefreshInBackgroundAsync();
                HandleLicenseRefreshResult(r);
                TxtServerInfo.Text = r.Outcome == LicenseCheckOutcome.Unreachable ? "Zapisano, ale serwer nie odpowiada pod tym adresem." : "Zapisano. Serwer odpowiada.";
            }
            catch (Exception ex) { TxtServerInfo.Text = "Nie udało się zapisać: " + ex.Message; }
        }

        private void BtnServerDefault_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (System.IO.File.Exists(ServerUrlFilePath())) System.IO.File.Delete(ServerUrlFilePath());
                _licenseService.ServerUrl = AppInfo.ServerUrl;
                TxtServerUrl.Text = AppInfo.ServerUrl;
                TxtServerInfo.Text = "Przywrócono domyślny serwer Sweeply.";
            }
            catch (Exception ex) { TxtServerInfo.Text = "Błąd: " + ex.Message; }
        }
    }
}
