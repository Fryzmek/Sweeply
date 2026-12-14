using System;

namespace Sweeply.App.Models
{
    public enum AccessMode
    {
        Standard,
        Pro
    }

    public enum LicenseState
    {
        Free,
        Active,
        Expired,
        Blocked,
        Rejected,
        OfflineLimitExceeded,
        ClockTampered,
        HardwareMismatch
    }

    public enum LicenseCheckOutcome
    {
        Confirmed,
        Rejected,
        Unreachable,
        ServerError,
        NoKey
    }

    public record LicenseStatus(LicenseState State, string Message, TimeSpan OfflineFor, TimeSpan OfflineRemaining);

    public record LicenseRefreshResult(LicenseCheckOutcome Outcome, string Message);
}
