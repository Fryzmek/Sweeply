using System;
using System.Collections.Generic;

namespace Sweeply.App.Models
{
    public class ProcessInfoItem
    {
        public int Pid { get; set; }
        public string Name { get; set; } = string.Empty;
        public string WindowTitle { get; set; } = string.Empty;
        public long MemoryBytes { get; set; }
        public string FormattedMemory { get; set; } = string.Empty;
        public double CpuPercent { get; set; }
        public string CpuText { get; set; } = string.Empty;
        public bool IsProtected { get; set; }
        public string StatusText { get; set; } = string.Empty;
        public DateTime StartTimeUtc { get; set; }
    }

    public class SystemMemoryInfo
    {
        public long TotalBytes { get; set; }
        public long AvailableBytes { get; set; }
        public long UsedBytes => TotalBytes - AvailableBytes;
        public double UsedPercent => TotalBytes <= 0 ? 0 : UsedBytes * 100.0 / TotalBytes;
    }

    public class EmptyFolderItem : NotifyBase
    {
        private bool _isSelected = true;
        public string Name { get; set; } = string.Empty;
        public string FullPath { get; set; } = string.Empty;
        public bool IsSelected
        {
            get => _isSelected;
            set { _isSelected = value; OnPropertyChanged(); }
        }
    }

    public class LargeFileItem
    {
        public string FileName { get; set; } = string.Empty;
        public string FullPath { get; set; } = string.Empty;
        public string Extension { get; set; } = string.Empty;
        public long SizeBytes { get; set; }
        public string FormattedSize { get; set; } = string.Empty;
        public DateTime LastModified { get; set; }
        public string LastModifiedText { get; set; } = string.Empty;
    }

    public class BrowserCacheItem : NotifyBase
    {
        private bool _isSelected = true;
        public string Browser { get; set; } = string.Empty;
        public int ProfilesCount { get; set; }
        public long SizeBytes { get; set; }
        public string FormattedSize { get; set; } = string.Empty;
        public int FilesCount { get; set; }
        public bool IsRunning { get; set; }
        public string StatusText { get; set; } = string.Empty;
        public List<string> CachePaths { get; set; } = new();
        public string[] ProcessNames { get; set; } = Array.Empty<string>();

        public bool IsSelected
        {
            get => _isSelected;
            set { _isSelected = value; OnPropertyChanged(); }
        }
    }

    public class GamingCandidateItem : NotifyBase
    {
        private bool _isSelected = true;
        public string ProcessName { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public int InstanceCount { get; set; }
        public long MemoryBytes { get; set; }
        public string FormattedMemory { get; set; } = string.Empty;
        public string ExePath { get; set; } = string.Empty;
        public string Group { get; set; } = "Tło";

        public bool IsSelected
        {
            get => _isSelected;
            set { _isSelected = value; OnPropertyChanged(); }
        }
    }

    public class GamingProfileState
    {
        public DateTime ActivatedAtUtc { get; set; }
        public List<GamingStoppedApp> StoppedApps { get; set; } = new();
        public string? PreviousPowerPlan { get; set; }
        public bool NotificationsMuted { get; set; }
        public int? PreviousToastEnabled { get; set; }
        public bool GameModeSet { get; set; }
        public int? PreviousAutoGameMode { get; set; }
    }

    public class GamingStoppedApp
    {
        public string ProcessName { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string ExePath { get; set; } = string.Empty;
    }

    public class FileTypeStatItem
    {
        public string Category { get; set; } = string.Empty;
        public long SizeBytes { get; set; }
        public string FormattedSize { get; set; } = string.Empty;
        public int FileCount { get; set; }
        public double Percentage { get; set; }
        public string TopExtensions { get; set; } = string.Empty;
    }

    public class BrokenShortcutItem : NotifyBase
    {
        private bool _isSelected = true;
        public string Name { get; set; } = string.Empty;
        public string ShortcutPath { get; set; } = string.Empty;
        public string TargetPath { get; set; } = string.Empty;
        public string Reason { get; set; } = string.Empty;

        public bool IsSelected
        {
            get => _isSelected;
            set { _isSelected = value; OnPropertyChanged(); }
        }
    }

    public class UserFolderStatItem
    {
        public string Name { get; set; } = string.Empty;
        public string FullPath { get; set; } = string.Empty;
        public long SizeBytes { get; set; }
        public string FormattedSize { get; set; } = string.Empty;
        public int FileCount { get; set; }
        public double Percentage { get; set; }
    }

    public class ShellCacheFileItem
    {
        public string Name { get; set; } = string.Empty;
        public string FullPath { get; set; } = string.Empty;
        public long SizeBytes { get; set; }
        public string FormattedSize { get; set; } = string.Empty;
        public string Kind { get; set; } = string.Empty;
    }
}
