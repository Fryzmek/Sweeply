using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Sweeply.App.Services
{
    public class DiskHealthItem
    {
        public string Name { get; set; } = string.Empty;
        public string MediaType { get; set; } = string.Empty;
        public string SizeText { get; set; } = string.Empty;
        public string Health { get; set; } = string.Empty;
        public string Temperature { get; set; } = "-";
        public string Wear { get; set; } = "-";
        public string PowerOn { get; set; } = "-";
        public string Errors { get; set; } = "-";
        public string Verdict { get; set; } = string.Empty;
        public bool Good { get; set; }
    }

    /// <summary>Stan zdrowia dyskow (SSD/HDD): ocena Windows, temperatura, zuzycie, godziny pracy, bledy.</summary>
    public class DiskHealthService
    {
        private const string Script = @"
$ErrorActionPreference = 'SilentlyContinue'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$t = [char]9
Get-PhysicalDisk | ForEach-Object {
  $d = $_
  $r = $null
  try { $r = $d | Get-StorageReliabilityCounter } catch {}
  $temp = ''; $wear = ''; $hours = ''; $err = ''
  if ($r) { $temp = '' + $r.Temperature; $wear = '' + $r.Wear; $hours = '' + $r.PowerOnHours; $err = '' + ($r.ReadErrorsTotal + $r.WriteErrorsTotal) }
  $size = [math]::Round($d.Size / 1GB, 0)
  Write-Output ('DISK' + $t + $d.FriendlyName + $t + $d.MediaType + $t + $size + $t + $d.HealthStatus + $t + $d.OperationalStatus + $t + $temp + $t + $wear + $t + $hours + $t + $err)
}
";

        public Task<List<DiskHealthItem>> ReadAsync(CancellationToken token) => Task.Run(async () =>
        {
            var list = new List<DiskHealthItem>();
            string enc = Convert.ToBase64String(Encoding.Unicode.GetBytes(Script));
            var psi = new ProcessStartInfo("powershell.exe", $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand {enc}")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8
            };
            using var p = Process.Start(psi) ?? throw new InvalidOperationException("Nie udało się uruchomić PowerShell.");
            _ = p.StandardError.ReadToEndAsync();
            string o = await p.StandardOutput.ReadToEndAsync();
            try { await p.WaitForExitAsync(token); } catch (OperationCanceledException) { try { p.Kill(true); } catch { } throw; }

            foreach (var line in o.Replace("\r", "").Split('\n'))
            {
                var f = line.Split('\t');
                if (f.Length < 10 || f[0] != "DISK") continue;
                var it = new DiskHealthItem
                {
                    Name = f[1],
                    MediaType = f[2] switch { "SSD" => "SSD", "HDD" => "HDD", "SCM" => "SCM", _ => string.IsNullOrWhiteSpace(f[2]) || f[2] == "Unspecified" ? "?" : f[2] },
                    SizeText = f[3] + " GB",
                    Health = f[4] switch { "Healthy" => "Zdrowy", "Warning" => "Ostrzeżenie", "Unhealthy" => "Zły stan", _ => f[4] }
                };
                if (int.TryParse(f[6], out int temp) && temp > 0) it.Temperature = temp + " °C";
                if (int.TryParse(f[7], out int wear) && wear >= 0 && !string.IsNullOrEmpty(f[7])) it.Wear = wear + "% zużycia";
                if (int.TryParse(f[8], out int hrs) && hrs > 0) it.PowerOn = hrs >= 48 ? $"{hrs / 24} dni ({hrs} h)" : hrs + " h";
                if (long.TryParse(f[9], out long errs)) it.Errors = errs.ToString();

                bool hot = int.TryParse(f[6], out int tt) && tt >= 60;
                bool worn = int.TryParse(f[7], out int ww) && ww >= 80;
                bool bad = f[4] != "Healthy";
                it.Good = !hot && !worn && !bad;
                it.Verdict = bad ? "Dysk zgłasza problemy – zrób kopię zapasową danych!"
                    : worn ? "Duże zużycie nośnika – rozważ wymianę."
                    : hot ? "Wysoka temperatura – sprawdź chłodzenie."
                    : "Wszystko w porządku.";
                list.Add(it);
            }
            return list;
        }, token);
    }
}
