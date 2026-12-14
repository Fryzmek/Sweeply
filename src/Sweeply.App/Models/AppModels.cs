using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Sweeply.App.Models
{
    public class NotifyBase : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public class DiskDriveInfoItem
    {
        public string DriveName { get; set; } = string.Empty;
        public string VolumeLabel { get; set; } = string.Empty;
        public string DriveFormat { get; set; } = string.Empty;
        public string TotalFormatted { get; set; } = string.Empty;
        public string FreeFormatted { get; set; } = string.Empty;
        public string UsedFormatted { get; set; } = string.Empty;
        public double UsedPercent { get; set; }
        public string DisplayText { get; set; } = string.Empty;
    }

    public class DiskNodeItem : NotifyBase
    {
        private bool _isExpanded;
        public string Name { get; set; } = string.Empty;
        public string FullPath { get; set; } = string.Empty;
        public long SizeBytes { get; set; }
        public string FormattedSize { get; set; } = string.Empty;
        public double Percentage { get; set; }
        public bool IsFolder { get; set; }
        public int FileCount { get; set; }
        public int FolderCount { get; set; }
        public string FileTypeLabel { get; set; } = string.Empty;
        public string LastModifiedText { get; set; } = string.Empty;
        public ObservableCollection<DiskNodeItem> Children { get; set; } = new();

        public bool IsExpanded
        {
            get => _isExpanded;
            set { _isExpanded = value; OnPropertyChanged(); }
        }
    }

    public class DirStat
    {
        public long Size;
        public int Files;
        public int Folders;
    }

    /// <summary>Indeks rozmiarow folderow zbudowany jednym przebiegiem skanowania - pozwala natychmiast przegladac dysk.</summary>
    public class DiskIndex
    {
        public string Root { get; }
        public System.Collections.Concurrent.ConcurrentDictionary<string, DirStat> Stats { get; } = new(StringComparer.OrdinalIgnoreCase);
        public DiskIndex(string root) => Root = root;
        public long TotalSize => Stats.TryGetValue(Root, out var s) ? s.Size : 0;
        public int TotalFiles => Stats.TryGetValue(Root, out var s) ? s.Files : 0;
        public int TotalFolders => Stats.TryGetValue(Root, out var s) ? s.Folders : 0;
    }

    /// <summary>Wiersz przegladarki dysku: folder albo plik.</summary>
    public class DiskEntryItem : NotifyBase
    {
        private bool _isSelected;
        public string Name { get; set; } = string.Empty;
        public string FullPath { get; set; } = string.Empty;
        public bool IsFolder { get; set; }
        public string Glyph => IsFolder ? "📁" : "📄";
        public long SizeBytes { get; set; }
        public string FormattedSize { get; set; } = string.Empty;
        public double Percentage { get; set; }
        public int FileCount { get; set; }
        public string FileCountText => IsFolder ? $"{FileCount} pl." : string.Empty;
        public string TypeLabel { get; set; } = string.Empty;
        public string ModifiedText { get; set; } = string.Empty;
        public bool IsSelected
        {
            get => _isSelected;
            set { _isSelected = value; OnPropertyChanged(); }
        }
    }

    public class JunkCleanItem : NotifyBase
    {
        private bool _isSelected = true;
        public string Category { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Path { get; set; } = string.Empty;
        public long SizeBytes { get; set; }
        public string FormattedSize { get; set; } = string.Empty;
        public int FilesCount { get; set; }

        public bool IsSelected
        {
            get => _isSelected;
            set { _isSelected = value; OnPropertyChanged(); }
        }
    }

    public class StartupEntryItem : NotifyBase
    {
        private bool _isEnabled;
        private bool _isCheckedForAction;

        public string Name { get; set; } = string.Empty;
        public string Command { get; set; } = string.Empty;
        public string Location { get; set; } = string.Empty;
        public string RegistrySubKey { get; set; } = string.Empty;
        public bool IsCurrentUser { get; set; }

        public bool IsEnabled
        {
            get => _isEnabled;
            set { _isEnabled = value; OnPropertyChanged(); }
        }

        public bool IsCheckedForAction
        {
            get => _isCheckedForAction;
            set { _isCheckedForAction = value; OnPropertyChanged(); }
        }
    }

    public class InstalledProgramItem : NotifyBase
    {
        private bool _isSelectedForUninstall;

        public string DisplayName { get; set; } = string.Empty;
        public string Publisher { get; set; } = string.Empty;
        public string DisplayVersion { get; set; } = string.Empty;
        public string InstallDate { get; set; } = string.Empty;
        public string UninstallString { get; set; } = string.Empty;
        public string InstallLocation { get; set; } = string.Empty;
        public string EstimatedSize { get; set; } = string.Empty;
        public long SizeBytes { get; set; }
        public DateTime? InstalledOn { get; set; }
        /// <summary>Skąd pochodzi wpis: Windows, Steam, Epic Games, Sklep Microsoft.</summary>
        public string Source { get; set; } = "Windows";
        public bool RegistryIsUser { get; set; }
        public string RegistrySubKey { get; set; } = string.Empty;
        public string ExternalId { get; set; } = string.Empty;       // Steam AppId / nazwa pakietu Store
        public string ManifestPath { get; set; } = string.Empty;     // Epic: plik .item
        public string InstallDateText => InstalledOn?.ToString("yyyy-MM-dd") ?? "-";
        public string Initial => string.IsNullOrWhiteSpace(DisplayName) ? "?" : DisplayName.Trim()[..1].ToUpperInvariant();

        public bool IsSelectedForUninstall
        {
            get => _isSelectedForUninstall;
            set { _isSelectedForUninstall = value; OnPropertyChanged(); }
        }
    }

    public class DuplicateFileItem : NotifyBase
    {
        private bool _isSelected;
        public string GroupHash { get; set; } = string.Empty;
        public string FileName { get; set; } = string.Empty;
        public string FullPath { get; set; } = string.Empty;
        public long SizeBytes { get; set; }
        public string FormattedSize { get; set; } = string.Empty;
        public DateTime LastModified { get; set; }

        public bool IsSelected
        {
            get => _isSelected;
            set { _isSelected = value; OnPropertyChanged(); }
        }
    }

    public class RegistryIssueItem : NotifyBase
    {
        private bool _isSelected = true;
        public string IssueType { get; set; } = string.Empty;
        public string KeyPath { get; set; } = string.Empty;
        public string ValueName { get; set; } = string.Empty;
        public string InvalidData { get; set; } = string.Empty;
        public bool IsCurrentUser { get; set; }

        public bool IsSelected
        {
            get => _isSelected;
            set { _isSelected = value; OnPropertyChanged(); }
        }
    }

    public class AppSettingsModel
    {
        public bool MinimizeToTray { get; set; } = true;
        public bool RunOnWindowsStartup { get; set; } = false;
        public string ThemeMode { get; set; } = "Dark";
        public string LanguageCode { get; set; } = "pl";
        public string AutoCleanSchedule { get; set; } = "Off";
        public DateTime LastAutoCleanUtc { get; set; } = DateTime.MinValue;
        public string AutoRegistrySchedule { get; set; } = "Off";
        public DateTime LastAutoRegistryUtc { get; set; } = DateTime.MinValue;
        public bool ConfirmBeforeDelete { get; set; } = true;
        public bool AutoRefreshStartup { get; set; } = true;
        public bool GateSeen { get; set; } = false;
        public bool HadLicense { get; set; } = false;
        public bool SimpleLook { get; set; } = false;
        public long TotalFreedBytes { get; set; } = 0;
        public List<string> ExcludedPaths { get; set; } = new();
        public List<ActionLogEntry> PersistedLogs { get; set; } = new();
    }

    public class LocalLicenseRecord
    {
        public string LicenseKey { get; set; } = string.Empty;
        public string HardwareId { get; set; } = string.Empty;
        public bool IsPro { get; set; }
        public string PlanName { get; set; } = "FREE";
        public string KeyType { get; set; } = "USER";
        public string AdminSignature { get; set; } = string.Empty;
        public DateTime ExpiresAtUtc { get; set; }
        public bool IsPermanent { get; set; }
        public DateTime LastCheckedUtc { get; set; }
        public DateTime LastSeenUtc { get; set; }
        public string RevokedReason { get; set; } = string.Empty;
        public string RevokedMessage { get; set; } = string.Empty;
        public List<string> UnlockedFeatures { get; set; } = new();
    }

    public class LicenseVerifyRequest
    {
        public string LicenseKey { get; set; } = string.Empty;
        public string HardwareId { get; set; } = string.Empty;
        public string MachineName { get; set; } = string.Empty;
    }

    public class LicenseVerifyResponse
    {
        public bool Valid { get; set; }
        public string Message { get; set; } = string.Empty;
        public string PlanName { get; set; } = "FREE";
        public string KeyType { get; set; } = "USER";
        public string AdminSignature { get; set; } = string.Empty;
        public DateTime ExpiresAtUtc { get; set; }
        public bool IsPermanent { get; set; }
        public List<string> Features { get; set; } = new();
    }
}

    public class TopFolderStatItem
    {
        public string Name { get; set; } = string.Empty;
        public string FullPath { get; set; } = string.Empty;
        public string FormattedSize { get; set; } = string.Empty;
        public double Percentage { get; set; }
        public int FileCount { get; set; }
    }


    public class RegistryBackupItem
    {
        public string FileName { get; set; } = string.Empty;
        public string FullPath { get; set; } = string.Empty;
        public int SequenceNumber { get; set; }
        public DateTime LastWriteUtc { get; set; }
    }

    public class ActionLogEntry
    {
        public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;
        public string Module { get; set; } = string.Empty;
        public string Action { get; set; } = string.Empty;
        public string Details { get; set; } = string.Empty;
    }
