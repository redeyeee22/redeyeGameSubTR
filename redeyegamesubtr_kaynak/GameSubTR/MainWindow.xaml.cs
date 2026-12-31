using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Interop;
using GameSubTR.Views;
using GameSubTR.Models;
using GameSubTR.Services;

namespace GameSubTR;

public partial class MainWindow : Window
{
    private readonly SettingsService _service = new();
    private readonly bool _ready;
    private readonly AppSettings _settings;
    private Overlay? _overlay;
    private CancellationTokenSource? _run;

    public MainWindow()
    {
        InitializeComponent();
        AppSettings s = _settings = _service.Load();
        SizeSlider.Value = s.FontSize;
        OpacitySlider.Value = s.BackgroundOpacity;
        EnglishCheck.IsChecked = s.ShowEnglish;
        _ready = true;
        UpdatePreview();
    }

    private void OnChanged(object sender, RoutedEventArgs e) => UpdatePreview();

    private void UpdatePreview()
    {
        if (!_ready) return;
        Turkish.FontSize = SizeSlider.Value;
        English.FontSize = SizeSlider.Value * 0.75;
        English.Visibility = EnglishCheck.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PreviewBox.Background = new SolidColorBrush(Colors.Black) { Opacity = OpacitySlider.Value };
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        try
        {
            Store();
            Status.Text = "Ayarlar kaydedildi.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status.Text = "Kaydedilemedi. Uygulamayı yazma izni olan bir klasöre taşıyın. " + ex.Message;
        }
    }

    private void Store()
    {
        _settings.FontSize = SizeSlider.Value;
        _settings.BackgroundOpacity = OpacitySlider.Value;
        _settings.ShowEnglish = EnglishCheck.IsChecked == true;
        _service.Save(_settings);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var h = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(h).AddHook(Hook);
        // F6-F9
        foreach (int key in new[] { 0x75, 0x76, 0x77, 0x78 })
            if (!Native.RegisterHotKey(h, key, 0, (uint)key))
                Status.Text = "Bazı kısayollar başka bir uygulama tarafından kullanılıyor.";
    }

    private IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg != 0x0312) return IntPtr.Zero;
        handled = true;
        if (w == 0x75) { if (_run is null) OnStart(this, new()); else OnStop(this, new()); }
        else if (w == 0x76 && _overlay is not null) { if (_overlay.IsVisible) _overlay.Hide(); else _overlay.Show(); }
        else if (w == 0x77) { EnglishCheck.IsChecked = EnglishCheck.IsChecked != true; _settings.ShowEnglish = EnglishCheck.IsChecked == true; UpdatePreview(); }
        else if (w == 0x78) OnSelect(this, new());
        return IntPtr.Zero;
    }

    private bool _selecting;
    private Translator? _translator;

    private void OnSelect(object sender, RoutedEventArgs e)
    {
        if (_selecting) return;
        _selecting = true;
        OnStop(this, new());
        var selector = new RegionSelector();
        if (selector.ShowDialog() == true)
        {
            var r = selector.Region;
            (_settings.X, _settings.Y, _settings.Width, _settings.Height) = (r.X, r.Y, r.Width, r.Height);
            try { Store(); Status.Text = "Alan kaydedildi."; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Status.Text = ex.Message; }
        }
        _selecting = false;
    }

    private async void OnStart(object sender, RoutedEventArgs e)
    {
        if (_run is not null) return;
        if (_settings.Width == 0) { Status.Text = "Önce altyazı alanını seçin (F9)."; return; }
        var run = _run = new CancellationTokenSource();
        try
        {
            var ocr = new OcrService();
            _overlay = new Overlay(_settings);
            _overlay.Show();
            Status.Text = "Model yükleniyor.";
            var translator = _translator ??= await Task.Run(() => new Translator());
            if (run.IsCancellationRequested) return;
            Status.Text = "Çeviri çalışıyor.";
            string previous = "", logged = "";
            while (!run.IsCancellationRequested)
            {
                string text = await ocr.ReadAsync(_settings.X, _settings.Y, _settings.Width, _settings.Height);
                if (run.IsCancellationRequested) break;
                if (text == previous) // iki okuma aynıysa çevir
                {
                    string turkish = text.Length == 0 ? "" : await Task.Run(() => translator.Translate(text));
                    if (run.IsCancellationRequested) break;
                    turkish = UserFiles.ApplyGlossary(turkish);
                    if (text.Length > 0 && text != logged) UserFiles.Log(logged = text, turkish);
                    _overlay?.SetText(_settings.ShowEnglish && text.Length > 0 ? text + "\n" + turkish : turkish);
                }
                previous = text;
                await Task.Delay(350, run.Token);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Status.Text = "Hata: " + ex.Message; if (_run == run) OnStop(this, new()); }
    }

    private void OnHistory(object sender, RoutedEventArgs e) => OpenFile(UserFiles.History, "Zaman | İngilizce | Türkçe");

    private void OnGlossary(object sender, RoutedEventArgs e) => OpenFile(UserFiles.Glossary, "# çeviride çıkan=olmasını istediğin");

    private void OpenFile(string path, string header)
    {
        try { UserFiles.Open(path, header); }
        catch (Exception ex) { Status.Text = "Dosya açılamadı: " + ex.Message; }
    }

    private void OnStop(object sender, RoutedEventArgs e)
    {
        _run?.Cancel();
        _run = null;
        _overlay?.Close();
        _overlay = null;
    }

    protected override void OnClosed(EventArgs e)
    {
        OnStop(this, new());
        base.OnClosed(e);
    }
}
