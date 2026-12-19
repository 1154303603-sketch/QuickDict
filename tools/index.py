"""Convert ECDICT to QD01. All sorting keys are lowercase printable ASCII."""
import csv
import re
import struct
from pathlib import Path

common = {
    "true": "真实的，正确的", "truth": "真相，事实", "trust": "信任，信赖",
    "truly": "真正地，确实", "truck": "卡车，货车", "try": "尝试，努力",
    "apple": "苹果", "hello": "你好，喂", "book": "书，预订", "run": "跑，运行",
    "good": "好的，优良的", "test": "测试，考试", "world": "世界，全球",
    "quick": "快的，迅速的", "dictionary": "词典，字典", "computer": "计算机，电脑",
    "love": "爱，喜爱", "school": "学校", "water": "水，浇水", "light": "光，轻的",
    "train": "火车，训练", "time": "时间，次数", "english": "英语，英国的",
}
entries = {}
with open(".cache/ecdict.csv", encoding="utf-8-sig", newline="") as f:
    rows = csv.DictReader(f)
    for row in rows:
        word = row["word"].strip()
        key = word.lower()
        if not re.fullmatch(r"[ -~]{1,96}", key) or not re.search("[a-z]", key):
            continue
        meaning = row["translation"].strip().replace("\\n", "\n").replace(", ", "，")
        if not meaning:
            continue
        # Frequency beats infrequent abbreviations. Exact common words get a
        # separate boost at query time, preserving true above medical TRU.
        freq = int(row["frq"] or 0) or int(row["bnc"] or 0)
        rank = freq or (60000 if row["tag"] or row["oxford"] else 100000)
        if not freq:
            rank += len(word) * 10 + 5000 * (" " in word) + 1000 * word.isupper()
        if key in entries and entries[key][0] <= rank:
            continue
        entries[key] = (rank, word, row["phonetic"].strip(), meaning)

def field(text):
    data = text.encode("utf-8")
    return struct.pack("<H", len(data)) + data

# Header + sorted (data offset, frequency rank) table + variable length records.
with Path("assets/words.qd").open("wb") as output:
    output.write(struct.pack("<4sI", b"QD01", len(entries)))
    output.seek(8 + 8 * len(entries))
    table = bytearray()
    for key in sorted(entries):
        rank, word, phonetic, meaning = entries[key]
        table.extend(struct.pack("<II", output.tell(), rank))
        output.write(field(key) + field(word) + field(phonetic) + field(common.get(key, "")) + field(meaning))
    output.seek(8)
    output.write(table)
print(len(entries), "entries")
