using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using GameSubTR.Models;
using GameSubTR.Services;

namespace GameSubTR.Views;

public sealed class Overlay : Window
{
    private readonly TextBlock _text = new() { Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
    private readonly Border _border = new() { Padding = new Thickness(12, 6, 12, 6), HorizontalAlignment = HorizontalAlignment.Center, Visibility = Visibility.Hidden };

    public Overlay(AppSettings s)
    {
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        Topmost = true; ShowInTaskbar = false; ShowActivated = false; SizeToContent = SizeToContent.Height;
        Width = SystemParameters.PrimaryScreenWidth * 0.7;
        Left = SystemParameters.PrimaryScreenWidth * 0.15;
        _text.FontSize = s.FontSize;
        _border.Background = new SolidColorBrush(Colors.Black) { Opacity = s.BackgroundOpacity };
        _border.Child = _text; Content = _border;
        SizeChanged += (_, _) => Top = SystemParameters.PrimaryScreenHeight - ActualHeight - 60;
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            // tıklamayı geçir, odak alma, ekran yakalamada görünme
            Native.SetWindowLong(h, -20, Native.GetWindowLong(h, -20) | 0x20 | 0x80 | 0x80000 | 0x08000000);
            Native.SetWindowDisplayAffinity(h, 0x11);
        };
    }

    public void SetText(string text)
    {
        _text.Text = text;
        _border.Visibility = text.Length == 0 ? Visibility.Hidden : Visibility.Visible;
    }
}
