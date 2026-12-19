"""Build an optional, read-only companion index without changing words.qd."""
import csv
import re
import struct
import sys
from pathlib import Path

alphabet = re.compile("[a-z]{1,40}").fullmatch
labels = {"p": "过去式", "d": "过去分词", "i": "现在分词", "3": "第三人称单数",
          "s": "复数", "r": "比较级", "t": "最高级"}
words = {}
parents = {}
forms = {}
source = Path(sys.argv[1]) if len(sys.argv)>1 else Path(".cache/ecdict.csv")
with source.open(encoding="utf-8-sig", newline="") as f:
    for row in csv.DictReader(f):
        word = row["word"].strip()
        if not alphabet(word) or not row["translation"].strip():
            continue
        rank = int(row["frq"] or 0) or int(row["bnc"] or 0) or (60000 if row["tag"] or row["oxford"] else 100000)
        words[word] = rank
        if not row["exchange"]:
            continue
        fields = dict(part.split(":",1) for part in row["exchange"].split("/") if ":" in part)
        parent = fields.get("0","")
        if alphabet(parent) and parent != word and fields.get("1"):
            parents[word] = (parent, fields["1"])
        variants = [(tag,fields[tag]) for tag in labels if alphabet(fields.get(tag,""))]
        if variants and (not parent or parent==word):
            forms[word] = variants

forms["be"] = [("p","was"),("p","were"),("d","been"),("i","being"),("3","is")]
for key in ("am","are","is"):
    parents[key] = ("be","3" if key=="is" else "a")
labels["a"] = "现在时"
for base in sorted(forms,key=words.get):
    for tag,word in forms[base]:
        if word != base and (word not in words or words[word]>=100000):
            parents.setdefault(word,(base,"".join(t for t,w in forms[base] if w==word)))

spell = [key for key,rank in words.items() if rank<100000 and 2<=len(key)<=24]
with Path("assets/english.qd").open("wb") as out:
    out.write(b"EN01")
    out.write(struct.pack("<II",len(spell),0))
    for word in spell:
        out.write(bytes([len(word)])+word.encode("ascii")+struct.pack("<I",words[word]))
    keys = sorted(forms.keys() | parents.keys())
    forms_offset=out.tell()
    out.write(struct.pack("<I",len(keys)))
    start = out.tell()
    out.seek(start+4*len(keys))
    offsets = bytearray()
    for key in keys:
        offsets.extend(struct.pack("<I",out.tell()))
        base,codes = parents.get(key,("",""))
        if base not in words:
            base,codes = "",""
        kind = " / ".join(label for code,label in labels.items() if code in codes)
        variants = "   ".join(labels[tag]+" "+word for tag,word in forms.get(base or key,[]))
        data = "\t".join([key,base,kind,variants]).encode("utf-8")
        out.write(struct.pack("<H",len(data))+data)
    out.seek(start)
    out.write(offsets)
    out.seek(8)
    out.write(struct.pack("<I",forms_offset))
print(len(spell),"spelling targets,",len(keys),"form records")
