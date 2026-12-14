using System;
using System.Threading.Tasks;
using Sweeply.App.Models;

namespace Sweeply.App.Services
{
    /// <summary>
    /// Wersja open source: brak kluczy, serwera i aktywacji. Wszystkie funkcje są odblokowane,
    /// a klasa zachowuje tylko API używane przez resztę aplikacji.
    /// </summary>
    public class LicenseService
    {
        public const int MaxOfflineDays = 0;
        public static string DefaultServerUrl => Sweeply.App.Helpers.AppInfo.ServerUrl;
        public string ServerUrl { get; set; } = DefaultServerUrl;

        public LocalLicenseRecord CurrentLicense { get; } = new()
        {
            IsPro = true,
            PlanName = "Open source",
            KeyType = "OSS",
            IsPermanent = true,
            ExpiresAtUtc = DateTime.MaxValue
        };

        public string GetHardwareId() => Environment.MachineName;
        public bool IsLicenseActiveNow() => true;
        public LicenseStatus GetStatus() => new(LicenseState.Active, "Wersja open source – wszystkie funkcje odblokowane.", TimeSpan.Zero, TimeSpan.Zero);
        public static string FormatSpan(TimeSpan span) => span.TotalHours >= 1 ? $"{(int)span.TotalHours} godz. {span.Minutes} min" : $"{Math.Max(0, span.Minutes)} min";
        public void TouchClock() { }
        public bool HasFeature(string featureCode) => true;
        public Task<(bool Success, string Message)> ActivateOnlineAsync(string key, string? customServerUrl = null) => Task.FromResult((true, "Wersja open source nie wymaga klucza."));
        public Task<LicenseRefreshResult> VerifyOnlineAsync(string key, string? customServerUrl = null) => Task.FromResult(new LicenseRefreshResult(LicenseCheckOutcome.Confirmed, "OK"));
        public Task<LicenseRefreshResult> RefreshInBackgroundAsync() => Task.FromResult(new LicenseRefreshResult(LicenseCheckOutcome.Confirmed, "OK"));
        public void SaveDraftOrEnteredKey(string key) { }
        public void PrepareLicenseChange() { }
        public LocalLicenseRecord SnapshotLicense() => CurrentLicense;
        public void RestoreLicense(LocalLicenseRecord record) { }
        public static string MaskKey(string? key) => string.Empty;
        public bool IsAdminKeyActive() => false;
    }
}
