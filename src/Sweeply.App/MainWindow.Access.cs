using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Input;
using Sweeply.App.Helpers;
using Sweeply.App.Models;

namespace Sweeply.App
{
    public partial class MainWindow
    {
        private AccessMode _accessMode = AccessMode.Standard;

        private static readonly Dictionary<string, string> ProModuleGlyphs = new()
        {
            ["Battery"] = "🔋",
            ["Dupes"] = "🧬",
            ["Registry"] = "🧩",
            ["Drivers"] = "🔧"
        };

        private static bool IsProModule(string tag) => ProModuleGlyphs.ContainsKey(tag);

        /// <summary>Panel wyboru trybu pokazuje sie tylko: przy pierwszym uruchomieniu bez licencji oraz gdy licencja wygasla.</summary>
        private void DecideStartupAccess()
        {
            bool licensed = _licenseService.IsLicenseActiveNow();

            if (licensed)
            {
                if (!_settings.HadLicense)
                {
                    _settings.HadLicense = true;
                    _settings.GateSeen = true;
                    _settingsService.SaveSettings(_settings);
                }
                EnterAccessMode(AccessMode.Pro);
                return;
            }

            _accessMode = AccessMode.Standard;
            UpdateAccessUi();

            if (_settings.HadLicense)
            {
                // licencja byla, a juz jej nie ma -> wygasla / zablokowana
                _settings.HadLicense = false;
                _settingsService.SaveSettings(_settings);
                var st = _licenseService.GetStatus();
                ShowAccessGate("Twoja licencja Plus wygasła lub jest nieaktywna. " + st.Message);
            }
            else if (!_settings.GateSeen)
            {
                ShowAccessGate(null);
            }
        }

        // ---------- Ekran wyboru dostepu ----------

        private void ShowAccessGate(string? notice)
        {
            if (string.IsNullOrWhiteSpace(notice))
            {
                TxtGateNotice.Visibility = Visibility.Collapsed;
            }
            else
            {
                TxtGateNotice.Text = notice;
                TxtGateNotice.Visibility = Visibility.Visible;
            }

            RefreshAccessGate();
            AccessGate.Opacity = 0;
            AccessGate.Visibility = Visibility.Visible;
            if (_settings.SimpleLook) AccessGate.Opacity = 1;
            else AccessGate.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
        }

