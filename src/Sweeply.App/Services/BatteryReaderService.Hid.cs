using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using Sweeply.App.Models;

namespace Sweeply.App.Services
{
    /// <summary>Dodatki HID: DualSense po Bluetooth, otwieranie uchwytow i plik diagnostyczny.</summary>
    public partial class BatteryReaderService
    {
        [DllImport("hid.dll", SetLastError = true)] private static extern bool HidD_GetFeature(SafeFileHandle h, byte[] buffer, int length);
        [DllImport("hid.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool HidD_GetProductString(SafeFileHandle h, byte[] buffer, int length);
        [DllImport("hid.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool HidD_GetManufacturerString(SafeFileHandle h, byte[] buffer, int length);

        /// <summary>Otwiera urzadzenie HID: najpierw odczyt+zapis, a gdy system odmowi - sam odczyt.</summary>
        private static SafeFileHandle OpenHid(string path)
        {
            var h = CreateFile(path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, IntPtr.Zero);
            if (!h.IsInvalid) return h;
            h.Dispose();
            return CreateFile(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, IntPtr.Zero);
        }

        private static string HidString(SafeFileHandle h, bool manufacturer)
        {
            try
            {
                var buf = new byte[256];
                bool ok = manufacturer ? HidD_GetManufacturerString(h, buf, buf.Length) : HidD_GetProductString(h, buf, buf.Length);
                return ok ? Encoding.Unicode.GetString(buf).TrimEnd('\0') : "";
            }
            catch { return ""; }
        }

        private static BatteryReading? ReadDualSenseBluetooth(SafeFileHandle handle, int inputLength, HIDD_ATTRIBUTES attr, string path)
        {
            try
            {
                int len = inputLength >= 78 ? inputLength : 78;

                // odczyt raportu 0x05 przelacza pad na pelne raporty 0x31
                var feat = new byte[41];
                feat[0] = 0x05;
                HidD_GetFeature(handle, feat, feat.Length);

                using var stream = new FileStream(handle, FileAccess.Read, len, true);
                var deadline = DateTime.UtcNow.AddMilliseconds(2500);
                while (DateTime.UtcNow < deadline)
                {
                    var buf = new byte[len];
                    using var cts = new CancellationTokenSource(700);
                    int n;
                    try { n = stream.ReadAsync(buf, 0, len, cts.Token).GetAwaiter().GetResult(); }
                    catch { continue; }
                    if (n < 56 || buf[0] != 0x31) continue;

                    byte status = buf[54];
                    int level = status & 0x0F;
                    int state = (status & 0xF0) >> 4;
                    if (state > 2) return null;
                    int percent = state == 2 ? 100 : Math.Min(level * 10 + 5, 100);
                    return new BatteryReading
                    {
                        Id = $"hid:{attr.VendorID:x4}:{attr.ProductID:x4}:bt",
                        Name = "Kontroler DualSense",
                        Kind = BatteryDeviceKind.Controller,
                        Source = "PlayStation (Bluetooth)",
                        Percent = percent,
                        IsCharging = state == 1,
                        IsConnected = true
                    };
                }
            }
            catch { }
            return null;
        }

        /// <summary>Zapisuje liste widzianych urzadzen HID i Bluetooth do pliku (do diagnozy, gdy czegos brakuje).</summary>
        public void WriteDiagnostics(string file)
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine($"Sweeply - diagnostyka baterii {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
                sb.AppendLine("== Urządzenia HID ==");
                foreach (string path in EnumerateHidPaths())
                {
                    try
                    {
                        using var h = OpenHid(path);
                        if (h.IsInvalid) { sb.AppendLine($"[brak dostępu] {path}"); continue; }
                        var attr = new HIDD_ATTRIBUTES { Size = Marshal.SizeOf<HIDD_ATTRIBUTES>() };
                        if (!HidD_GetAttributes(h, ref attr)) continue;
                        string usage = "";
                        if (HidD_GetPreparsedData(h, out IntPtr pre))
                        {
                            try { HidP_GetCaps(pre, out var c); usage = $"page={c.UsagePage:x4} usage={c.Usage:x4} in={c.InputReportByteLength} out={c.OutputReportByteLength} feat={c.FeatureReportByteLength}"; }
                            finally { HidD_FreePreparsedData(pre); }
                        }
                        sb.AppendLine($"VID={attr.VendorID:x4} PID={attr.ProductID:x4} | {HidString(h, true)} | {HidString(h, false)} | {usage}");
                        sb.AppendLine($"    {path}");
                    }
                    catch { }
                }

                sb.AppendLine();
                sb.AppendLine($"== Bluetooth/PnP (zeskanowano {LastBluetoothScanned}) ==");
                if (!string.IsNullOrWhiteSpace(LastSeenJson))
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(LastSeenJson);
                        if (doc.RootElement.TryGetProperty("Seen", out var seen))
                        {
                            var items = seen.ValueKind == JsonValueKind.Array ? seen.EnumerateArray().ToList() : new List<JsonElement> { seen };
                            foreach (var e in items)
                                sb.AppendLine($"{Str(e, "Class")} | {Str(e, "FriendlyName")} | {Str(e, "Status")} | {Str(e, "InstanceId")}");
                        }
                    }
                    catch { sb.AppendLine("(błąd odczytu listy PnP)"); }
                }
                File.WriteAllText(file, sb.ToString());
            }
            catch { }
        }

        private static string Str(JsonElement e, string name) =>
            e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    }
}
