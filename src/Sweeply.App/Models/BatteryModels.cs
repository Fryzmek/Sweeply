using System;
using System.Collections.Generic;
using System.Windows.Media;

namespace Sweeply.App.Models
{
    public enum BatteryDeviceKind
    {
        Other,
        Mouse,
        Keyboard,
        Headset,
        Controller,
        Laptop
    }

    /// <summary>Pojedynczy odczyt z zrodla (Bluetooth, XInput, HID, system).</summary>
    public class BatteryReading
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public BatteryDeviceKind Kind { get; set; }
        public string Source { get; set; } = string.Empty;
        public int Percent { get; set; } = -1;
        public bool IsCharging { get; set; }
        public bool IsConnected { get; set; } = true;
        public string LevelLabel { get; set; } = string.Empty;
    }

    public class BatteryHistoryPoint
    {
        public DateTime T { get; set; }
        public int P { get; set; }
        public bool C { get; set; }
    }

    public class BatteryKnownDevice
    {
        public string Name { get; set; } = string.Empty;
        public BatteryDeviceKind Kind { get; set; }
        public string Source { get; set; } = string.Empty;
        public int LastPercent { get; set; } = -1;
        public bool LastCharging { get; set; }
        public DateTime LastSeenUtc { get; set; }
        public string LevelLabel { get; set; } = string.Empty;
    }

    public class BatteryDeviceOverride
    {
        public string? CustomName { get; set; }
        public bool Hidden { get; set; }
        public bool Tray { get; set; }
        public int? Threshold { get; set; }
    }

    public class BatterySettings
    {
        public int LowThreshold { get; set; } = 20;
        public int IntervalSeconds { get; set; } = 60;
        public bool NotificationsEnabled { get; set; } = true;
        public bool TrayEnabled { get; set; } = false;
    }

    public class BatteryStoreData
    {
        public BatterySettings Settings { get; set; } = new();
        public Dictionary<string, BatteryKnownDevice> Known { get; set; } = new();
        public Dictionary<string, BatteryDeviceOverride> Overrides { get; set; } = new();
        public Dictionary<string, List<BatteryHistoryPoint>> History { get; set; } = new();
    }

    public class BatteryAlert
    {
        public string DeviceName { get; set; } = string.Empty;
        public int Percent { get; set; }
    }

    /// <summary>Karta urzadzenia na pulpicie Baterie urzadzen.</summary>
    public class BatteryDeviceItem
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string OriginalName { get; set; } = string.Empty;
        public string GlyphText { get; set; } = "🔋";
        public int Percent { get; set; } = -1;
        public string PercentText { get; set; } = "--";
        public bool IsCharging { get; set; }
        public bool IsOff { get; set; }
        public bool IsHidden { get; set; }
        public bool ShowInApp => !IsHidden;
        public bool ShowInTray { get; set; }
        public string StatusText { get; set; } = string.Empty;
        public string TimeLeftText { get; set; } = string.Empty;
        public string LastReadingText { get; set; } = string.Empty;
        public string SourceText { get; set; } = string.Empty;
        public double? DrainPerHour { get; set; }
        public double? HoursLeft { get; set; }
        public DateTime? LastChargedUtc { get; set; }
        public int? DeviceThreshold { get; set; }
        public double CardOpacity { get; set; } = 1.0;
        public Geometry RingGeometry { get; set; } = Geometry.Empty;
        public System.Windows.Media.Brush RingBrush { get; set; } = System.Windows.Media.Brushes.Gray;
        public PointCollection SparkPoints { get; set; } = new();
    }

    public class BatteryRefreshResult
    {
        public List<BatteryDeviceItem> Visible { get; set; } = new();
        public List<BatteryDeviceItem> Hidden { get; set; } = new();
        public List<BatteryDeviceItem> All { get; set; } = new();
        public List<BatteryAlert> Alerts { get; set; } = new();
        public string Overview { get; set; } = string.Empty;
        public string? Warning { get; set; }
    }
}
