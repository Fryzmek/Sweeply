using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Sweeply.App.Models;

namespace Sweeply.App.Services
{
    /// <summary>
    /// Pokazuje baterie urzadzen NA GLOWNEJ ikonie Sweeply w zasobniku: ikona dostaje znaczek z najnizszym poziomem,
    /// a podpowiedz (tooltip) listuje wszystkie wybrane urzadzenia. Zadnych osobnych ikon.
    /// </summary>
    public sealed class BatteryTrayManager : IDisposable
    {
        private readonly NotifyIcon _main;
        private readonly Icon _baseIcon;
        private Icon? _badged;

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool DestroyIcon(IntPtr handle);

        public BatteryTrayManager(NotifyIcon main, Icon baseIcon)
        {
            _main = main;
            _baseIcon = baseIcon;
        }

        public void Update(IEnumerable<BatteryDeviceItem> items)
        {
            var list = items.Where(i => i.ShowInTray && i.Percent >= 0).OrderBy(i => i.Percent).ToList();
            if (list.Count == 0) { Clear(); return; }

            var low = list[0];
            var icon = Render(_baseIcon, low.Percent, low.IsCharging, low.IsOff);
            var old = _badged;
            _main.Icon = icon;
            _badged = icon;
            old?.Dispose();

            // NotifyIcon.Text: maksymalnie 127 znakow
            var lines = new List<string> { "Sweeply" };
            foreach (var i in list)
            {
                string line = $"{Short(i.Name)}: {i.PercentText}" + (i.IsCharging ? " ⚡" : i.IsOff ? " (ost.)" : "");
                if (string.Join("\n", lines.Append(line)).Length > 120) break;
                lines.Add(line);
            }
            _main.Text = string.Join("\n", lines);
        }

        private static string Short(string s) => s.Length > 22 ? s[..21] + "…" : s;

        public void Clear()
        {
            try
            {
                _main.Icon = _baseIcon;
                _main.Text = "Sweeply";
            }
            catch { }
            _badged?.Dispose();
            _badged = null;
        }

        private static Icon Render(Icon baseIcon, int percent, bool charging, bool off)
        {
            using var bmp = new Bitmap(32, 32);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);

                using (var big = new Icon(baseIcon, new Size(32, 32)))
                    g.DrawIcon(big, new Rectangle(0, 0, 32, 32));

                Color fill = off ? Color.FromArgb(110, 120, 140)
                    : charging ? Color.FromArgb(45, 190, 150)
                    : percent <= 15 ? Color.FromArgb(235, 85, 95)
                    : percent <= 35 ? Color.FromArgb(240, 170, 50)
                    : Color.FromArgb(60, 140, 235);

                var rect = new Rectangle(8, 15, 24, 17);
                using var path = new GraphicsPath();
                int r = 7;
                path.AddArc(rect.X, rect.Y, r, r, 180, 90);
                path.AddArc(rect.Right - r, rect.Y, r, r, 270, 90);
                path.AddArc(rect.Right - r, rect.Bottom - r, r, r, 0, 90);
                path.AddArc(rect.X, rect.Bottom - r, r, r, 90, 90);
                path.CloseFigure();
                using var outline = new Pen(Color.FromArgb(230, 14, 20, 30), 2f);
                g.DrawPath(outline, path);
                using var br = new SolidBrush(fill);
                g.FillPath(br, path);

                string txt = percent >= 100 ? "100" : percent.ToString();
                float size = txt.Length >= 3 ? 10f : 13f;
                using var font = new Font("Segoe UI", size, FontStyle.Bold, GraphicsUnit.Pixel);
                using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(txt, font, Brushes.White, new RectangleF(rect.X, rect.Y, rect.Width, rect.Height + 1), sf);
            }

            IntPtr h = bmp.GetHicon();
            try
            {
                using var tmp = Icon.FromHandle(h);
                return (Icon)tmp.Clone();
            }
            finally
            {
                DestroyIcon(h);
            }
        }

        public void Dispose() => Clear();
    }
}