        private void HideAccessGate()
        {
            if (_settings.SimpleLook) { AccessGate.Visibility = Visibility.Collapsed; return; }
            var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(180));
            fade.Completed += (_, _) => AccessGate.Visibility = Visibility.Collapsed;
            AccessGate.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        private void RefreshAccessGate()
        {
            bool licensed = _licenseService.IsLicenseActiveNow();
            var lic = _licenseService.CurrentLicense;
            var status = _licenseService.GetStatus();

            BtnGatePro.Visibility = licensed ? Visibility.Visible : Visibility.Collapsed;
            BtnGateBuy.Visibility = licensed ? Visibility.Collapsed : Visibility.Visible;
            BtnGateHaveKey.Visibility = licensed ? Visibility.Collapsed : Visibility.Visible;

            if (licensed && lic != null)
            {
                string until = lic.IsPermanent ? "bezterminowo" : $"do {lic.ExpiresAtUtc.ToLocalTime():yyyy-MM-dd}";
                TxtGateProTitle.Text = "Sweeply Plus";
                TxtGateProDesc.Text = "Masz aktywna licencje. Wejdź z pełnym dostępem do wszystkich funkcji Plus.";
                TxtGateProStatus.Text = $"✓ Licencja {lic.PlanName} aktywna ({until})";
                TxtGateProStatus.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "SuccessBrush");
            }
            else
            {
                TxtGateProTitle.Text = "Zakup Sweeply Plus";
                TxtGateProDesc.Text = "Odblokuj Baterie urządzeń oraz pozostałe funkcje Plus. Dostęp zwykły zostaje darmowy.";
                bool hasSavedKey = !string.IsNullOrWhiteSpace(lic?.LicenseKey);
                TxtGateProStatus.Text = hasSavedKey && status.State != LicenseState.Free ? status.Message : string.Empty;
                TxtGateProStatus.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "AccentGold");
            }
        }

        private void AccessGate_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && e.OriginalSource == AccessGate)
            {
                try { DragMove(); } catch { }
            }
        }

        private void BtnGateStandard_Click(object sender, RoutedEventArgs e) => EnterAccessMode(AccessMode.Standard);

        private void BtnGatePro_Click(object sender, RoutedEventArgs e)
        {
            if (!_licenseService.IsLicenseActiveNow())
            {
                RefreshAccessGate();
                TxtGateNotice.Text = "Licencja Plus nie jest aktywna. Wpisz klucz albo kup Sweeply Plus.";
                TxtGateNotice.Visibility = Visibility.Visible;
                return;
            }
            EnterAccessMode(AccessMode.Pro);
        }

        private void BtnGateBuy_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = AppInfo.PurchaseUrl, UseShellExecute = true });
                RecordActionLog("Licencja", "Zakup", "Otwarto stronę zakupu Sweeply Plus.");
                TxtGateNotice.Text = "Po zakupie wybierz 'Mam juz klucz - aktywuj' i wpisz otrzymany klucz.";
                TxtGateNotice.Visibility = Visibility.Visible;
            }
            catch (Exception ex)
            {
                TxtGateNotice.Text = $"Nie udało się otworzyć strony zakupu ({AppInfo.PurchaseUrl}): {ex.Message}";
                TxtGateNotice.Visibility = Visibility.Visible;
            }
        }

        private void BtnGateHaveKey_Click(object sender, RoutedEventArgs e)
        {
            EnterAccessMode(AccessMode.Standard);
            SwitchToView("License", recordHistory: true);
        }

        private void EnterAccessMode(AccessMode mode)
        {
            _accessMode = mode;
            if (!_settings.GateSeen)
            {
                _settings.GateSeen = true;
                _settingsService.SaveSettings(_settings);
            }
            HideAccessGate();
            UpdateAccessUi();

            if (mode == AccessMode.Pro)
            {
                StartBatteryMonitoring();
                TxtStatus.Text = "Tryb Plus: dostępne wszystkie funkcje.";
            }
            else
            {
                StopBatteryMonitoring();
                if (IsProModule(_currentViewTag))
                    SwitchToView("Home", recordHistory: true);
                TxtStatus.Text = "Tryb zwykły: funkcje Plus sa zablokowane.";
            }

            RecordActionLog("Dostęp", "Wybór trybu", mode == AccessMode.Pro ? "Plus" : "Zwykły");
        }

        private void UpdateAccessUi()
        {
            bool pro = _accessMode == AccessMode.Pro;
            bool licensed = _licenseService.IsLicenseActiveNow();

            if (PlanBadgeText != null)
            {
                if (pro && licensed)
                {
                    PlanBadgeText.Text = $"TRYB PLUS · {_licenseService.CurrentLicense?.PlanName}";
                    PlanBadgeText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "SuccessBrush");
                }
                else if (licensed)
                {
                    PlanBadgeText.Text = "TRYB ZWYKŁY · PLUS DOSTĘPNE";
                    PlanBadgeText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "AccentGlow");
                }
                else
                {
                    PlanBadgeText.Text = "TRYB ZWYKŁY";
                    PlanBadgeText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "AccentGold");
                }
            }

            SetProGlyph(BtnNavBattery, "Battery", pro);
            SetProGlyph(BtnNavDupes, "Dupes", pro);
            SetProGlyph(BtnNavReg, "Registry", pro);
            SetProGlyph(BtnNavDrivers, "Drivers", pro);
            SetProGlyph(TileBattery, "Battery", pro);

            if (TxtNavSectionPro != null)
                TxtNavSectionPro.Text = pro ? "SWEEPLY PLUS" : "SWEEPLY PLUS · ZABLOKOWANE";
        }

        private static void SetProGlyph(System.Windows.DependencyObject? element, string module, bool unlocked)
        {
            if (element == null) return;
            NavIcon.SetGlyph(element, unlocked ? ProModuleGlyphs[module] : "🔒");
        }
    }
}
