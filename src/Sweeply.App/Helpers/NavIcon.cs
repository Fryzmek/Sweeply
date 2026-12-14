using System.Windows;

namespace Sweeply.App.Helpers
{
    /// <summary>Wlasciwosci dolaczane do przyciskow nawigacji i kafelkow (ikona oraz kolor akcentu).</summary>
    public static class NavIcon
    {
        private static readonly System.Windows.Media.Brush DefaultAccent = CreateDefaultAccent();

        private static System.Windows.Media.Brush CreateDefaultAccent()
        {
            var b = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(124, 92, 255));
            b.Freeze();
            return b;
        }

        public static readonly DependencyProperty GlyphProperty =
            DependencyProperty.RegisterAttached("Glyph", typeof(string), typeof(NavIcon), new PropertyMetadata(string.Empty));

        public static readonly DependencyProperty AccentProperty =
            DependencyProperty.RegisterAttached("Accent", typeof(System.Windows.Media.Brush), typeof(NavIcon), new PropertyMetadata(DefaultAccent));

        public static string GetGlyph(DependencyObject d) => (string)d.GetValue(GlyphProperty);
        public static void SetGlyph(DependencyObject d, string value) => d.SetValue(GlyphProperty, value);

        public static System.Windows.Media.Brush GetAccent(DependencyObject d) => (System.Windows.Media.Brush)d.GetValue(AccentProperty);
        public static void SetAccent(DependencyObject d, System.Windows.Media.Brush value) => d.SetValue(AccentProperty, value);
    }
}
