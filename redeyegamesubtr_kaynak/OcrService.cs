using System.Drawing;
using System.IO;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace GameSubTR.Services;

// Konum ekran pikselidir.
public sealed record ScreenText(string Text, double X, double Y, double W, double H);

public sealed class OcrService
{
    private readonly OcrEngine _engine = OcrEngine.TryCreateFromLanguage(new Language("en-US"))
        ?? throw new InvalidOperationException("Windows İngilizce OCR bileşeni kurulu değil.");

    private byte[]? _pixels;
    private (int, int, int, int) _area;
    private List<ScreenText> _last = new();

    public async Task<List<ScreenText>> ReadAsync(int x, int y, int width, int height)
    {
        using var shot = new Bitmap(width, height);
        using (var g = Graphics.FromImage(shot))
            g.CopyFromScreen(x, y, 0, 0, shot.Size);
        // Görüntü değişmediyse OCR yapma.
        var data = shot.LockBits(new Rectangle(0, 0, width, height), System.Drawing.Imaging.ImageLockMode.ReadOnly, shot.PixelFormat);
        var pixels = new byte[data.Stride * height];
        System.Runtime.InteropServices.Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
        shot.UnlockBits(data);
        if (_area == (x, y, width, height) && pixels.AsSpan().SequenceEqual(_pixels.AsSpan())) return _last;
        double scale = Math.Min(height > 400 ? 1.6 : 2.0, (double)OcrEngine.MaxImageDimension / Math.Max(width, height));
        using var big = new Bitmap(shot, (int)(width * scale), (int)(height * scale));
        using var stream = new MemoryStream();
        big.Save(stream, System.Drawing.Imaging.ImageFormat.Bmp);
        stream.Position = 0;
        var decoder = await BitmapDecoder.CreateAsync(stream.AsRandomAccessStream());
        using var bitmap = await decoder.GetSoftwareBitmapAsync();
        var result = await _engine.RecognizeAsync(bitmap);

        var blocks = new List<ScreenText>();
        void Add(List<OcrWord> words)
        {
            if (words.Count == 0) return;
            string text = string.Join(" ", words.Select(w => w.Text));
            // Arka plandan okunan anlamsız parçaları ele.
            if (text.Count(char.IsLetter) < 2 || text.IndexOfAny("aeiouyAEIOUY".ToCharArray()) < 0
                || text.Count(c => char.IsLetterOrDigit(c) || c == ' ') < text.Length * 0.7) return;
            double left = words.Min(w => w.BoundingRect.Left) / scale + x;
            double top = words.Min(w => w.BoundingRect.Top) / scale + y;
            double right = words.Max(w => w.BoundingRect.Right) / scale + x;
            double bottom = words.Max(w => w.BoundingRect.Bottom) / scale + y;
            // Alt alta duran satırlar aynı cümledir.
            int i = blocks.FindLastIndex(b => top > b.Y && top - (b.Y + b.H) < (bottom - top) * 1.4
                && left < b.X + b.W && right > b.X);
            if (i < 0) { blocks.Add(new(text, left, top, right - left, bottom - top)); return; }
            var p = blocks[i];
            double l = Math.Min(left, p.X);
            blocks[i] = new(p.Text + " " + text, l, p.Y, Math.Max(right, p.X + p.W) - l, bottom - p.Y);
        }

        foreach (var line in result.Lines)
        {
            var words = new List<OcrWord>();
            double tall = line.Words.Max(w => w.BoundingRect.Height);
            foreach (var word in line.Words)
            {
                // Büyük boşluk: ayrı seçenek kutusu.
                if (words.Count > 0 && word.BoundingRect.Left - words[^1].BoundingRect.Right > tall * 3)
                {
                    Add(words);
                    words.Clear();
                }
                words.Add(word);
            }
            Add(words);
        }
        (_pixels, _area) = (pixels, (x, y, width, height));
        return _last = blocks;
    }
}
