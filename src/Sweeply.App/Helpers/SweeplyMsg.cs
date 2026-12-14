using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WpfButton = System.Windows.Controls.Button;
using WpfBrush = System.Windows.Media.Brush;

namespace Sweeply.App.Helpers
{
    /// <summary>Okna komunikatow w stylu Sweeply - zamiennik MessageBox.Show o tej samej sygnaturze.</summary>
    public static class SweeplyMsg
    {
        public static MessageBoxResult Show(string text) => Show(null, text, "Sweeply", MessageBoxButton.OK, MessageBoxImage.None);
        public static MessageBoxResult Show(string text, string caption) => Show(null, text, caption, MessageBoxButton.OK, MessageBoxImage.None);
        public static MessageBoxResult Show(string text, string caption, MessageBoxButton buttons) => Show(null, text, caption, buttons, MessageBoxImage.None);
        public static MessageBoxResult Show(string text, string caption, MessageBoxButton buttons, MessageBoxImage image) => Show(null, text, caption, buttons, image);
        public static MessageBoxResult Show(Window? owner, string text, string caption) => Show(owner, text, caption, MessageBoxButton.OK, MessageBoxImage.None);
        public static MessageBoxResult Show(Window? owner, string text, string caption, MessageBoxButton buttons) => Show(owner, text, caption, buttons, MessageBoxImage.None);

        private static WpfBrush Res(string key, string fallbackHex)
        {
            try
            {
                if (System.Windows.Application.Current?.TryFindResource(key) is WpfBrush b) return b;
            }
            catch { }
            return (WpfBrush)new BrushConverter().ConvertFromString(fallbackHex)!;
        }

        public static MessageBoxResult Show(Window? owner, string text, string caption, MessageBoxButton buttons, MessageBoxImage image)
        {
            MessageBoxResult result = buttons switch
            {
                MessageBoxButton.YesNo => MessageBoxResult.No,
                MessageBoxButton.YesNoCancel => MessageBoxResult.Cancel,
                MessageBoxButton.OKCancel => MessageBoxResult.Cancel,
                _ => MessageBoxResult.OK
            };

            try
            {
                var app = System.Windows.Application.Current;
                if (app == null) return System.Windows.MessageBox.Show(text, caption, buttons, image);

                if (owner == null && app.MainWindow != null && app.MainWindow.IsVisible) owner = app.MainWindow;

                string glyph; string accentKey; string accentHex;
                switch (image)
                {
                    case MessageBoxImage.Error: glyph = "✕"; accentKey = "DangerBrush"; accentHex = "#F26D78"; break;
                    case MessageBoxImage.Warning: glyph = "!"; accentKey = "AccentGold"; accentHex = "#F5B83D"; break;
                    case MessageBoxImage.Question: glyph = "?"; accentKey = "AccentBrush"; accentHex = "#4C9AFF"; break;
                    case MessageBoxImage.Information: glyph = "i"; accentKey = "SuccessBrush"; accentHex = "#3DD6A0"; break;
                    default: glyph = "✦"; accentKey = "AccentBrush"; accentHex = "#4C9AFF"; break;
                }
                WpfBrush accent = Res(accentKey, accentHex);

                var win = new Window
                {
                    WindowStyle = WindowStyle.None,
                    AllowsTransparency = true,
                    Background = System.Windows.Media.Brushes.Transparent,
                    ResizeMode = ResizeMode.NoResize,
                    SizeToContent = SizeToContent.WidthAndHeight,
                    ShowInTaskbar = owner == null,
                    Topmost = owner == null,
                    Title = caption,
                    MaxWidth = 520,
                    MinWidth = 380,
                    WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen
                };
                if (owner != null) win.Owner = owner;

                var card = new Border
                {
                    Background = Res("BgCard", "#1B2433"),
                    BorderBrush = Res("BorderSubtle", "#2A3750"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(16),
                    Margin = new Thickness(18),
                    Padding = new Thickness(24, 22, 24, 20),
                    Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 28, ShadowDepth = 4, Opacity = 0.55, Color = Colors.Black }
                };

                var root = new StackPanel();
                var head = new DockPanel { LastChildFill = true };
                var badge = new Border
                {
                    Width = 42, Height = 42, CornerRadius = new CornerRadius(21), Background = accent, Margin = new Thickness(0, 0, 14, 0),
                    VerticalAlignment = VerticalAlignment.Top,
                    Child = new TextBlock { Text = glyph, Foreground = System.Windows.Media.Brushes.White, FontSize = 20, FontWeight = FontWeights.Bold, HorizontalAlignment = System.Windows.HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                };
                DockPanel.SetDock(badge, Dock.Left);
                head.Children.Add(badge);

                var texts = new StackPanel();
                texts.Children.Add(new TextBlock { Text = caption, FontSize = 17, FontWeight = FontWeights.Bold, Foreground = Res("TextPrimary", "#EEF3FA"), TextWrapping = TextWrapping.Wrap });
                texts.Children.Add(new TextBlock { Text = text, FontSize = 13.5, Foreground = Res("TextSecondary", "#A9B8CF"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), LineHeight = 20 });
                head.Children.Add(texts);
                root.Children.Add(head);

                var bar = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right, Margin = new Thickness(0, 22, 0, 0) };
                WpfButton Make(string label, MessageBoxResult r, bool primary)
                {
                    var b = new WpfButton
                    {
                        Content = label, MinWidth = 96, Height = 36, Margin = new Thickness(10, 0, 0, 0), Padding = new Thickness(18, 0, 18, 0),
                        Cursor = System.Windows.Input.Cursors.Hand, FontWeight = FontWeights.SemiBold,
                        IsDefault = primary
                    };
                    if (app.TryFindResource("PrimaryBtn") is Style st) b.Style = st;
                    if (!primary) b.Background = Res("BgElevated", "#243044");
                    b.Click += (_, _) => { result = r; win.Close(); };
                    return b;
                }

                switch (buttons)
                {
                    case MessageBoxButton.OK:
                        bar.Children.Add(Make("OK", MessageBoxResult.OK, true)); break;
                    case MessageBoxButton.OKCancel:
                        bar.Children.Add(Make("Anuluj", MessageBoxResult.Cancel, false));
                        bar.Children.Add(Make("OK", MessageBoxResult.OK, true)); break;
                    case MessageBoxButton.YesNo:
                        bar.Children.Add(Make("Nie", MessageBoxResult.No, false));
                        bar.Children.Add(Make("Tak", MessageBoxResult.Yes, true)); break;
                    case MessageBoxButton.YesNoCancel:
                        bar.Children.Add(Make("Anuluj", MessageBoxResult.Cancel, false));
                        bar.Children.Add(Make("Nie", MessageBoxResult.No, false));
                        bar.Children.Add(Make("Tak", MessageBoxResult.Yes, true)); break;
                }
                root.Children.Add(bar);
                card.Child = root;
                win.Content = card;

                card.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) { try { win.DragMove(); } catch { } } };
                win.KeyDown += (_, e) => { if (e.Key == Key.Escape) win.Close(); };

                win.ShowDialog();
            }
            catch
            {
                return System.Windows.MessageBox.Show(text, caption, buttons, image);
            }
            return result;
        }
    }
}
