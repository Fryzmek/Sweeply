using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;
using Sweeply.App.Models;

namespace Sweeply.App.Services
{
    /// <summary>
    /// Zbiera poziomy baterii z kilku zrodel: bateria laptopa, urzadzenia Bluetooth raportujace baterie do Windows,
    /// kontrolery Xbox (XInput) oraz kontrolery PlayStation podlaczone kablem USB (DualSense, DualShock 4).
    /// </summary>
    public partial class BatteryReaderService
    {
        public async Task<(List<BatteryReading> Readings, string? Warning)> ReadAllAsync(CancellationToken token)
        {
            var all = new List<BatteryReading>();
            var warnings = new List<string>();

            try { all.AddRange(ReadSystemBattery()); } catch { }
            try { all.AddRange(ReadXInput()); } catch { }
            try { all.AddRange(await Task.Run(ReadPlayStationUsb, token)); } catch { }

            try
            {
                var bt = await ReadBluetoothAsync(token);
                all.AddRange(bt);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                warnings.Add($"Bluetooth: {ex.Message}");
            }

            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sweeply");
                Directory.CreateDirectory(dir);
                WriteDiagnostics(Path.Combine(dir, "battery_diag.txt"));
            }
            catch { }

            return (all, warnings.Count == 0 ? null : string.Join(" ", warnings));
        }

        // ---------- Bateria laptopa ----------

        [StructLayout(LayoutKind.Sequential)]
        private struct SYSTEM_POWER_STATUS
        {
            public byte ACLineStatus;
            public byte BatteryFlag;
            public byte BatteryLifePercent;
            public byte SystemStatusFlag;
            public int BatteryLifeTime;
            public int BatteryFullLifeTime;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);

        private static IEnumerable<BatteryReading> ReadSystemBattery()
        {
            if (!GetSystemPowerStatus(out var s)) yield break;
            if ((s.BatteryFlag & 128) != 0 || s.BatteryFlag == 255 || s.BatteryLifePercent > 100) yield break;

            yield return new BatteryReading
            {
                Id = "system:battery",
                Name = "Bateria laptopa",
                Kind = BatteryDeviceKind.Laptop,
                Source = "System",
                Percent = s.BatteryLifePercent,
                IsCharging = (s.BatteryFlag & 8) != 0 || (s.ACLineStatus == 1 && s.BatteryLifePercent < 100),
                IsConnected = true
            };
        }

        // ---------- Kontrolery Xbox (XInput) ----------

        [StructLayout(LayoutKind.Sequential)]
        private struct XINPUT_BATTERY_INFORMATION
        {
            public byte BatteryType;
            public byte BatteryLevel;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct XINPUT_STATE
        {
            public uint PacketNumber;
            public ushort Buttons;
            public byte LeftTrigger;
            public byte RightTrigger;
            public short ThumbLX;
            public short ThumbLY;
            public short ThumbRX;
            public short ThumbRY;
        }

        [DllImport("xinput1_4.dll")]
        private static extern uint XInputGetBatteryInformation(uint userIndex, byte devType, out XINPUT_BATTERY_INFORMATION info);

        [DllImport("xinput1_4.dll")]
        private static extern uint XInputGetState(uint userIndex, out XINPUT_STATE state);

        private static IEnumerable<BatteryReading> ReadXInput()
        {
            var list = new List<BatteryReading>();
            for (uint i = 0; i < 4; i++)
            {
                try
                {
                    if (XInputGetState(i, out _) != 0) continue;
                    if (XInputGetBatteryInformation(i, 0, out var info) != 0) continue;

                    // 0 = brak baterii, 1 = przewodowy, 0xFF = nieznany
                    if (info.BatteryType == 0 || info.BatteryType == 1 || info.BatteryType == 0xFF) continue;

                    (int pct, string label) = info.BatteryLevel switch
                    {
                        0 => (5, "Pusty"),
                        1 => (25, "Niski"),
                        2 => (60, "Średni"),
                        _ => (100, "Pełny")
                    };

                    list.Add(new BatteryReading
                    {
                        Id = $"xinput:{i}",
                        Name = $"Kontroler Xbox (gracz {i + 1})",
                        Kind = BatteryDeviceKind.Controller,
                        Source = "XInput",
                        Percent = pct,
                        LevelLabel = label,
                        IsConnected = true
                    });
                }
                catch (DllNotFoundException) { break; }
                catch (EntryPointNotFoundException) { break; }
            }
            return list;
        }

