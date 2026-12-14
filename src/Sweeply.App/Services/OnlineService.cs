using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using Sweeply.App.Helpers;

namespace Sweeply.App.Services
{
    /// <summary>Funkcje online poza licencja: aktualizacje, okres probny, zgloszenia bledow.</summary>
    public class OnlineService
    {
        private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };

        public static Version CurrentVersion => Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0);
        public static string CurrentVersionText => $"{CurrentVersion.Major}.{CurrentVersion.Minor}.{Math.Max(0, CurrentVersion.Build)}";

        public record UpdateInfo(string Version, string Url, string Notes);

        /// <summary>Zwraca informacje o nowszej wersji albo null (brak nowszej / brak polaczenia).</summary>
        public async Task<UpdateInfo?> CheckUpdateAsync()
        {
            try
            {
                using var doc = JsonDocument.Parse(await Http.GetStringAsync(AppInfo.ServerUrl + "/api/update/latest"));
                var root = doc.RootElement;
                string ver = root.TryGetProperty("version", out var v) ? v.GetString() ?? "" : "";
                string url = root.TryGetProperty("url", out var u) ? u.GetString() ?? "" : "";
                string notes = root.TryGetProperty("notes", out var n) ? n.GetString() ?? "" : "";
                if (!Version.TryParse(ver, out var latest)) return null;
                var cur = new Version(CurrentVersion.Major, CurrentVersion.Minor, Math.Max(0, CurrentVersion.Build));
                if (latest <= cur) return null;
                if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) url = AppInfo.ServerUrl + "/download";
                return new UpdateInfo(ver, url, notes);
            }
            catch { return await CheckGithubUpdateAsync(); }
        }

        /// <summary>Zapasowe sprawdzanie wydan na GitHubie (dziala tez w wersji publicznej bez serwera licencji).</summary>
        public async Task<UpdateInfo?> CheckGithubUpdateAsync()
        {
            try
            {
                string api = AppInfo.GithubReleasesApi;
                if (string.IsNullOrWhiteSpace(api)) return null;
                using var req = new HttpRequestMessage(HttpMethod.Get, api);
                req.Headers.TryAddWithoutValidation("User-Agent", "Sweeply");
                req.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");
                using var resp = await Http.SendAsync(req);
                if (!resp.IsSuccessStatusCode) return null;
                using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
                var root = doc.RootElement;
                string tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
                string url = root.TryGetProperty("html_url", out var u) ? u.GetString() ?? "" : "";
                string notes = root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
                if (!Version.TryParse(tag.TrimStart('v', 'V'), out var latest)) return null;
                var cur = new Version(CurrentVersion.Major, CurrentVersion.Minor, Math.Max(0, CurrentVersion.Build));
                if (latest <= cur) return null;
                if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return null;
                if (notes.Length > 600) notes = notes.Substring(0, 600) + "…";
                return new UpdateInfo(latest.ToString(), url, notes);
            }
            catch { return null; }
        }

        /// <summary>Czy serwer oferuje probe z karta (Stripe) - wtedy probe uruchamia sie na stronie www.</summary>
        public async Task<bool> IsCardTrialAsync()
        {
            try
            {
                using var doc = JsonDocument.Parse(await Http.GetStringAsync(AppInfo.ServerUrl + "/api/public/config"));
                return doc.RootElement.TryGetProperty("cardTrial", out var c) && c.ValueKind == JsonValueKind.True;
            }
            catch { return false; }
        }

        /// <summary>Prosi serwer o 7-dniowy klucz probny dla tego komputera.</summary>
        public async Task<(bool Ok, string KeyOrError)> StartTrialAsync(string hardwareId, string machineName)
        {
            try
            {
                var resp = await Http.PostAsJsonAsync(AppInfo.ServerUrl + "/api/trial", new { HardwareId = hardwareId, MachineName = machineName });
                string body = await resp.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(body);
                if (resp.IsSuccessStatusCode && doc.RootElement.TryGetProperty("key", out var k))
                    return (true, k.GetString() ?? "");
                string err = doc.RootElement.TryGetProperty("error", out var e) ? e.GetString() ?? "Błąd serwera." : "Błąd serwera.";
                return (false, err);
            }
            catch (Exception ex) { return (false, "Brak połączenia z serwerem: " + ex.Message); }
        }

        public async Task<bool> SendReportAsync(string message, string email, string log)
        {
            try
            {
                var resp = await Http.PostAsJsonAsync(AppInfo.ServerUrl + "/api/report", new { Message = message, Email = email, Version = CurrentVersionText, Log = log });
                return resp.IsSuccessStatusCode;
            }
            catch { return false; }
        }
    }
}
