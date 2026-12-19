"""Run one local OPUS-MT request. Standard input and output are UTF-8."""
import base64
import os
import re
import sys
from pathlib import Path
from functools import lru_cache

root = Path(__file__).resolve().parent / "translation"
sys.path.insert(0, str(root))
os.environ["OPENBLAS_NUM_THREADS"] = "1"
os.environ["OMP_NUM_THREADS"] = "2"

import ctranslate2
import sentencepiece


@lru_cache(maxsize=1)
def load_model(direction):
    if direction not in ("en_zh", "zh_en"):
        raise ValueError("unknown direction")
    folder = root / f"translate-{direction}-1_9"
    tokenizer = sentencepiece.SentencePieceProcessor(
        model_proto=(folder / "sentencepiece.model").read_bytes())
    engine = ctranslate2.Translator(str(folder / "model"), device="cpu",
                                   compute_type="auto", inter_threads=1, intra_threads=2)
    return tokenizer, engine


def translate(text, direction):
    tokenizer, engine = load_model(direction)
    parts = re.split(r"(?<=[。！？])\s*|(?<=[!?])\s+|(?<=\.)\s+(?=[A-Z])|[\r\n]+", text)
    tokens = [tokenizer.encode(s.strip(), out_type=str) for s in parts if s.strip()]
    outputs = engine.translate_batch(tokens, beam_size=4, max_batch_size=4,
                                     max_input_length=0, max_decoding_length=512,
                                     replace_unknowns=True)
    lines = ["".join(item.hypotheses[0]).replace("▁", " ").strip() for item in outputs]
    if not lines or not all(lines):
        raise ValueError("empty translation")
    if direction == "en_zh":
        for i, line in enumerate(lines):
            line = re.sub(r"(?<=[\u3400-\u9fff]) +(?=[\u3400-\u9fff])", "", line)
            line = re.sub(r"(?<=[\u3400-\u9fff])\s*([!?,])",
                          lambda m: {"!": "！", "?": "？", ",": "，"}[m[1]], line)
            if i + 1 < len(lines) and line[-1] not in "。！？.!?":
                line += "。"
            lines[i] = line
        return "".join(lines)
    return " ".join(lines)


if __name__ == "__main__":
    if "--stream" in sys.argv:
        for data in sys.stdin.buffer:
            sentence = base64.b64decode(data).decode("utf-8")
            reply = translate(sentence, sys.argv[1]).encode("utf-8")
            sys.stdout.buffer.write(base64.b64encode(reply) + b"\n")
            sys.stdout.buffer.flush()
    else:
        sentence = sys.stdin.buffer.read().decode("utf-8").strip()
        sys.stdout.buffer.write(translate(sentence, sys.argv[1]).encode("utf-8"))