        // ---------- Bluetooth (wlasciwosc baterii w Windows) ----------

        private const string BluetoothScript = @"
$ErrorActionPreference = 'SilentlyContinue'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$key = '{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2'
$conKey = '{83DA6326-97A6-4088-9453-A1923F573B29} 15'
$rx = '(?:DEV_|_)([0-9A-Fa-f]{12})(?:[\\&_]|$)'
$devs = @(Get-PnpDevice -PresentOnly | Where-Object { $_.InstanceId -like 'BTH*' -or $_.InstanceId -like 'HID\*' -or $_.InstanceId -like 'USB\VID*' -or $_.Class -in @('Bluetooth','HIDClass','Keyboard','Mouse','AudioEndpoint','MEDIA') })
$names = @{}
foreach ($d in $devs) {
  if ($d.InstanceId -match '^(BTHENUM|BTHLE)\\DEV_([0-9A-Fa-f]{12})' -and $d.FriendlyName) { $names[$Matches[2].ToUpper()] = $d.FriendlyName }
}
$out = @()
foreach ($d in $devs) {
  $lvl = (Get-PnpDeviceProperty -InstanceId $d.InstanceId -KeyName $key).Data
  if ($lvl -ne $null) {
    $m = [regex]::Match($d.InstanceId, $rx)
    $addr = if ($m.Success) { $m.Groups[1].Value.ToUpper() } else { $d.InstanceId }
    $nm = if ($names.ContainsKey($addr)) { $names[$addr] } else { $d.FriendlyName }
    $con = (Get-PnpDeviceProperty -InstanceId $d.InstanceId -KeyName $conKey).Data
    $isCon = if ($con -eq $null) { $true } else { [bool]$con }
    $out += [pscustomobject]@{ Id = $d.InstanceId; Name = $nm; Level = [int]$lvl; Connected = $isCon; Address = $addr }
  }
}
$seen = @(Get-PnpDevice -PresentOnly | Where-Object { $_.FriendlyName -match 'SteelSeries|Arctis|DualSense|Wireless Controller|Sony|PlayStation|Headset|Sluchawk|Słuchawk|Gaming' } | Select-Object InstanceId, FriendlyName, Class, Status)
[pscustomobject]@{ Scanned = $devs.Count; Devices = @($out); Seen = @($seen) } | ConvertTo-Json -Depth 4 -Compress
";

        public int LastBluetoothScanned { get; private set; }
        public string LastSeenJson { get; private set; } = string.Empty;

        private async Task<List<BatteryReading>> ReadBluetoothAsync(CancellationToken token)
        {
            string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(BluetoothScript));
            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand {encoded}",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8
            };

            using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Nie można uruchomić PowerShell.");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(40));

            Task<string> outTask = proc.StandardOutput.ReadToEndAsync();
            Task<string> errTask = proc.StandardError.ReadToEndAsync();
            try
            {
                await proc.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                try { proc.Kill(true); } catch { }
                token.ThrowIfCancellationRequested();
                throw new TimeoutException("odczyt urządzeń trwal zbyt długo");
            }

            string json = (await outTask).Trim();
            LastBluetoothScanned = 0;
            LastSeenJson = json;
            if (string.IsNullOrWhiteSpace(json)) return new List<BatteryReading>();

