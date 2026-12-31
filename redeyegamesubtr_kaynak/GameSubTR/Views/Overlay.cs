using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using GameSubTR.Models;
using GameSubTR.Services;

namespace GameSubTR.Views;

public sealed class Overlay : Window
{
    private readonly Canvas _canvas = new();
    private readonly AppSettings _settings;

    public Overlay(AppSettings settings)
    {
        _settings = settings;
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        Topmost = true; ShowInTaskbar = false; ShowActivated = false;
        Left = SystemParameters.VirtualScreenLeft; Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth; Height = SystemParameters.VirtualScreenHeight;
        Content = _canvas;
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            // tıklamayı geçir, odak alma, ekran yakalamada görünme
            Native.SetWindowLong(h, -20, Native.GetWindowLong(h, -20) | 0x20 | 0x80 | 0x80000 | 0x08000000);
            Native.SetWindowDisplayAffinity(h, 0x11);
        };
    }

    public void SetItems(IReadOnlyList<(ScreenText Source, string Turkish)> items)
    {
        _canvas.Children.Clear();
        foreach (var (source, turkish) in items)
        {
            Point a = _canvas.PointFromScreen(new Point(source.X, source.Y));
            Point b = _canvas.PointFromScreen(new Point(source.X + source.W, source.Y + source.H));
            var label = new Border
            {
                Padding = new Thickness(8, 2, 8, 2),
                Background = new SolidColorBrush(Colors.Black) { Opacity = _settings.BackgroundOpacity },
                Child = new TextBlock
                {
                    Text = _settings.ShowEnglish ? source.Text + "\n" + turkish : turkish,
                    FontSize = _settings.FontSize * 0.8,
                    Foreground = Brushes.White,
                    TextWrapping = TextWrapping.Wrap,
                    TextAlignment = TextAlignment.Center,
                    MaxWidth = Math.Max(b.X - a.X + 80, 320)
                }
            };
            label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Size size = label.DesiredSize;
            double left = Math.Max(0, Math.Min((a.X + b.X - size.Width) / 2, _canvas.ActualWidth - size.Width));
            double top = a.Y - size.Height - 4;
            if (top < 0) top = b.Y + 4;
            Canvas.SetLeft(label, left);
            Canvas.SetTop(label, top);
            _canvas.Children.Add(label);
        }
    }
}
