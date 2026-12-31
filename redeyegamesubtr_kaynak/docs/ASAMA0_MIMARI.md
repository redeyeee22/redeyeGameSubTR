# AŞAMA 0: Mimari ve fizibilite
.NET 10 LTS, C#, WPF, win-x64 self-contained.
Akış: yakalama → değişim kontrolü → OCR → filtre/önbellek → çeviri → overlay.

## OCR
| Seçenek | Lisans | Değerlendirme |
|---|---|---|
| PaddleOCR mobil (ONNX) | Apache 2.0 | **Seçildi**; ön/son işlem kodu gerekir |
| Windows.Media.Ocr | Windows'un parçası | Kolay; İngilizce OCR bileşeni gerekir. Yedek |
| Tesseract | Apache 2.0 | Karmaşık arka planda zayıf |

## Çeviri
| Model | Lisans | Değerlendirme |
|---|---|---|
| Helsinki-NLP opus-mt-tc-big-en-tr | CC-BY-4.0 (atıf şart) | **Seçildi**; BLEU flores101 31,4, tatoeba 42,3 |
| NLLB-200 600M | CC-BY-NC 4.0 | Ticari kullanım yasak |
| MADLAD-400 3B | Apache 2.0 | Oyun ve portable paket için ağır |
| Küçük yerel LLM | modele göre | Bağlamda daha iyi olabilir; RAM/GPU yükü yüksek |

Sınır: seçilen model cümle düzeyindedir; bağlam, deyim ve argo başarısı sınırlı olacaktır.

## Çalıştırma
ONNX Runtime (MIT), önce CPU; DirectML isteğe bağlı. Model, geliştirici bilgisayarında bir kez indirilip ONNX int8'e çevrilir ve pakete konur.
Risk: Marian tokenizer'ın .NET'te çalışması doğrulanmalı.
Tahmin (ölçülmedi): OCR 0,1–0,4 sn, çeviri 0,2–1 sn.
Exclusive fullscreen'de overlay görünmeyebilir; çerçevesiz pencere modu kullanın.

## Hedef dosya yapısı
    GameSubTR/   App, MainWindow
      Views/     RegionSelector, Overlay
      Services/  Settings, Capture, Ocr, Translation, Pipeline, Hotkey, Profile, Glossary, History, Cache
      Models/    AppSettings, GameProfile
      Assets/    models/ocr, models/translate
    GameSubTR.Tests/  tools/  licenses/  docs/
