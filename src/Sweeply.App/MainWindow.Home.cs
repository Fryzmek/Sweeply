using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Sweeply.App.Helpers;
using Sweeply.App.Models;
using Sweeply.App.Services;

namespace Sweeply.App
{
    public partial class MainWindow
    {
        private System.Windows.Controls.Button[] NavButtons => new[]
        {
            BtnNavHome, BtnNavDisk, BtnNavClean, BtnNavStartup, BtnNavApps, BtnNavDupes, BtnNavReg,
            BtnNavDrivers, BtnNavTools, BtnNavBattery, BtnNavSettings, BtnNavLicense, BtnNavAdminPanel
        };

        private void UpdateNavHighlight(string activeTag)
        {
            foreach (var btn in NavButtons)
            {
                if (btn == null) continue;
                bool active = string.Equals(btn.Tag?.ToString(), activeTag, StringComparison.Ordinal);
                if (active)
                {
                    btn.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "NavActiveBrush");
                    btn.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "TextPrimary");
                }
                else
                {
                    btn.ClearValue(System.Windows.Controls.Control.BackgroundProperty);
                    btn.ClearValue(System.Windows.Controls.Control.ForegroundProperty);
                }
            }
        }

        private void HomeTile_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not System.Windows.Controls.Button btn || btn.Tag is not string tag) return;

            if (tag.StartsWith("Tool:", StringComparison.Ordinal))
            {
                SwitchToView("Tools", recordHistory: true);
                OpenTool(tag.Substring(5));
            }
            else
            {
                SwitchToView(tag, recordHistory: true);
            }
        }

        private void RefreshHomeDashboard()
        {
            try
            {
                TxtHomeGreeting.Text = $"Witaj, {Environment.UserName}";
                UpdateHomeFreedText();

                var mem = _processService.GetMemoryInfo();
                if (mem.TotalBytes > 0)
                {
                    TxtHomeRam.Text = $"{FormatHelper.FormatBytes(mem.UsedBytes)} / {FormatHelper.FormatBytes(mem.TotalBytes)}  ({mem.UsedPercent:0}%)";
                    HomeRamBar.Value = Math.Clamp(mem.UsedPercent, 0, 100);
                }

                try
                {
                    string root = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
                    var drive = new DriveInfo(root);
                    if (drive.IsReady)
                    {
                        long used = drive.TotalSize - drive.AvailableFreeSpace;
                        double pct = drive.TotalSize <= 0 ? 0 : used * 100.0 / drive.TotalSize;
                        TxtHomeDisk.Text = $"{FormatHelper.FormatBytes(drive.AvailableFreeSpace)} wolne z {FormatHelper.FormatBytes(drive.TotalSize)}";
                        HomeDiskBar.Value = Math.Clamp(pct, 0, 100);
                    }
                }
                catch { }

                var status = _licenseService.GetStatus();
                var lic = _licenseService.CurrentLicense;
                TxtHomeLicense.Text = status.State == LicenseState.Active
                    ? $"Plus · {lic?.PlanName}"
                    : status.State == LicenseState.Free ? "Edycja podstawowa" : "Nieaktywna";

                TxtHomeGaming.Text = _gamingService.LoadState() != null ? "AKTYWNY" : "Wyłączony";
            }
            catch { }
        }
    }
}
