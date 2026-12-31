using System.Collections.Concurrent;
using System.Threading.Channels;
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
            var pending = new ConcurrentStack<string>(); // en yeni önce
            var signal = new SemaphoreSlim(0);
            var done = new ConcurrentDictionary<string, string>();
            var requested = new HashSet<string>();
            var entries = new Dictionary<string, (ScreenText Source, long Last, long Shown)>();
            var previous = new HashSet<string>();
            var token = run.Token;
            // Çeviri ayrı iş parçacığında: OCR beklemeden okumaya devam eder.
            var worker = Task.Run(async () =>
            {
                while (true)
                {
                    await signal.WaitAsync(token);
                    if (!pending.TryPop(out var text)) continue;
                    string turkish;
                    lock (translator) turkish = translator.Translate(text);
                    turkish = UserFiles.ApplyGlossary(turkish);
                    UserFiles.Log(text, turkish);
                    done[text] = turkish;
                }
            });
            while (!token.IsCancellationRequested)
            {
                if (worker.IsFaulted) await worker;
                var blocks = await ocr.ReadAsync(_settings.X, _settings.Y, _settings.Width, _settings.Height);
                if (token.IsCancellationRequested) break;
                long now = Environment.TickCount64;
                foreach (var block in blocks)
                {
                    // Noktalamayla biten cümle hemen, diğerleri iki okumada aynıysa çevrilir.
                    if (!previous.Contains(block.Text) && !".!?…".Contains(block.Text[^1])) continue;
                    long first = entries.TryGetValue(block.Text, out var old) ? old.Shown : 0;
                    entries[block.Text] = (block, now, first);
                    if (requested.Add(block.Text)) { pending.Push(block.Text); signal.Release(); }
                }
                previous = blocks.Select(x => x.Text).ToHashSet();

                var items = new List<(ScreenText Source, string Turkish)>();
                foreach (var (text, entry) in entries.OrderByDescending(x => x.Value.Last).ToList())
                {
                    long hold = Math.Min(1500 + text.Length * 40, 4000);
                    bool onScreen = now - entry.Last < 600;
                    bool holding = entry.Shown != 0 && now - entry.Shown < hold;
                    if (!onScreen && !holding && (entry.Shown != 0 || now - entry.Last > 6000)) { entries.Remove(text); continue; }
                    if (!done.TryGetValue(text, out var turkish) || items.Any(i => Overlaps(i.Source, entry.Source))) continue;
                    if (entry.Shown == 0) entries[text] = (entry.Source, entry.Last, now);
                    items.Add((entry.Source, turkish));
                }
                _overlay?.SetItems(items);
                await Task.Delay(60, token);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Status.Text = "Hata: " + ex.Message; if (_run == run) OnStop(this, new()); }
    }

    private static bool Overlaps(ScreenText a, ScreenText b) =>
        a.X < b.X + b.W && b.X < a.X + a.W && a.Y < b.Y + b.H && b.Y < a.Y + a.H;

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
