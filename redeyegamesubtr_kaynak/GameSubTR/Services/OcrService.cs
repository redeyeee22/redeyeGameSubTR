using System.Drawing;
using System.IO;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace GameSubTR.Services;

public sealed class OcrService
{
    private readonly OcrEngine _engine = OcrEngine.TryCreateFromLanguage(new Language("en-US"))
        ?? throw new InvalidOperationException("Windows İngilizce OCR bileşeni kurulu değil.");

    public async Task<string> ReadAsync(int x, int y, int width, int height)
    {
        using var shot = new Bitmap(width, height);
        using (var g = Graphics.FromImage(shot))
            g.CopyFromScreen(x, y, 0, 0, shot.Size);
        double scale = Math.Min(2.0, (double)OcrEngine.MaxImageDimension / Math.Max(width, height));
        using var big = new Bitmap(shot, (int)(width * scale), (int)(height * scale));
        using var stream = new MemoryStream();
        big.Save(stream, System.Drawing.Imaging.ImageFormat.Bmp);
        stream.Position = 0;
        var decoder = await BitmapDecoder.CreateAsync(stream.AsRandomAccessStream());
        using var bitmap = await decoder.GetSoftwareBitmapAsync();
        var result = await _engine.RecognizeAsync(bitmap);
        return string.Join(" ", result.Lines.Select(l => l.Text)).Trim();
    }
}