            using var doc = JsonDocument.Parse(json);
            var best = new Dictionary<string, BatteryReading>(StringComparer.OrdinalIgnoreCase);

            JsonElement devices = doc.RootElement;
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                if (doc.RootElement.TryGetProperty("Scanned", out var sc) && sc.TryGetInt32(out int scanned)) LastBluetoothScanned = scanned;
                if (!doc.RootElement.TryGetProperty("Devices", out devices)) return new List<BatteryReading>();
            }

            IEnumerable<JsonElement> items = devices.ValueKind == JsonValueKind.Array
                ? devices.EnumerateArray().ToList()
                : devices.ValueKind == JsonValueKind.Object ? new List<JsonElement> { devices } : new List<JsonElement>();

            foreach (var el in items)
            {
                string id = el.TryGetProperty("Id", out var idEl) ? idEl.GetString() ?? string.Empty : string.Empty;
                string name = el.TryGetProperty("Name", out var nEl) && nEl.ValueKind == JsonValueKind.String ? nEl.GetString() ?? string.Empty : string.Empty;
                string addrStr = el.TryGetProperty("Address", out var aEl) && aEl.ValueKind == JsonValueKind.String ? aEl.GetString() ?? string.Empty : string.Empty;
                int level = el.TryGetProperty("Level", out var lEl) && lEl.TryGetInt32(out int l) ? l : -1;
                bool connected = !el.TryGetProperty("Connected", out var cEl) || cEl.ValueKind != JsonValueKind.False;
                if (string.IsNullOrWhiteSpace(id) || level < 0 || level > 100) continue;

                string key = string.IsNullOrWhiteSpace(addrStr) ? id : addrStr.ToUpperInvariant();
                if (string.IsNullOrWhiteSpace(name) || name.StartsWith("Bluetooth", StringComparison.OrdinalIgnoreCase) && name.Contains("Battery", StringComparison.OrdinalIgnoreCase))
                    name = "Urządzenie Bluetooth " + (key.Length >= 4 ? key[^4..] : key);

                if (!best.TryGetValue(key, out var existing) || (!existing.IsConnected && connected))
                {
                    best[key] = new BatteryReading
                    {
                        Id = $"bt:{key}",
                        Name = name,
                        Kind = GuessKind(name),
                        Source = "Bluetooth",
                        Percent = level,
                        IsConnected = connected
                    };
                }
            }

            return best.Values.ToList();
        }

        public static BatteryDeviceKind GuessKind(string name)
        {
            string n = (name ?? string.Empty).ToLowerInvariant();
            if (Regex.IsMatch(n, "mouse|mysz|mx master|mx anywhere|g502|g305|g703|g pro|deathadder|viper|basilisk|naga|trackball|magic mouse|lift|pebble|rival|sensei|aerox|model o|harpoon|pulsefire")) return BatteryDeviceKind.Mouse;
            if (Regex.IsMatch(n, "keyboard|klawiat|keys|mx keys|k380|k780|k400|k860|blackwidow|huntsman|k70|k100|apex|magic keyboard|keychron|royal kludge|mx mechanical")) return BatteryDeviceKind.Keyboard;
            if (Regex.IsMatch(n, "headset|headphone|sluchaw|słuchaw|earbud|buds|airpods|wh-1000|wf-1000|arctis|cloud|jabra|bose|\\bqc\\b|earphone|pods|hyperx|corsair hs|void|kraken|barracuda|jbl|galaxy buds|beats|sennheiser|momentum|freebuds|soundcore|liberty|nirvana")) return BatteryDeviceKind.Headset;
            if (Regex.IsMatch(n, "controller|gamepad|dualsense|dualshock|wireless controller|xbox|joy-con|pro controller|kontroler|stadia|8bitdo|steam controller|switch pro")) return BatteryDeviceKind.Controller;
            return BatteryDeviceKind.Other;
        }

        // ---------- PlayStation (USB) ----------

        private const uint GENERIC_READ = 0x80000000;
        private const uint GENERIC_WRITE = 0x40000000;
        private const uint FILE_SHARE_READ = 1;
        private const uint FILE_SHARE_WRITE = 2;
        private const uint OPEN_EXISTING = 3;
        private const uint FILE_FLAG_OVERLAPPED = 0x40000000;
        private const uint DIGCF_PRESENT = 2;
        private const uint DIGCF_DEVICEINTERFACE = 0x10;

        [StructLayout(LayoutKind.Sequential)]
        private struct SP_DEVICE_INTERFACE_DATA
        {
            public int cbSize;
            public Guid InterfaceClassGuid;
            public int Flags;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HIDD_ATTRIBUTES
        {
            public int Size;
            public ushort VendorID;
            public ushort ProductID;
            public ushort VersionNumber;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HIDP_CAPS
        {
            public ushort Usage;
            public ushort UsagePage;
            public ushort InputReportByteLength;
            public ushort OutputReportByteLength;
            public ushort FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
            public ushort[] Reserved;
            public ushort NumberLinkCollectionNodes;
            public ushort NumberInputButtonCaps;
            public ushort NumberInputValueCaps;
            public ushort NumberInputDataIndices;
            public ushort NumberOutputButtonCaps;
            public ushort NumberOutputValueCaps;
            public ushort NumberOutputDataIndices;
            public ushort NumberFeatureButtonCaps;
            public ushort NumberFeatureValueCaps;
            public ushort NumberFeatureDataIndices;
        }

        [DllImport("hid.dll")] private static extern void HidD_GetHidGuid(out Guid guid);
        [DllImport("hid.dll", SetLastError = true)] private static extern bool HidD_GetAttributes(SafeFileHandle h, ref HIDD_ATTRIBUTES attr);
        [DllImport("hid.dll", SetLastError = true)] private static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr data);
        [DllImport("hid.dll", SetLastError = true)] private static extern bool HidD_FreePreparsedData(IntPtr data);
        [DllImport("hid.dll")] private static extern int HidP_GetCaps(IntPtr preparsed, out HIDP_CAPS caps);
        [DllImport("hid.dll", SetLastError = true)] private static extern bool HidD_GetInputReport(SafeFileHandle h, byte[] buffer, int length);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, IntPtr enumerator, IntPtr hwndParent, uint flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr info, ref Guid classGuid, uint index, ref SP_DEVICE_INTERFACE_DATA data);

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref SP_DEVICE_INTERFACE_DATA data, IntPtr detail, int size, out int required, IntPtr info);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

        private static List<string> EnumerateHidPaths()
        {
            var paths = new List<string>();
            HidD_GetHidGuid(out Guid hidGuid);
            IntPtr set = SetupDiGetClassDevs(ref hidGuid, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
            if (set == IntPtr.Zero || set == new IntPtr(-1)) return paths;

            try
            {
                for (uint i = 0; ; i++)
                {
                    var data = new SP_DEVICE_INTERFACE_DATA { cbSize = Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>() };
                    if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref hidGuid, i, ref data)) break;

                    SetupDiGetDeviceInterfaceDetail(set, ref data, IntPtr.Zero, 0, out int required, IntPtr.Zero);
                    if (required <= 0) continue;

                    IntPtr buffer = Marshal.AllocHGlobal(required);
                    try
                    {
                        // cbSize struktury DETAIL_DATA_W: 8 na x64, 6 na x86
                        Marshal.WriteInt32(buffer, IntPtr.Size == 8 ? 8 : 6);
                        if (SetupDiGetDeviceInterfaceDetail(set, ref data, buffer, required, out _, IntPtr.Zero))
                        {
                            string? path = Marshal.PtrToStringUni(IntPtr.Add(buffer, 4));
                            if (!string.IsNullOrEmpty(path)) paths.Add(path);
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(buffer);
                    }
                }
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(set);
            }
            return paths;
        }

        private static IEnumerable<BatteryReading> ReadPlayStationUsb()
        {
            var results = new List<BatteryReading>();
            int dsIndex = 0;

            foreach (string path in EnumerateHidPaths())
            {
                // szybki filtr po VID Sony (054c) zanim otworzymy uchwyt
                if (path.IndexOf("054c", StringComparison.OrdinalIgnoreCase) < 0) continue;

                using var handle = OpenHid(path);
                if (handle.IsInvalid) continue;

                var attr = new HIDD_ATTRIBUTES { Size = Marshal.SizeOf<HIDD_ATTRIBUTES>() };
                if (!HidD_GetAttributes(handle, ref attr)) continue;
                if (attr.VendorID != 0x054C) continue;

                bool dualSense = attr.ProductID == 0x0CE6 || attr.ProductID == 0x0DF2;
                bool dualShock4 = attr.ProductID == 0x05C4 || attr.ProductID == 0x09CC;
                if (!dualSense && !dualShock4) continue;

                if (!HidD_GetPreparsedData(handle, out IntPtr pre)) continue;
                HIDP_CAPS caps;
                try { HidP_GetCaps(pre, out caps); }
                finally { HidD_FreePreparsedData(pre); }

                if (caps.UsagePage != 0x01 || (caps.Usage != 0x05 && caps.Usage != 0x04)) continue;

                // Bluetooth: DualSense wysyla pelny raport 0x31 (78 B) dopiero po odczycie raportu funkcji 0x05.
                if (dualSense && caps.InputReportByteLength != 64)
                {
                    var bt = ReadDualSenseBluetooth(handle, caps.InputReportByteLength, attr, path);
                    if (bt != null) results.Add(bt);
                    continue;
                }
                // Uklad raportu USB ma 64 bajty.
                if (caps.InputReportByteLength != 64) continue;

                byte[]? report = ReadInputReport(handle, 64);
                if (report == null || report[0] != 0x01) continue;

                int percent;
                bool charging;
                if (dualSense)
                {
                    byte status = report[53];
                    int level = status & 0x0F;
                    int chargeState = (status & 0xF0) >> 4;
                    if (chargeState > 2) continue;
                    percent = chargeState == 2 ? 100 : Math.Min(level * 10 + 5, 100);
                    charging = chargeState == 1;
                }
                else
                {
                    byte status = report[30];
                    int level = status & 0x0F;
                    bool cable = ((status >> 4) & 0x01) != 0;
                    percent = cable ? Math.Min(level * 100 / 11, 100) : Math.Min(level * 100 / 8, 100);
                    charging = cable && percent < 100;
                }

                dsIndex++;
                results.Add(new BatteryReading
                {
                    Id = $"hid:{attr.VendorID:x4}:{attr.ProductID:x4}:{Math.Abs(path.ToLowerInvariant().GetHashCode()):x}",
                    Name = dualSense ? "Kontroler DualSense" : "Kontroler DualShock 4",
                    Kind = BatteryDeviceKind.Controller,
                    Source = "PlayStation (USB)",
                    Percent = percent,
                    IsCharging = charging,
                    IsConnected = true
                });
            }

            return results;
        }

        private static byte[]? ReadInputReport(SafeFileHandle handle, int length)
        {
            var buffer = new byte[length];
            buffer[0] = 0x01;
            try
            {
                if (HidD_GetInputReport(handle, buffer, length) && buffer[0] == 0x01)
                    return buffer;
            }
            catch { }

            try
            {
                using var stream = new FileStream(handle, FileAccess.Read, length, true);
                var read = new byte[length];
                using var cts = new CancellationTokenSource(900);
                int n = stream.ReadAsync(read, 0, length, cts.Token).GetAwaiter().GetResult();
                return n > 0 ? read : null;
            }
            catch
            {
                return null;
            }
        }
    }
}
