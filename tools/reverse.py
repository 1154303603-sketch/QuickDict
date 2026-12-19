"""Build the Chinese unigram and bigram postings from the installed QD01 lexicon.
No NLP runtime or network calls are required on the user's machine.
"""
from array import array
from collections import defaultdict
from pathlib import Path
import mmap
import re
import struct

HAN = re.compile(r"[\u3400-\u9fff]+")
NOTES = re.compile(r"\[[^\]]*\]|【[^】]*】")
HEADER = struct.Struct("<4sII")
pair = struct.Struct("<II")
size = struct.Struct("<H")
postings = defaultdict(lambda: array("I"))
with open("assets/words.qd", "rb") as source, mmap.mmap(source.fileno(), 0, access=mmap.ACCESS_READ) as db:
    magic, count = pair.unpack_from(db)
    assert db[:4] == b"QD01" and count < 2**20
    for i in range(count):
        offset, rank = pair.unpack_from(db, 8+i*8)
        # Skip key, display word, phonetics.
        for _ in range(3):
            offset += 2 + size.unpack_from(db, offset)[0]
        length = size.unpack_from(db, offset)[0]
        start = offset + 2
        short = db[start:start+length].decode()
        start += length+2
        definition = db[start:start+size.unpack_from(db, start-2)[0]].decode()
        senses = HAN.findall(NOTES.sub("", short+"，"+definition))
        keys = set()
        priority = min(2100, int(rank**0.65))
        for index, term in enumerate(senses):
            if not term:
                continue
            term = term[:48]
            n = len(term)
            cost = priority + min(index*8, 96)
            first = ord(term[0])
            if first not in keys:
                postings[first].append(((cost+min(n-1,12)*110)<<20) | i)
                keys.add(first)
            for j in range(n-1):
                key = ord(term[j])<<16 | ord(term[j+1])
                if key not in keys:
                    postings[key].append(((cost+min(n-2,12)*55+j*3)<<20) | i)
                    keys.add(key)

# Each table entry has the gram, and the byte offset to a sorted list of IDs.
# A sentinel entry provides the length of the last list.
with Path("assets/chinese.qd").open("wb") as target:
    target.write(HEADER.pack(b"ZH01", count,len(postings)))
    target.seek(HEADER.size+(len(postings)+1)*pair.size)
    table = bytearray()
    for gram in sorted(postings):
        table.extend(pair.pack(gram,target.tell()))
        ids = sorted(postings[gram])[:96]
        target.write(struct.pack("<%dI"%len(ids),*(row & 0xfffff for row in ids)))
    table.extend(pair.pack(0xffffffff,target.tell()))
    target.seek(HEADER.size)
    target.write(table)
print(len(postings),"grams,",count,"dictionary entries")
