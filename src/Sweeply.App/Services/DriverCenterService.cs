using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Sweeply.App.Services
{
    /// <summary>Jeden wiersz na liscie sterownikow (urzadzenie + ewentualna dostepna aktualizacja).</summary>
    public class DriverRow : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;
        private void Raise(string n) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));

        public string Name { get; set; } = string.Empty;
        public string Class { get; set; } = string.Empty;
        public string Manufacturer { get; set; } = string.Empty;
        public string Version { get; set; } = string.Empty;
        public string Date { get; set; } = string.Empty;
        public string HardwareId { get; set; } = string.Empty;
        public string InfName { get; set; } = string.Empty;
        public int AgeDays { get; set; }

        /// <summary>"wu" (Windows Update), "winget" lub "" (brak automatycznej aktualizacji).</summary>
        public string Source { get; set; } = string.Empty;
        public string UpdateId { get; set; } = string.Empty;
        public string UpdateTitle { get; set; } = string.Empty;
        public string UpdateSize { get; set; } = string.Empty;
        public string NewVersion { get; set; } = string.Empty;

        private string _status = string.Empty;
        public string Status { get => _status; set { _status = value; Raise(nameof(Status)); } }

        private bool _busy;
        public bool Busy { get => _busy; set { _busy = value; Raise(nameof(Busy)); Raise(nameof(CanUpdate)); } }

        private bool _done;
        public bool Done { get => _done; set { _done = value; Raise(nameof(Done)); Raise(nameof(CanUpdate)); } }

        public bool HasUpdate => !string.IsNullOrEmpty(Source);
        public bool CanUpdate => HasUpdate && !Busy && !Done;

        public string Glyph => Class.ToUpperInvariant() switch
        {
            "DISPLAY" => "🖥",
            "NET" => "🌐",
            "MEDIA" => "🔊",
            "AUDIOENDPOINT" => "🔊",
            "BLUETOOTH" => "🔵",
            "USB" => "🔌",
            "HIDCLASS" => "🎮",
            "DISKDRIVE" => "💽",
            "CAMERA" => "📷",
            "IMAGE" => "📷",
            "SYSTEM" => "⚙",
            "PROCESSOR" => "🧠",
            "KEYBOARD" => "⌨",
            "MOUSE" => "🖱",
            "PRINTER" => "🖨",
            "BIOMETRIC" => "☝",
            _ => "🔧"
        };

        public string ClassLabel => Class.ToUpperInvariant() switch
        {
            "DISPLAY" => "Karta graficzna",
            "NET" => "Sieć",
            "MEDIA" => "Dźwięk",
            "AUDIOENDPOINT" => "Dźwięk",
            "BLUETOOTH" => "Bluetooth",
            "USB" => "USB",
            "HIDCLASS" => "Urządzenia HID",
            "DISKDRIVE" => "Dyski",
            "CAMERA" => "Kamera",
            "IMAGE" => "Obraz",
            "SYSTEM" => "Urządzenia systemowe",
            "PROCESSOR" => "Procesor",
            "KEYBOARD" => "Klawiatura",
            "MOUSE" => "Mysz",
            "PRINTER" => "Drukarki",
            "BIOMETRIC" => "Biometria",
            "" => "Inne",
            _ => Class
        };

        public string SourceLabel => Source switch { "wu" => "Windows Update", "winget" => "winget", _ => "" };
    }

    /// <summary>
    /// Centrum sterownikow: lista wszystkich sterownikow + aktualizacje POJEDYNCZO.
    /// Zrodla: Windows Update (COM), winget (pakiety producentow), Katalog Microsoft Update, strona producenta, plik .inf (pnputil).
    /// </summary>
    public class DriverCenterService
    {
        private const string ScanScript = @"
$ErrorActionPreference = 'SilentlyContinue'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$t = [char]9
Write-Output ('STAGE' + $t + 'Odczyt zainstalowanych sterowników...')
$keep = @('DISPLAY','NET','MEDIA','AUDIOENDPOINT','BLUETOOTH','USB','HIDCLASS','DISKDRIVE','CAMERA','IMAGE','SYSTEM','PROCESSOR','KEYBOARD','MOUSE','PRINTER','BIOMETRIC','SCSIADAPTER','HDC')
$seen = @{}
Get-CimInstance Win32_PnPSignedDriver | Where-Object { $_.DeviceName -and $_.DriverVersion } | ForEach-Object {
  $cls = ('' + $_.DeviceClass).ToUpper()
  $mf = '' + $_.Manufacturer
  $ms = $mf -like 'Microsoft*' -or $mf -like '(Standard*' -or $mf -like '*Standardowe*'
  if ($ms -and @('DISPLAY','NET','MEDIA','BLUETOOTH','CAMERA','IMAGE','BIOMETRIC') -notcontains $cls) { return }
  if ($keep -notcontains $cls -and $ms) { return }
  $key = $_.DeviceName + '|' + $_.DriverVersion
  if ($seen.ContainsKey($key)) { return }
  $seen[$key] = 1
  $d = ''
  try { $d = $_.DriverDate.ToString('yyyy-MM-dd') } catch {}
  $hw = ''
  try { $hw = ($_.HardWareID -join ';') } catch {}
  Write-Output ('DRV' + $t + $_.DeviceName + $t + $cls + $t + $mf + $t + $_.DriverVersion + $t + $d + $t + $hw + $t + $_.InfName)
}
Write-Output ('STAGE' + $t + 'Szukanie aktualizacji w Windows Update...')
try {
  $session = New-Object -ComObject Microsoft.Update.Session
  $found = $session.CreateUpdateSearcher().Search(""IsInstalled=0 and Type='Driver' and IsHidden=0"")
  foreach ($u in $found.Updates) {
    $hw = ''; try { $hw = '' + $u.DriverHardwareID } catch {}
    $mf = ''; try { $mf = '' + $u.DriverManufacturer } catch {}
    $cl = ''; try { $cl = '' + $u.DriverClass } catch {}
    $dt = ''; try { $dt = $u.DriverVerDate.ToString('yyyy-MM-dd') } catch {}
    $sz = [math]::Round($u.MaxDownloadSize / 1MB, 1)
    Write-Output ('WU' + $t + $u.Identity.UpdateID + $t + $u.Title + $t + $mf + $t + $cl + $t + $dt + $t + $sz + ' MB' + $t + $hw)
  }
} catch { Write-Output ('WUERR' + $t + $_.Exception.Message) }
Write-Output 'DONE'
";

        private const string InstallScript = @"
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$t = [char]9
$id = '__ID__'
try {
  try {
    Enable-ComputerRestore -Drive $env:SystemDrive -ErrorAction SilentlyContinue
    Checkpoint-Computer -Description 'Sweeply - przed aktualizacja sterownika' -RestorePointType MODIFY_SETTINGS -ErrorAction Stop
    Write-Output ('RESTORE' + $t + 'OK')
  } catch { Write-Output ('RESTORE' + $t + 'SKIP') }
  Write-Output ('STAGE' + $t + 'Szukanie sterownika...')
  $session = New-Object -ComObject Microsoft.Update.Session
  $found = $session.CreateUpdateSearcher().Search(""IsInstalled=0 and Type='Driver' and IsHidden=0"")
  $coll = New-Object -ComObject Microsoft.Update.UpdateColl
  foreach ($u in $found.Updates) { if ($u.Identity.UpdateID -eq $id) { [void]$coll.Add($u) } }
  if ($coll.Count -eq 0) { Write-Output ('ERROR' + $t + 'Ta aktualizacja nie jest już dostępna.'); exit 0 }
  foreach ($u in $coll) { try { $u.AcceptEula() } catch {} }
  Write-Output ('STAGE' + $t + 'Pobieranie...')
  $dl = $session.CreateUpdateDownloader(); $dl.Updates = $coll; [void]$dl.Download()
  Write-Output ('STAGE' + $t + 'Instalowanie...')
  $inst = $session.CreateUpdateInstaller(); $inst.Updates = $coll; $inst.AllowSourcePrompts = $false
  $res = $inst.Install()
  $rc = $res.GetUpdateResult(0).ResultCode
  Write-Output ('RESULT' + $t + $rc + $t + [int]$res.RebootRequired)
} catch { Write-Output ('ERROR' + $t + $_.Exception.Message) }
Write-Output 'DONE'
";

        private const string OldDriversScript = @"
$ErrorActionPreference = 'SilentlyContinue'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$t = [char]9
Write-Output ('STAGE' + $t + 'Analiza magazynu sterowników...')
$all = Get-WindowsDriver -Online -All | Where-Object { $_.Driver -like 'oem*.inf' -and -not $_.Inbox }
$groups = $all | Group-Object { ('' + [System.IO.Path]::GetFileName($_.OriginalFileName)).ToLower() + '|' + $_.ProviderName + '|' + $_.ClassName }
foreach ($g in $groups) {
  if ($g.Count -lt 2) { continue }
  $sorted = $g.Group | Sort-Object @{Expression={ $_.Date }; Descending=$true}, @{Expression={ try { [version]$_.Version } catch { [version]'0.0' } }; Descending=$true}
  $first = $true
  foreach ($d in $sorted) {
    if ($first) { $first = $false; continue }
    $dt = ''; try { $dt = $d.Date.ToString('yyyy-MM-dd') } catch {}
    Write-Output ('OLD' + $t + $d.Driver + $t + $d.ProviderName + $t + $d.ClassName + $t + $d.Version + $t + $dt + $t + [System.IO.Path]::GetFileName($d.OriginalFileName))
  }
}
Write-Output 'DONE'
";

        public record OldDriver(string Inf, string Provider, string Class, string Version, string Date, string Original);

        /// <summary>Starsze kopie sterownikow w magazynie (zostaje najnowsza z kazdej grupy).</summary>
        public async Task<List<OldDriver>> FindOldDriverPackagesAsync(IProgress<string>? progress, CancellationToken token)
        {
            var lines = await RunPowerShellAsync(OldDriversScript, progress, token);
            var list = new List<OldDriver>();
            foreach (var p in lines)
                if (p[0] == "OLD" && p.Length >= 7 && Regex.IsMatch(p[1], @"^oem\d+\.inf$", RegexOptions.IgnoreCase))
                    list.Add(new OldDriver(p[1], p[2], p[3], p[4], p[5], p[6]));
            return list;
        }

        public record CleanupResult(int Removed, int Skipped, List<string> Notes);

        /// <summary>Usuwa wskazane pakiety BEZ /force: pnputil odmawia usuniecia sterownika uzywanego przez urzadzenie.</summary>
        public async Task<CleanupResult> RemoveOldDriverPackagesAsync(IEnumerable<OldDriver> items, IProgress<string>? progress, CancellationToken token)
        {
            int ok = 0, skip = 0; var notes = new List<string>();
            foreach (var d in items)
            {
                token.ThrowIfCancellationRequested();
                progress?.Report($"Usuwanie starej wersji: {d.Provider} {d.Version} ({d.Inf})…");
                var (code, _) = await RunProcessExitAsync("pnputil.exe", $"/delete-driver {d.Inf}", token, 120);
                if (code == 0) ok++;
                else { skip++; notes.Add($"{d.Provider} {d.Version} ({d.Inf}) – pominięto, system używa tego pakietu"); }
            }
            return new CleanupResult(ok, skip, notes);
        }

        /// <summary>Kopia zapasowa wszystkich sterownikow firm trzecich do folderu (pnputil /export-driver).</summary>
        public async Task<bool> ExportDriversAsync(string folder, CancellationToken token)
        {
            Directory.CreateDirectory(folder);
            var (code, _) = await RunProcessExitAsync("pnputil.exe", $"/export-driver * \"{folder}\"", token, 900);
            return code == 0;
        }

        public class ScanResult
        {
            public List<DriverRow> Rows { get; } = new();
            public string? Warning { get; set; }
            public int WuCount { get; set; }
            public int WingetCount { get; set; }
        }

        public async Task<ScanResult> ScanAsync(IProgress<string>? progress, CancellationToken token)
        {
            var res = new ScanResult();
            // winget i Windows Update szukają równolegle - skan jest wyraźnie szybszy
            var wingetTask = Task.Run(async () =>
            {
                try { return await WingetUpgradablesAsync(token); }
                catch (OperationCanceledException) { throw; }
                catch { return new List<WingetItem>(); }
            }, token);
            var lines = await RunPowerShellAsync(ScanScript, progress, token);
            var rows = new List<DriverRow>();
            var wu = new List<string[]>();
            foreach (var p in lines)
            {
                if (p[0] == "DRV" && p.Length >= 8)
                {
                    int age = 0;
                    if (DateTime.TryParse(p[5], out var dt)) age = (int)(DateTime.Now - dt).TotalDays;
                    rows.Add(new DriverRow
                    {
                        Name = p[1], Class = p[2], Manufacturer = p[3], Version = p[4], Date = p[5], HardwareId = p[6], InfName = p[7], AgeDays = age,
                        Status = age > 1095 ? "Stary sterownik (ponad 3 lata)" : age > 730 ? "Sterownik starszy niż 2 lata" : "Aktualny wg systemu"
                    });
                }
                else if (p[0] == "WU" && p.Length >= 8) wu.Add(p);
                else if (p[0] == "WUERR") res.Warning = "Windows Update: " + (p.Length > 1 ? p[1] : "błąd");
            }

            foreach (var w in wu)
            {
                string hw = w[7];
                var match = rows.FirstOrDefault(r => r.Source == "" && !string.IsNullOrEmpty(hw) && !string.IsNullOrEmpty(r.HardwareId) &&
                    r.HardwareId.Split(';', StringSplitOptions.RemoveEmptyEntries).Any(h => string.Equals(h.Trim(), hw.Trim(), StringComparison.OrdinalIgnoreCase)));
                if (match == null)
                {
                    match = new DriverRow { Name = w[2], Class = w[4], Manufacturer = w[3], Version = "-", Date = "-", HardwareId = hw };
                    rows.Add(match);
                }
                match.Source = "wu";
                match.UpdateId = w[1];
                match.UpdateTitle = w[2];
                match.UpdateSize = w[6];
                match.NewVersion = string.IsNullOrEmpty(w[5]) ? "nowsza" : w[5];
                match.Status = "Dostępna aktualizacja (" + w[6] + ")";
                res.WuCount++;
            }

            progress?.Report("Szukanie pakietów producentów (winget)...");
            try
            {
                foreach (var g in await wingetTask)
                {
                    var match = rows.FirstOrDefault(r => r.Source == "" && (NameHit(r.Name, g.Name) || NameHit(r.Manufacturer + " " + r.Name, g.Name)));
                    if (match == null)
                    {
                        match = new DriverRow { Name = g.Name, Class = "SYSTEM", Manufacturer = "", Version = g.Version, Date = "-" };
                        rows.Add(match);
                    }
                    match.Source = "winget";
                    match.UpdateId = g.Id;
                    match.UpdateTitle = g.Name;
                    match.NewVersion = g.Available;
                    match.Status = $"Dostępna nowsza wersja: {g.Available}";
                    res.WingetCount++;
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { /* winget moze nie byc zainstalowany - to nie blad */ }

            foreach (var r in rows.OrderByDescending(r => r.HasUpdate).ThenBy(r => r.ClassLabel).ThenBy(r => r.Name))
                res.Rows.Add(r);
            return res;
        }

        private static bool NameHit(string a, string b)
        {
            a = (a ?? "").ToLowerInvariant(); b = (b ?? "").ToLowerInvariant();
            if (a.Length < 5 || b.Length < 5) return false;
            string[] keys = { "nvidia", "geforce", "radeon", "realtek", "intel", "logitech", "razer", "steelseries", "corsair", "elgato" };
            foreach (var k in keys) if (a.Contains(k) && b.Contains(k) && (a.Contains("graphic") == b.Contains("graphic"))) return true;
            return a.Contains(b) || b.Contains(a);
        }

        public record WingetItem(string Name, string Id, string Version, string Available);

        private static readonly Regex VendorRx = new(
            @"intel|nvidia|geforce|amd|radeon|realtek|logitech|razer|steelseries|corsair|elgato|dell|\bhp\b|lenovo|asus|acer|\bmsi\b|gigabyte|qualcomm|mediatek|broadcom|samsung|western digital|wd |driver|chipset|firmware|bluetooth|wifi|wi-fi|ethernet|audio|graphics",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public async Task<List<WingetItem>> WingetUpgradablesAsync(CancellationToken token)
        {
            var list = new List<WingetItem>();
            string output = await RunProcessAsync("winget", "upgrade --accept-source-agreements --disable-interactivity", token, 90);
            var lines = output.Replace("\r", "").Split('\n').ToList();
            int dash = lines.FindIndex(l => l.StartsWith("---"));
            if (dash < 1) return list;
            string header = lines[dash - 1];
            var starts = new List<int>();
            foreach (Match m in Regex.Matches(header, @"(?<=^|\s{2,})\S")) starts.Add(m.Index);
            if (starts.Count < 4) return list;
            for (int i = dash + 1; i < lines.Count; i++)
            {
                string l = lines[i];
                if (string.IsNullOrWhiteSpace(l) || l.Length < starts[2]) continue;
                if (Regex.IsMatch(l, @"^\d+\s+\S")) break; // stopka "N aktualizacji"
                string Cut(int idx) { int s = starts[idx]; int e = idx + 1 < starts.Count ? Math.Min(starts[idx + 1], l.Length) : l.Length; return s >= l.Length ? "" : l.Substring(s, Math.Max(0, e - s)).Trim(); }
                string name = Cut(0), id = Cut(1), ver = Cut(2), av = Cut(3);
                if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(av)) continue;
                if (!VendorRx.IsMatch(name + " " + id)) continue;
                list.Add(new WingetItem(name, id, ver, av));
            }
            return list;
        }

        public record InstallOutcome(bool Ok, bool RebootRequired, bool RestorePoint, string Message);

        public async Task<InstallOutcome> InstallAsync(DriverRow row, IProgress<string>? progress, CancellationToken token)
        {
            if (row.Source == "winget")
            {
                string safe = Regex.Replace(row.UpdateId, @"[^\w\.\-\+]", "");
                progress?.Report("winget: aktualizacja " + row.Name + "...");
                string o = await RunProcessAsync("winget", $"upgrade --id {safe} --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity", token, 900);
                bool ok = Regex.IsMatch(o, @"(?i)(successfully installed|pomyślnie zainstalowano|zainstalowano pomyślnie|No applicable upgrade)") ;
                return new InstallOutcome(ok, false, false, ok ? "Zaktualizowano przez winget." : "winget nie potwierdził instalacji. Spróbuj z strony producenta.");
            }

            string script = InstallScript.Replace("__ID__", row.UpdateId.Replace("'", ""));
            var lines = await RunPowerShellAsync(script, progress, token);
            bool restore = false, reboot = false, success = false; string err = "";
            foreach (var p in lines)
            {
                if (p[0] == "RESTORE") restore = p.Length > 1 && p[1] == "OK";
                else if (p[0] == "RESULT" && p.Length > 2) { success = p[1] == "2" || p[1] == "3"; reboot = p[2] == "1"; }
                else if (p[0] == "ERROR") err = p.Length > 1 ? p[1] : "Błąd Windows Update.";
            }
            if (success) return new InstallOutcome(true, reboot, restore, "Sterownik zainstalowany." + (reboot ? " Wymagany restart." : ""));
            return new InstallOutcome(false, false, restore, string.IsNullOrEmpty(err) ? "Instalacja nie powiodła się." : err);
        }

        public async Task<string> InstallInfAsync(string infPath, CancellationToken token)
        {
            string o = await RunProcessAsync("pnputil.exe", $"/add-driver \"{infPath}\" /install", token, 180);
            return o.Trim();
        }

        public Task<string> RescanHardwareAsync(CancellationToken token) => RunProcessAsync("pnputil.exe", "/scan-devices", token, 60);

        // ---- narzedzia ----
        private static async Task<List<string[]>> RunPowerShellAsync(string script, IProgress<string>? progress, CancellationToken token)
        {
            string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand {encoded}",
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8
            };
            var result = new List<string[]>();
            using var proc = new Process { StartInfo = psi };
            proc.OutputDataReceived += (_, e) =>
            {
                if (string.IsNullOrWhiteSpace(e.Data)) return;
                var p = e.Data.Split('\t');
                if (p[0] == "STAGE") progress?.Report(p.Length > 1 ? p[1] : "");
                else lock (result) result.Add(p);
            };
            proc.Start();
            proc.BeginOutputReadLine();
            _ = proc.StandardError.ReadToEndAsync();
            try { await proc.WaitForExitAsync(token); }
            catch (OperationCanceledException) { try { proc.Kill(true); } catch { } throw; }
            proc.WaitForExit();
            lock (result) return result.ToList();
        }

        private static async Task<string> RunProcessAsync(string file, string args, CancellationToken token, int timeoutSec)
        {
            var psi = new ProcessStartInfo
            {
                FileName = file, Arguments = args, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8
            };
            using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Nie udało się uruchomić " + file);
            var outTask = proc.StandardOutput.ReadToEndAsync();
            _ = proc.StandardError.ReadToEndAsync();
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
            cts.CancelAfter(TimeSpan.FromSeconds(timeoutSec));
            try { await proc.WaitForExitAsync(cts.Token); }
            catch (OperationCanceledException) { try { proc.Kill(true); } catch { } if (token.IsCancellationRequested) throw; }
            return await outTask;
        }

        private static async Task<(int Code, string Output)> RunProcessExitAsync(string file, string args, CancellationToken token, int timeoutSec)
        {
            var psi = new ProcessStartInfo
            {
                FileName = file, Arguments = args, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Nie udało się uruchomić " + file);
            var outTask = proc.StandardOutput.ReadToEndAsync();
            _ = proc.StandardError.ReadToEndAsync();
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
            cts.CancelAfter(TimeSpan.FromSeconds(timeoutSec));
            try { await proc.WaitForExitAsync(cts.Token); }
            catch (OperationCanceledException) { try { proc.Kill(true); } catch { } if (token.IsCancellationRequested) throw; return (-1, ""); }
            return (proc.ExitCode, await outTask);
        }
    }
}
