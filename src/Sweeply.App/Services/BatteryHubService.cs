using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using Sweeply.App.Models;

namespace Sweeply.App.Services
{
    /// <summary>
    /// Baterie urzadzen: laczy odczyty z wielu zrodel, prowadzi historie, szacuje czas pracy, rozpoznaje urzadzenia
    /// wylaczone/uspione i wylicza alerty niskiego poziomu baterii.
    /// </summary>
    public class BatteryHubService
    {
        private const int MaxPointsPerDevice = 4000;
        private static readonly TimeSpan HistoryRetention = TimeSpan.FromDays(7);
        private static readonly TimeSpan MinPointSpacing = TimeSpan.FromSeconds(50);

        private readonly BatteryReaderService _reader = new();
        private readonly string _storePath;
        private readonly HashSet<string> _alerted = new();
        private readonly object _lock = new();
        private BatteryStoreData _data;

        public BatteryHubService()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sweeply");
            Directory.CreateDirectory(dir);
            _storePath = Path.Combine(dir, "battery_hub.json");
            _data = Load();
        }

        public BatterySettings Settings => _data.Settings;

        private BatteryStoreData Load()
        {
            try
            {
                if (File.Exists(_storePath))
                    return JsonSerializer.Deserialize<BatteryStoreData>(File.ReadAllText(_storePath)) ?? new BatteryStoreData();
            }
            catch { }
            return new BatteryStoreData();
        }

        public void Save()
        {
            try
            {
                lock (_lock)
                {
                    string tmp = _storePath + ".tmp";
                    File.WriteAllText(tmp, JsonSerializer.Serialize(_data));
                    File.Move(tmp, _storePath, true);
                }
            }
            catch { }
        }

        public void SetCustomName(string id, string? name)
        {
            var o = GetOverride(id);
            o.CustomName = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
            Save();
        }

        public void SetHidden(string id, bool hidden)
        {
            GetOverride(id).Hidden = hidden;
            Save();
        }

        public void SetTray(string id, bool tray)
        {
            GetOverride(id).Tray = tray;
            Save();
        }

        public void SetDeviceThreshold(string id, int? threshold)
        {
            GetOverride(id).Threshold = threshold;
            _alerted.Remove(id);
            Save();
        }

        private BatteryDeviceOverride GetOverride(string id)
        {
            if (!_data.Overrides.TryGetValue(id, out var o))
                _data.Overrides[id] = o = new BatteryDeviceOverride();
            return o;
        }

        public List<BatteryHistoryPoint> GetHistory(string id, TimeSpan range)
        {
            if (!_data.History.TryGetValue(id, out var list)) return new List<BatteryHistoryPoint>();
            DateTime from = DateTime.UtcNow - range;
            return list.Where(p => p.T >= from).OrderBy(p => p.T).ToList();
        }

