using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using GameSubTR.Services;

namespace GameSubTR.Views;

public sealed class RegionSelector : Window
{
    private readonly Canvas _canvas = new();
    private readonly Rectangle _box = new() { Stroke = Brushes.Yellow, StrokeThickness = 2 };
    private System.Windows.Point _start;
    private Native.Point _first;
    public Int32Rect Region { get; private set; }

    public RegionSelector()
    {
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Topmost = true;
        Background = new SolidColorBrush(Color.FromArgb(70, 0, 0, 0));
        Left = SystemParameters.VirtualScreenLeft; Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth; Height = SystemParameters.VirtualScreenHeight;
        Cursor = Cursors.Cross; Content = _canvas; _canvas.Children.Add(_box);
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        MouseLeftButtonDown += (_, e) => { _start = e.GetPosition(_canvas); Native.GetCursorPos(out _first); CaptureMouse(); };
        MouseMove += (_, e) =>
        {
            if (!IsMouseCaptured) return;
            var r = new Rect(_start, e.GetPosition(_canvas));
            Canvas.SetLeft(_box, r.X); Canvas.SetTop(_box, r.Y);
            _box.Width = r.Width; _box.Height = r.Height;
        };
        MouseLeftButtonUp += (_, _) =>
        {
            if (!IsMouseCaptured) return;
            ReleaseMouseCapture(); Native.GetCursorPos(out var last);
            int w = Math.Abs(last.X - _first.X), h = Math.Abs(last.Y - _first.Y);
            if (w < 40 || h < 15) return;
            Region = new Int32Rect(Math.Min(last.X, _first.X), Math.Min(last.Y, _first.Y), w, h);
            DialogResult = true;
        };
    }
}
