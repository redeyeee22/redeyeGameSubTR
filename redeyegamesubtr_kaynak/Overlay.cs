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

    private List<(ScreenText Source, string Turkish)> _shown = new();
    private readonly List<(ScreenText Source, string Turkish, long Gone)> _old = new();

    private static bool Overlaps(ScreenText a, ScreenText b) =>
        a.X < b.X + b.W && b.X < a.X + a.W && a.Y < b.Y + b.H && b.Y < a.Y + a.H;

    // OCR'ın aynı yazıyı biraz farklı okuması "eski altyazı" sayılmasın.
    private static bool Similar(string a, string b)
    {
        var x = a.ToLowerInvariant().Split(' ').ToHashSet();
        var y = b.ToLowerInvariant().Split(' ').ToHashSet();
        return x.Count(y.Contains) > Math.Min(x.Count, y.Count) * 0.6;
    }

    private Border Label(string text, double maxWidth, double opacity)
    {
        var label = new Border
        {
            Opacity = opacity,
            Padding = new Thickness(8, 2, 8, 2),
            Background = new SolidColorBrush(Colors.Black) { Opacity = _settings.BackgroundOpacity },
            Child = new TextBlock
            {
                Text = text,
                FontSize = _settings.FontSize * 0.8,
                Foreground = Brushes.White,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                MaxWidth = maxWidth
            }
        };
        label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return label;
    }

    private void Place(Border label, double center, double top)
    {
        Canvas.SetLeft(label, Math.Max(0, Math.Min(center - label.DesiredSize.Width / 2, _canvas.ActualWidth - label.DesiredSize.Width)));
        Canvas.SetTop(label, top);
        _canvas.Children.Add(label);
    }

    public void SetItems(IReadOnlyList<(ScreenText Source, string Turkish)> items)
    {
        long now = Environment.TickCount64;
        foreach (var gone in _shown.Where(o => !items.Any(n => n.Source.Text == o.Source.Text)))
        {
            _old.RemoveAll(o => Overlaps(o.Source, gone.Source));
            _old.Add((gone.Source, gone.Turkish, now));
        }
        _old.RemoveAll(o => now - o.Gone > 8000);
        _shown = items.ToList();
        _canvas.Children.Clear();
        foreach (var (source, turkish) in items)
        {
            Point a = _canvas.PointFromScreen(new Point(source.X, source.Y));
            Point b = _canvas.PointFromScreen(new Point(source.X + source.W, source.Y + source.H));
            double width = Math.Max(b.X - a.X + 80, 320), center = (a.X + b.X) / 2;
            var label = Label(_settings.ShowEnglish ? source.Text + "\n" + turkish : turkish, width, 1);
            double top = a.Y - label.DesiredSize.Height - 4;
            if (top < 0) top = b.Y + 4;
            Place(label, center, top);
            var old = _old.LastOrDefault(o => Overlaps(o.Source, source) && !Similar(o.Source.Text, source.Text));
            if (old.Source is null) continue;
            var faded = Label(old.Turkish, width, 0.45);
            double above = top - faded.DesiredSize.Height - 3;
            if (above >= 0) Place(faded, center, above);
        }
    }
}