        public async Task<BatteryRefreshResult> RefreshAsync(CancellationToken token)
        {
            var (readings, warning) = await _reader.ReadAllAsync(token);
            DateTime now = DateTime.UtcNow;
            var byId = readings.GroupBy(r => r.Id).ToDictionary(g => g.Key, g => g.First());

            foreach (var r in readings)
            {
                if (!_data.Known.TryGetValue(r.Id, out var known))
                    _data.Known[r.Id] = known = new BatteryKnownDevice();

                known.Name = r.Name;
                known.Kind = r.Kind;
                known.Source = r.Source;

                if (r.IsConnected && r.Percent >= 0)
                {
                    known.LastPercent = r.Percent;
                    known.LastCharging = r.IsCharging;
                    known.LastSeenUtc = now;
                    known.LevelLabel = r.LevelLabel;
                    AddHistoryPoint(r.Id, now, r.Percent, r.IsCharging);
                }
            }

            var visible = new List<BatteryDeviceItem>();
            var hidden = new List<BatteryDeviceItem>();
            var alerts = new List<BatteryAlert>();
            var all = new List<BatteryDeviceItem>();

            foreach (var kv in _data.Known.OrderBy(k => k.Value.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                if (kv.Value.LastPercent < 0) continue;

                byId.TryGetValue(kv.Key, out var live);
                bool online = live != null && live.IsConnected && live.Percent >= 0;
                var item = BuildItem(kv.Key, kv.Value, online ? live : null, now);
                all.Add(item);

                if (item.IsHidden)
                {
                    hidden.Add(item);
                    continue;
                }
                visible.Add(item);

                int threshold = item.DeviceThreshold ?? _data.Settings.LowThreshold;
                if (online && !item.IsCharging && item.Percent <= threshold)
                {
                    if (_alerted.Add(kv.Key))
                        alerts.Add(new BatteryAlert { DeviceName = item.Name, Percent = item.Percent });
                }
                else if (item.IsCharging || item.Percent > threshold + 5)
                {
                    _alerted.Remove(kv.Key);
                }
            }

            Prune(now);
            Save();

            return new BatteryRefreshResult
            {
                Visible = visible,
                Hidden = hidden,
                All = all,
                Alerts = _data.Settings.NotificationsEnabled ? alerts : new List<BatteryAlert>(),
                Overview = BuildOverview(visible),
                Warning = warning
            };
        }

        private BatteryDeviceItem BuildItem(string id, BatteryKnownDevice known, BatteryReading? live, DateTime now)
        {
            _data.Overrides.TryGetValue(id, out var ov);
            bool online = live != null;
            int pct = online ? live!.Percent : known.LastPercent;
            bool charging = online && live!.IsCharging;
            string label = online ? live!.LevelLabel : known.LevelLabel;

            var item = new BatteryDeviceItem
            {
                Id = id,
                OriginalName = known.Name,
                Name = string.IsNullOrWhiteSpace(ov?.CustomName) ? known.Name : ov!.CustomName!,
                GlyphText = GlyphFor(known.Kind),
                Percent = pct,
                PercentText = string.IsNullOrEmpty(label) ? $"{pct}%" : $"{pct}%",
                IsCharging = charging,
                IsOff = !online,
                IsHidden = ov?.Hidden ?? false,
                ShowInTray = ov?.Tray ?? false,
                DeviceThreshold = ov?.Threshold,
                SourceText = known.Source,
                CardOpacity = online ? 1.0 : 0.62
            };

            if (!online)
            {
                item.StatusText = "Wyłączone lub uspione";
                item.TimeLeftText = "Pokazano ostatni odczyt";
                item.LastReadingText = $"Ostatni odczyt: {Age(now - known.LastSeenUtc)} temu";
            }
            else
            {
                item.StatusText = charging ? "Ładowanie" : (string.IsNullOrEmpty(label) ? "Rozładowuje się" : $"Poziom: {label}");
                item.LastReadingText = "Odczyt: przed chwila";

                var drain = ComputeDrain(id);
                item.DrainPerHour = drain;
                if (charging)
                {
                    item.TimeLeftText = "Urządzenie jest ładowane";
                }
                else if (drain is > 0.2)
                {
                    double hours = pct / drain.Value;
                    item.HoursLeft = hours;
                    item.TimeLeftText = $"Pozostało ok. {FormatHours(hours)}";
                }
                else
                {
                    item.TimeLeftText = "Szacowanie po kilku odczytach";
                }
            }

            item.LastChargedUtc = FindLastCharged(id);
            item.RingBrush = BrushFor(pct, online);
            item.RingGeometry = BuildRing(pct);
            item.SparkPoints = BuildSparkline(id);
            return item;
        }

        private void AddHistoryPoint(string id, DateTime now, int pct, bool charging)
        {
            if (!_data.History.TryGetValue(id, out var list))
                _data.History[id] = list = new List<BatteryHistoryPoint>();

            var last = list.LastOrDefault();
            if (last != null && now - last.T < MinPointSpacing && last.P == pct && last.C == charging) return;
            if (last != null && now - last.T < TimeSpan.FromSeconds(20)) return;

            list.Add(new BatteryHistoryPoint { T = now, P = pct, C = charging });
            if (list.Count > MaxPointsPerDevice)
                list.RemoveRange(0, list.Count - MaxPointsPerDevice);
        }

        private void Prune(DateTime now)
        {
            DateTime cutoff = now - HistoryRetention;
            foreach (var list in _data.History.Values)
                list.RemoveAll(p => p.T < cutoff);
        }

        public double? ComputeDrain(string id)
        {
            var pts = GetHistory(id, TimeSpan.FromHours(12));
            if (pts.Count < 3) return null;

            // bierzemy tylko ostatni ciagly odcinek rozladowywania
            int start = 0;
            for (int i = 1; i < pts.Count; i++)
            {
                if (pts[i].C || pts[i].P > pts[i - 1].P + 1)
                    start = i;
            }
            var seg = pts.Skip(start).Where(p => !p.C).ToList();
            if (seg.Count < 3) return null;

            double spanHours = (seg[^1].T - seg[0].T).TotalHours;
            if (spanHours < 0.25) return null;

            double t0 = seg[0].T.Ticks;
            var xs = seg.Select(p => (p.T.Ticks - t0) / (double)TimeSpan.TicksPerHour).ToList();
            var ys = seg.Select(p => (double)p.P).ToList();
            double mx = xs.Average(), my = ys.Average();
            double num = 0, den = 0;
            for (int i = 0; i < xs.Count; i++)
            {
                num += (xs[i] - mx) * (ys[i] - my);
                den += (xs[i] - mx) * (xs[i] - mx);
            }
            if (den <= 0) return null;
            double slope = num / den;
            return slope < 0 ? -slope : null;
        }

        private DateTime? FindLastCharged(string id)
        {
            var pts = GetHistory(id, HistoryRetention);
            for (int i = pts.Count - 1; i >= 0; i--)
            {
                if (pts[i].C) return pts[i].T;
                if (i > 0 && pts[i].P >= pts[i - 1].P + 3) return pts[i].T;
            }
            return null;
        }

        private PointCollection BuildSparkline(string id)
        {
            const double w = 204, h = 26;
            var pts = GetHistory(id, TimeSpan.FromHours(24));
            var pc = new PointCollection();
            if (pts.Count >= 2)
            {
                DateTime t0 = pts[0].T;
                double span = Math.Max(1, (pts[^1].T - t0).TotalSeconds);
                foreach (var p in pts)
                {
                    double x = (p.T - t0).TotalSeconds / span * w;
                    double y = h - Math.Clamp(p.P, 0, 100) / 100.0 * h;
                    pc.Add(new System.Windows.Point(x, y));
                }
            }
            else if (pts.Count == 1)
            {
                double y = h - Math.Clamp(pts[0].P, 0, 100) / 100.0 * h;
                pc.Add(new System.Windows.Point(0, y));
                pc.Add(new System.Windows.Point(w, y));
            }
            pc.Freeze();
            return pc;
        }

        private static Geometry BuildRing(int percent)
        {
            const double c = 44, r = 38;
            double p = Math.Clamp(percent, 0, 100);
            if (p <= 0) return Geometry.Empty;
            double angle = Math.Min(p, 99.9) * 3.6;
            double rad = angle * Math.PI / 180.0;
            double x = c + r * Math.Sin(rad);
            double y = c - r * Math.Cos(rad);
            string large = angle > 180 ? "1" : "0";
            string data = string.Create(CultureInfo.InvariantCulture, $"M {c},{c - r} A {r},{r} 0 {large} 1 {x:0.###},{y:0.###}");
            var g = Geometry.Parse(data);
            g.Freeze();
            return g;
        }

        private static System.Windows.Media.Brush BrushFor(int pct, bool online)
        {
            string hex = !online ? "#5E6A8C" : pct >= 50 ? "#34D399" : pct >= 20 ? "#FBBF24" : "#F43F5E";
            var b = (System.Windows.Media.SolidColorBrush)new System.Windows.Media.BrushConverter().ConvertFromString(hex)!;
            b.Freeze();
            return b;
        }

        private static string GlyphFor(BatteryDeviceKind kind) => kind switch
        {
            BatteryDeviceKind.Mouse => "🖱",
            BatteryDeviceKind.Keyboard => "⌨",
            BatteryDeviceKind.Headset => "🎧",
            BatteryDeviceKind.Controller => "🎮",
            BatteryDeviceKind.Laptop => "💻",
            _ => "🔋"
        };

        public static string Age(TimeSpan span)
        {
            if (span < TimeSpan.Zero) span = TimeSpan.Zero;
            if (span.TotalMinutes < 1) return "chwilę";
            return LicenseService.FormatSpan(span);
        }

        public static string FormatHours(double hours)
        {
            if (hours >= 48) return $"{hours / 24:0.#} dni";
            if (hours >= 1) return $"{(int)hours} h {(int)((hours - Math.Floor(hours)) * 60)} min";
            return $"{Math.Max(1, (int)(hours * 60))} min";
        }

        private static string BuildOverview(List<BatteryDeviceItem> items)
        {
            if (items.Count == 0)
                return "Nie wykryto urządzeń z bateria. Włącz urządzenie i połącz je z komputerem.";

            int connected = items.Count(i => !i.IsOff);
            string text = $"{items.Count} urządzeń · {connected} połączonych";

            var withEstimate = items.Where(i => !i.IsOff && !i.IsCharging && i.HoursLeft.HasValue).OrderBy(i => i.HoursLeft).FirstOrDefault();
            if (withEstimate != null)
                return text + $" · Najpierw do ładowania: {withEstimate.Name} (ok. {FormatHours(withEstimate.HoursLeft!.Value)})";

            var lowest = items.Where(i => !i.IsOff && !i.IsCharging).OrderBy(i => i.Percent).FirstOrDefault();
            if (lowest != null)
                return text + $" · Najniższy poziom: {lowest.Name} ({lowest.Percent}%)";

            return text;
        }
    }
}
