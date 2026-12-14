using System;
using System.IO;
using System.Diagnostics;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Sweeply.App.Helpers;
using Sweeply.App.Services;
using Button = System.Windows.Controls.Button;
using TextBox = System.Windows.Controls.TextBox;

namespace Sweeply.App
{
    /// <summary>Dodatki 2.3: sprawdzanie aktualizacji, okres probny, zgloszenie bledu, ostrzezenie o miejscu na dysku.</summary>
    public partial class MainWindow
    {
        private readonly OnlineService _online = new();
        private bool _updateAsked;

        /// <summary>Wywolywane po starcie - w tle, nigdy nie blokuje UI.</summary>
        private async Task RunStartupExtrasAsync()
        {
            try
            {
                WarnIfLowDisk();
                var upd = await _online.CheckUpdateAsync();
                if (upd != null && !_updateAsked)
                {
                    _updateAsked = true;
                    TxtStatus.Text = $"Dostępna nowa wersja Sweeply {upd.Version}";
                    string notes = string.IsNullOrWhiteSpace(upd.Notes) ? "" : "\n\n" + upd.Notes;
                    var ask = Sweeply.App.Helpers.SweeplyMsg.Show(
                        $"Dostępna jest nowa wersja Sweeply {upd.Version} (masz {OnlineService.CurrentVersionText}).{notes}\n\nOtworzyc stronę pobierania?",
                        "Aktualizacja", MessageBoxButton.YesNo, MessageBoxImage.Information);
                    if (ask == MessageBoxResult.Yes)
                        Process.Start(new ProcessStartInfo { FileName = upd.Url, UseShellExecute = true });
                }
            }
            catch { /* dodatki nie moga psuc startu */ }
        }

        private void WarnIfLowDisk()
        {
            try
            {
                string root = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) ?? "C:\\";
                var d = new DriveInfo(root);
                if (!d.IsReady || d.TotalSize == 0) return;
                double freePct = 100.0 * d.AvailableFreeSpace / d.TotalSize;
                if (freePct < 10)
                    TxtStatus.Text = $"Uwaga: na dysku {root} zostało tylko {freePct:0}% wolnego miejsca ({d.AvailableFreeSpace / 1073741824.0:0.0} GB) - uruchom czyszczenie.";
            }
            catch { }
        }

        private async void BtnTrial_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button b) b.IsEnabled = false;
            try
            {
                if (await _online.IsCardTrialAsync())
                {
                    Process.Start(new ProcessStartInfo { FileName = AppInfo.WebsiteUrl.TrimEnd('/') + "/?trial=1", UseShellExecute = true });
                    TxtStatus.Text = "Otwarto stronę próby Plus – po dodaniu karty klucz przyjdzie na e-mail.";
                    return;
                }
                SetBusy(true, "Pobieranie klucza próbnego...");
                var (ok, keyOrError) = await _online.StartTrialAsync(_licenseService.GetHardwareId(), Environment.MachineName);
                SetBusy(false, ok ? "Klucz próbny pobrany" : keyOrError);
                if (!ok)
                {
                    Sweeply.App.Helpers.SweeplyMsg.Show(keyOrError, "Okres próbny", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                TxtLicenseKey.Text = keyOrError;
                BtnActivateLicense_Click(BtnActivateLicense, new RoutedEventArgs());
            }
            finally { if (sender is Button b2) b2.IsEnabled = true; }
        }

        private async void BtnSendReport_Click(object sender, RoutedEventArgs e)
        {
            var win = new Window
            {
                Title = "Sweeply - zgłoś błąd lub pomysł",
                Width = 520, Height = 380, Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = (System.Windows.Media.Brush)FindResource("BgCard"), ResizeMode = ResizeMode.NoResize
            };
            var panel = new StackPanel { Margin = new Thickness(18) };
            var fg = (System.Windows.Media.Brush)FindResource("TextPrimary");
            panel.Children.Add(new TextBlock { Text = "Opisz problem (dołączymy wersje i informacje o systemie, bez klucza i plików):", Foreground = fg, TextWrapping = TextWrapping.Wrap });
            var msg = new TextBox { Height = 150, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            panel.Children.Add(msg);
            panel.Children.Add(new TextBlock { Text = "E-mail do odpowiedzi (opcjonalnie):", Foreground = fg });
            var mail = new TextBox { Margin = new Thickness(0, 6, 0, 12), Height = 28 };
            panel.Children.Add(mail);
            var send = new Button { Content = "Wyślij", Height = 36, Style = (Style)FindResource("PrimaryBtn") };
            panel.Children.Add(send);
            win.Content = panel;
            send.Click += async (_, _) =>
            {
                send.IsEnabled = false;
                string log = new StringBuilder()
                    .AppendLine($"App {OnlineService.CurrentVersionText}")
                    .AppendLine($"OS {Environment.OSVersion} / 64bit={Environment.Is64BitOperatingSystem}")
                    .AppendLine($"Plus={(_licenseService.IsLicenseActiveNow())}")
                    .AppendLine($"SimpleLook={_settings.SimpleLook}")
                    .ToString();
                bool ok = await _online.SendReportAsync(msg.Text, mail.Text, log);
                Sweeply.App.Helpers.SweeplyMsg.Show(win, ok ? "Dziękujemy! Zgłoszenie wysłane." : "Nie udało się wysłać (brak połączenia z serwerem).", "Sweeply");
                if (ok) win.Close(); else send.IsEnabled = true;
            };
            win.ShowDialog();
            await Task.CompletedTask;
        }
    }
}
