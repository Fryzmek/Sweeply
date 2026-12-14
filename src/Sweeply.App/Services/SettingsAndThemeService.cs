using System;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using Sweeply.App.Models;

namespace Sweeply.App.Services
{
    public class SettingsAndThemeService
    {
        private readonly string _settingsPath;
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AppRunName = "SweeplyApp";

        public SettingsAndThemeService()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sweeply");
            Directory.CreateDirectory(dir);
            _settingsPath = Path.Combine(dir, "settings.json");
        }

        public AppSettingsModel LoadSettings()
        {
            try
            {
                if (File.Exists(_settingsPath))
                {
                    var loaded = JsonSerializer.Deserialize<AppSettingsModel>(File.ReadAllText(_settingsPath));
                    if (loaded != null) return loaded;
                }
            }
            catch { }
            return new AppSettingsModel();
        }

        public void SaveSettings(AppSettingsModel settings)
        {
            try
            {
                File.WriteAllText(_settingsPath, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
                ApplyWindowsStartup(settings.RunOnWindowsStartup);
            }
            catch { }
        }

        private void ApplyWindowsStartup(bool enable)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey, true);
                if (key == null) return;
                if (enable)
                {
                    string? exePath = Environment.ProcessPath ?? AppContext.BaseDirectory;
                    if (!string.IsNullOrWhiteSpace(exePath))
                        key.SetValue(AppRunName, $"\"{exePath}\"");
                }
                else
                {
                    key.DeleteValue(AppRunName, false);
                }
            }
            catch { }
        }

        private sealed record Palette(string BgMain, string BgSidebar, string BgCard, string BgElevated, string BgHover,
            string Accent, string Glow, string Gold, string Success, string Danger,
            string TextPrimary, string TextSecondary, string TextMuted, string Border, string Grad2);

        private static readonly System.Collections.Generic.Dictionary<string, Palette> Palettes = new()
        {
            ["Dark"] = new("#0F1620", "#141C28", "#1B2433", "#243044", "#2E3C54", "#4C9AFF", "#7FBBFF", "#F5B83D", "#3DD6A0", "#F26D78", "#EEF3FA", "#A9B8CF", "#71829E", "#2A3750", "#2DD4BF"),
            ["Light"] = new("#F1F5F9", "#E2E8F0", "#FFFFFF", "#F8FAFC", "#CBD5E1", "#2F7DE1", "#1D63C4", "#D97706", "#059669", "#DC2626", "#0F172A", "#334155", "#64748B", "#CBD5E1", "#14B8A6"),
            ["Amoled"] = new("#000000", "#07070A", "#101014", "#1A1A20", "#25252E", "#4C9AFF", "#7FBBFF", "#F5B83D", "#3DD6A0", "#F26D78", "#F4F6FA", "#B4BBC8", "#7C8494", "#22222B", "#2DD4BF"),
            ["Purple"] = new("#130F1F", "#191328", "#221A35", "#2D2347", "#3A2E5C", "#9B7BFF", "#C0A8FF", "#F5B83D", "#3DD6A0", "#F26D78", "#F1EEFA", "#BDB2D6", "#8678A8", "#35294F", "#E879F9"),
            ["Green"] = new("#0D1713", "#11201A", "#162B22", "#1F3A2E", "#294A3B", "#34D399", "#6EE7B7", "#F5B83D", "#4ADE80", "#F26D78", "#ECF8F1", "#A8C9B8", "#6F9A85", "#233F32", "#A3E635"),
            ["Sunset"] = new("#1A1210", "#221714", "#2D1E1A", "#3B2823", "#4B342D", "#FF8A4C", "#FFB083", "#FFD166", "#3DD6A0", "#F26D78", "#FBF0EA", "#D6BDB1", "#A28375", "#4A332C", "#F43F5E"),
            ["Rose"] = new("#1B0F16", "#23131C", "#2E1925", "#3D2232", "#4E2C41", "#F472B6", "#F9A8D4", "#F5B83D", "#3DD6A0", "#FB7185", "#FBEFF5", "#D9B8C9", "#A57C91", "#4A2A3D", "#A78BFA"),
            ["Ocean"] = new("#0A1A22", "#0E232E", "#132E3C", "#1B3E50", "#245068", "#22D3EE", "#67E8F9", "#F5B83D", "#3DD6A0", "#F26D78", "#EAF7FB", "#A9CAD6", "#6C97A8", "#1F4558", "#3B82F6"),
        };

        public static readonly (string Tag, string Name)[] ThemeList =
        {
            ("System", "Motyw systemu"), ("Dark", "Ciemny"), ("Light", "Jasny"), ("Amoled", "AMOLED (czarny)"),
            ("Purple", "Fiolet"), ("Green", "Zieleń"), ("Sunset", "Zachód słońca"), ("Rose", "Róż"), ("Ocean", "Ocean")
        };

        public void ApplyTheme(string themeMode)
        {
            string resolved = themeMode;
            if (themeMode == "System")
                resolved = IsWindowsLightTheme() ? "Light" : "Dark";
            if (!Palettes.TryGetValue(resolved, out var p))
                p = Palettes["Dark"];

            SetColor("BgMain", p.BgMain);
            SetColor("BgSidebar", p.BgSidebar);
            SetColor("BgCard", p.BgCard);
            SetColor("BgElevated", p.BgElevated);
            SetColor("BgHover", p.BgHover);
            SetColor("AccentBrush", p.Accent);
            SetColor("AccentGlow", p.Glow);
            SetColor("AccentGold", p.Gold);
            SetColor("SuccessBrush", p.Success);
            SetColor("DangerBrush", p.Danger);
            SetColor("TextPrimary", p.TextPrimary);
            SetColor("TextSecondary", p.TextSecondary);
            SetColor("TextMuted", p.TextMuted);
            SetColor("BorderSubtle", p.Border);

            // Gradienty marki: zmieniamy kolory istniejacych pędzli, zeby zmiana dzialala od razu.
            TintGradient("AccentGradient", p.Accent, p.Grad2);
            TintGradient("HeroBrush", p.Accent, p.Accent, p.Grad2);
            TintGradient("NavActiveBrush", "#55" + p.Accent.TrimStart('#'), "#15" + p.Accent.TrimStart('#'));
        }

        private static void TintGradient(string key, params string[] colors)
        {
            try
            {
                if (System.Windows.Application.Current.Resources[key] is System.Windows.Media.LinearGradientBrush brush && !brush.IsFrozen)
                {
                    for (int i = 0; i < brush.GradientStops.Count && i < colors.Length; i++)
                        brush.GradientStops[i].Color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(colors[i]);
                }
            }
            catch { }
        }

        /// <summary>Tryb prosty: gradienty zamieniane na jednolite kolory (wywolac PRZED InitializeComponent okna).</summary>
        public void ApplySimpleLook(bool simple)
        {
            if (!simple) return;
            var res = System.Windows.Application.Current.Resources;
            void Solid(string key, string hex)
            {
                var c = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
                res[key] = new System.Windows.Media.SolidColorBrush(c);
            }
            Solid("AccentGradient", "#3F8CF0");
            Solid("DangerGradient", "#E5484D");
            Solid("SuccessGradient", "#2FB985");
            Solid("NavActiveBrush", "#333F8CF0");
            Solid("HeroBrush", "#2F6FD0");
        }

        private static void SetColor(string resourceKey, string hex)
        {
            var color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
            System.Windows.Application.Current.Resources[resourceKey] = new System.Windows.Media.SolidColorBrush(color);
        }

        private static bool IsWindowsLightTheme()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false);
                var val = key?.GetValue("AppsUseLightTheme");
                return val is int i && i == 1;
            }
            catch
            {
                return false;
            }
        }
    }
}
