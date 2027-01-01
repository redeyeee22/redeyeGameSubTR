using System.IO;
using System.Text;
using System.Text.Json;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace GameSubTR.Services;

public sealed class Translator : IDisposable
{
    private readonly InferenceSession _encoder, _decoder;
    private readonly InferenceSession? _past; // eski pakette yok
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
        string past = Path.Combine(dir, "decoder_with_past_model.onnx");
        if (File.Exists(past)) _past = new InferenceSession(past, options);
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

    // "past_key_values.X" girişi önceki adımın "present.X" çıkışından beslenir.
    private static NamedOnnxValue Past(string name, IEnumerable<DisposableNamedOnnxValue> source) =>
        NamedOnnxValue.CreateFromTensor(name,
            source.First(v => v.Name == "present" + name["past_key_values".Length..]).AsTensor<float>());

    // Model cümle düzeyinde: cümleleri ayrı çevirmek daha hızlı ve önbelleğe uygundur.
    public string Translate(string text)
    {
        // Sık OCR hatalarını ve süs işaretlerini temizle.
        text = text.Replace('’', '\'').Replace('‘', '\'').Replace('|', 'I').Trim(' ', '-', '—', '–', '>', '<', '*', '_');
        string speaker = ""; // "Bruce: ..." biçiminde isim korunur.
        var hit = System.Text.RegularExpressions.Regex.Match(text, @"^([A-Z][\w .'-]{0,20}):\s*(.+)$");
        if (hit.Success) (speaker, text) = (hit.Groups[1].Value + ": ", hit.Groups[2].Value);
        // Tamamı büyük harf yazıyı model kötü çevirir.
        if (text.Any(char.IsLetter) && !text.Any(char.IsLower))
            text = System.Text.RegularExpressions.Regex.Replace(text.ToLowerInvariant(),
                @"(^|[.!?]\s+)[a-z]|\bi\b", c => c.Value.ToUpperInvariant());
        return speaker + string.Join(" ", System.Text.RegularExpressions.Regex.Split(text, @"(?<=[.!?])(?<!\.\.)(?<!\b(?:Mr|Mrs|Ms|Dr|St|Lt|Sgt)\.)\s+(?=[A-Z'""])")
            .Where(x => x.Length > 0).Select(TranslateSentence));
    }

    private static bool Repeats(List<int> o, int v)
    {
        for (int i = 2; i < o.Count; i++)
            if (o[i - 2] == o[^2] && o[i - 1] == o[^1] && o[i] == v) return true;
        return false;
    }

    private string TranslateSentence(string text)
    {
        if (_cache.TryGetValue(text, out var cached)) return cached;
        long[] ids = Encode(text);
        long[] mask = Enumerable.Repeat(1L, ids.Length).ToArray();
        using var encoded = _encoder.Run(new[] { Input("input_ids", ids), Input("attention_mask", mask) });
        var hidden = encoded.First().AsTensor<float>();
        var output = new List<int>();
        IDisposableReadOnlyCollection<DisposableNamedOnnxValue>? cross = null, previous = null;
        try
        {
            long token = _pad;
            while (output.Count < Math.Min(128, ids.Length * 3 + 10))
            {
                var session = cross is null || _past is null ? _decoder : _past;
                var inputs = new List<NamedOnnxValue>();
                foreach (var name in session.InputMetadata.Keys)
                    inputs.Add(name switch
                    {
                        "input_ids" => Input(name, _past is null
                            ? output.Select(i => (long)i).Prepend((long)_pad).ToArray() : new[] { token }),
                        "encoder_attention_mask" => Input(name, mask),
                        "encoder_hidden_states" => NamedOnnxValue.CreateFromTensor(name, hidden),
                        _ => Past(name, name.Contains(".encoder.") ? cross! : previous!)
                    });
                var step = session.Run(inputs);
                if (previous != cross) previous?.Dispose();
                cross ??= step;
                previous = step;
                var logits = step.First(v => v.Name == "logits").AsTensor<float>();
                int last = logits.Dimensions[1] - 1, next = _eos;
                float max = float.NegativeInfinity;
                for (int v = 0; v < logits.Dimensions[2]; v++)
                    if (v != _pad && logits[0, last, v] > max && !Repeats(output, v)) { max = logits[0, last, v]; next = v; }
                if (next == _eos) break;
                output.Add(next);
                token = next;
            }
        }
        finally
        {
            if (previous != cross) previous?.Dispose();
            cross?.Dispose();
        }
        string result = string.Concat(output.Select(i => _words[i])).Replace('▁', ' ').Trim();
        if (_cache.Count >= 500) _cache.Clear();
        return _cache[text] = result;
    }

    public void Dispose() { _encoder.Dispose(); _decoder.Dispose(); _past?.Dispose(); }
}
