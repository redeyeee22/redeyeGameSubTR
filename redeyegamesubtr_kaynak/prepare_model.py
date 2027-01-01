# Yalnızca derleme sunucusunda çalışır: modeli indirir, ONNX int8 yapar.
import subprocess, sys, shutil, json, os
import sentencepiece as spm
from onnxruntime.quantization import quantize_dynamic, QuantType
out = sys.argv[1]; os.makedirs(out, exist_ok=True)
subprocess.run(["optimum-cli", "export", "onnx", "--model", "Helsinki-NLP/opus-mt-tc-big-en-tr",
                "--task", "text2text-generation-with-past", "--no-post-process", "raw"], check=True)
for n in ("encoder_model.onnx", "decoder_model.onnx", "decoder_with_past_model.onnx"):
    quantize_dynamic(f"raw/{n}", f"{out}/{n}", weight_type=QuantType.QInt8, per_channel=True, reduce_range=True)
shutil.copy("raw/vocab.json", out)
vocab = json.load(open("raw/vocab.json", encoding="utf-8"))
sp = spm.SentencePieceProcessor(model_file="raw/source.spm")
with open(f"{out}/source.tsv", "w", encoding="utf-8", newline="\n") as f:
    for i in range(sp.get_piece_size()):
        p = sp.id_to_piece(i)
        if p in vocab and not sp.is_control(i) and not sp.is_unknown(i):
            f.write(f"{p}\t{vocab[p]}\t{sp.get_score(i)}\n")
