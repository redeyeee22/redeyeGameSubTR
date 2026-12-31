using System.IO;
using System.Text;
using System.Text.Json;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace GameSubTR.Services;

public sealed class Translator : IDisposable
{
    private readonly InferenceSession _encoder, _decoder;
    private readonly Dictionary<string, (int Id, double Score)> _source = new(StringComparer.Ordinal);
    private readonly Dictionary<int, string> _words;
    private readonly int _eos, _pad, _unk, _maxPiece;
    private readonly Dictionary<string, string> _cache = new();

    public Translator()
    {
        string dir = Path.Combine(AppContext.BaseDirectory, "Assets", "models", "translate");
        if (!File.Exists(Path.Combine(dir, "decoder_model.onnx")))
            throw new FileNotFoundException("Çeviri modeli eksik: " + dir);
        var vocab = JsonSerializer.Deserialize<Dictionary<string, int>>(File.ReadAllText(Path.Combine(dir, "vocab.json")))!;
        _words = vocab.ToDictionary(p => p.Value, p => p.Key);
        (_eos, _pad, _unk) = (vocab["</s>"], vocab["<pad>"], vocab["<unk>"]);
        foreach (var line in File.ReadLines(Path.Combine(dir, "source.tsv")))
        {
            var c = line.Split('\t');
            _source[c[0]] = (int.Parse(c[1]), double.Parse(c[2], System.Globalization.CultureInfo.InvariantCulture));
        }
        _maxPiece = _source.Keys.Max(k => k.Length);
        OrtEnv.Instance().DisableTelemetryEvents();
        var options = new SessionOptions { IntraOpNumThreads = Math.Max(1, Environment.ProcessorCount / 2) };
        _encoder = new InferenceSession(Path.Combine(dir, "encoder_model.onnx"), options);
        _decoder = new InferenceSession(Path.Combine(dir, "decoder_model.onnx"), options);
    }

    // SentencePiece unigram: en yüksek puanlı bölme (Viterbi)
    private long[] Encode(string text)
    {
        string s = "▁" + string.Join("▁", text.Normalize(NormalizationForm.FormKC)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var best = new double[s.Length + 1];
        var back = new (int From, int Id)[s.Length + 1];
        Array.Fill(best, double.NegativeInfinity);
        best[0] = 0;
        for (int i = 0; i < s.Length; i++)
            for (int n = 1; n <= Math.Min(_maxPiece, s.Length - i); n++)
            {
                bool found = _source.TryGetValue(s.Substring(i, n), out var piece);
                if (!found && n > 1) continue;
                double score = best[i] + (found ? piece.Score : -100);
                if (score > best[i + n]) { best[i + n] = score; back[i + n] = (i, found ? piece.Id : _unk); }
            }
        var ids = new List<long> { _eos };
        for (int i = s.Length; i > 0; i = back[i].From) ids.Add(back[i].Id);
        ids.Reverse();
        return ids.ToArray();
    }

    private static NamedOnnxValue Input(string name, long[] data) =>
        NamedOnnxValue.CreateFromTensor(name, new DenseTensor<long>(data, new[] { 1, data.Length }));

    public string Translate(string text)
    {
        if (_cache.TryGetValue(text, out var cached)) return cached;
        long[] ids = Encode(text);
        long[] mask = Enumerable.Repeat(1L, ids.Length).ToArray();
        using var encoded = _encoder.Run(new[] { Input("input_ids", ids), Input("attention_mask", mask) });
        var hidden = encoded.First().AsTensor<float>();
        var output = new List<long> { _pad };
        while (output.Count < 128)
        {
            using var step = _decoder.Run(new[]
            {
                Input("input_ids", output.ToArray()),
                Input("encoder_attention_mask", mask),
                NamedOnnxValue.CreateFromTensor("encoder_hidden_states", hidden)
            });
            var logits = step.First(v => v.Name == "logits").AsTensor<float>();
            int last = output.Count - 1, next = _eos;
            float max = float.NegativeInfinity;
            for (int v = 0; v < logits.Dimensions[2]; v++)
                if (v != _pad && logits[0, last, v] > max) { max = logits[0, last, v]; next = v; }
            if (next == _eos) break;
            output.Add(next);
        }
        string result = string.Concat(output.Skip(1).Select(i => _words[(int)i])).Replace('▁', ' ').Trim();
        if (_cache.Count >= 500) _cache.Clear();
        return _cache[text] = result;
    }

    public void Dispose() { _encoder.Dispose(); _decoder.Dispose(); }
}
